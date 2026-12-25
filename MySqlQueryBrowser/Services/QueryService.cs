using System.Data;
using System.Diagnostics;
using MySqlConnector;

namespace MySqlQueryBrowser.Services;

public sealed record StatementResult(
    string Sql,
    TimeSpan Elapsed,
    int RowCount,
    int RowsAffected,
    bool Truncated,
    string? Error);

public sealed class QueryResult
{
    public DataSet Data { get; } = new() { EnforceConstraints = false };

    public List<StatementResult> Statements { get; } = new();

    public int RowsAffected { get; set; }

    public TimeSpan Elapsed { get; set; }

    public bool Truncated { get; set; }

    public int RowsLoaded => Data.Tables.Cast<DataTable>().Sum(t => t.Rows.Count);

    public int ResultSetCount => Data.Tables.Count;

    public bool HasError => Statements.Any(s => s.Error is not null);
}

public sealed class QueryExecutionException : Exception
{
    public QueryExecutionException(string message, string? statement, int errorNumber, Exception inner)
        : base(message, inner)
    {
        Statement = statement;
        ErrorNumber = errorNumber;
    }

    public string? Statement { get; }

    public int ErrorNumber { get; }
}

public sealed class QueryService : IDisposable
{
    private readonly ConnectionService _connectionService;
    private CancellationTokenSource? _cts;
    private int _running;
    private int? _serverThreadId;
    private bool _disposed;

    public QueryService(ConnectionService connectionService)
    {
        _connectionService = connectionService;
    }

    public bool IsRunning => Volatile.Read(ref _running) == 1;

    public async Task<QueryResult> ExecuteAsync(
        string sql,
        long maxRows,
        int commandTimeout,
        IProgress<string>? progress = null,
        CancellationToken externalToken = default,
        IReadOnlyDictionary<string, object?>? parameters = null)
    {
        if (Interlocked.Exchange(ref _running, 1) == 1)
        {
            throw new InvalidOperationException("A query is already running.");
        }

        _cts = CancellationTokenSource.CreateLinkedTokenSource(externalToken);
        CancellationToken token = _cts.Token;

        QueryResult result = new();
        Stopwatch total = Stopwatch.StartNew();

        try
        {
            List<string> statements = SqlStatementSplitter.Split(sql);
            if (statements.Count == 0)
            {
                return result;
            }

            progress?.Report($"Opening connection ({statements.Count} statement(s))...");

            await using var connection = _connectionService.CreateConnection();
            await connection.OpenAsync(token);

            for (int index = 0; index < statements.Count; index++)
            {
                token.ThrowIfCancellationRequested();

                string statement = statements[index];
                progress?.Report($"Executing statement {index + 1}/{statements.Count}...");

                Stopwatch statementWatch = Stopwatch.StartNew();

                try
                {
                    int rows = await ExecuteStatementAsync(connection, statement, maxRows, commandTimeout, result, token, parameters);
                    statementWatch.Stop();

                    result.Statements.Add(new StatementResult(statement, statementWatch.Elapsed, rows, result.RowsAffected, result.Truncated, null));
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (MySqlException ex)
                {
                    statementWatch.Stop();
                    result.Statements.Add(new StatementResult(statement, statementWatch.Elapsed, 0, 0, false, ex.Message));

                    throw new QueryExecutionException(
                        ex.Message,
                        statement,
                        ex.Number,
                        ex);
                }
            }

            total.Stop();
            result.Elapsed = total.Elapsed;
            return result;
        }
        finally
        {
            total.Stop();
            if (result.Elapsed == TimeSpan.Zero)
            {
                result.Elapsed = total.Elapsed;
            }

            _serverThreadId = null;
            Volatile.Write(ref _running, 0);

            _cts?.Dispose();
            _cts = null;
        }
    }

    private async Task<int> ExecuteStatementAsync(
        MySqlConnection connection,
        string statement,
        long maxRows,
        int commandTimeout,
        QueryResult result,
        CancellationToken token,
        IReadOnlyDictionary<string, object?>? parameters)
    {
        await using var command = new MySqlCommand(statement, connection)
        {
            CommandTimeout = commandTimeout
        };

        if (parameters is not null)
        {
            foreach (KeyValuePair<string, object?> parameter in parameters)
            {
                string name = parameter.Key.StartsWith('@') ? parameter.Key : "@" + parameter.Key;
                command.Parameters.AddWithValue(name, parameter.Value ?? DBNull.Value);
            }
        }

        await using var reader = await command.ExecuteReaderAsync(CommandBehavior.Default, token);
        _serverThreadId = connection.ServerThread;

        int totalRows = 0;

        do
        {
            token.ThrowIfCancellationRequested();

            if (reader.FieldCount == 0)
            {
                continue;
            }

            DataTable table = new();
            for (int i = 0; i < reader.FieldCount; i++)
            {
                Type columnType;
                try
                {
                    columnType = reader.GetFieldType(i);
                }
                catch
                {
                    columnType = typeof(string);
                }

                string columnName = MakeUniqueColumnName(reader.GetName(i), table);
                table.Columns.Add(new DataColumn(columnName, columnType) { AllowDBNull = true });
            }

            int rowsInSet = 0;
            bool truncated = false;

            while (await reader.ReadAsync(token))
            {
                if (maxRows > 0 && rowsInSet >= maxRows)
                {
                    truncated = true;
                    break;
                }

                object[] values = new object[reader.FieldCount];
                reader.GetValues(values);
                table.Rows.Add(values);
                rowsInSet++;
            }

            totalRows += rowsInSet;
            result.Truncated |= truncated;
            result.Data.Tables.Add(table);
        }
        while (await reader.NextResultAsync(token));

        result.RowsAffected = Math.Max(result.RowsAffected, reader.RecordsAffected);
        return totalRows;
    }

    private static string MakeUniqueColumnName(string name, DataTable table)
    {
        if (string.IsNullOrEmpty(name))
        {
            name = "Column";
        }

        if (!table.Columns.Contains(name))
        {
            return name;
        }

        int suffix = 2;
        while (table.Columns.Contains(name + suffix))
        {
            suffix++;
        }

        return name + suffix;
    }

    public async Task CancelAsync()
    {
        _cts?.Cancel();

        int? threadId = _serverThreadId;
        if (threadId is null || !_connectionService.IsConnected)
        {
            return;
        }

        try
        {
            await using var killConnection = _connectionService.CreateConnection();
            await killConnection.OpenAsync();
            await using var killCommand = new MySqlCommand($"KILL QUERY {threadId.Value};", killConnection);
            await killCommand.ExecuteNonQueryAsync();
        }
        catch
        {
            // The query may already have finished; cancellation is best effort.
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
    }
}
