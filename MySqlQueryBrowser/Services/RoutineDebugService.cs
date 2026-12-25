using System.Data;
using System.Diagnostics;
using MySqlConnector;

namespace MySqlQueryBrowser.Services;

/// <summary>One line of the trace of a routine.</summary>
public sealed record RoutineTraceRow(int Sequence, int PointId, int Line, string Kind, string Name, string? Value);

/// <summary>The result of a debug run.</summary>
public sealed class RoutineDebugResult
{
    /// <summary>The rows of the trace, in the order in which they happened.</summary>
    public List<RoutineTraceRow> Trace { get; } = new();

    /// <summary>The result sets that the routine itself produced.</summary>
    public List<DataTable> Output { get; } = new();

    /// <summary>The values that the routine wrote back to its OUT parameters.</summary>
    public Dictionary<string, string?> OutputValues { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The value that the function returned.</summary>
    public string? ReturnValue { get; set; }

    public TimeSpan Elapsed { get; set; }

    /// <summary>Set when the trace was longer than the limit.</summary>
    public bool Truncated { get; set; }

    /// <summary>The error of the routine, when it failed.</summary>
    public string? Error { get; set; }
}

/// <summary>
/// Runs a copy of a stored procedure or function that reports the flow of the
/// execution and the values of the variables while it runs.
/// </summary>
public sealed class RoutineDebugService
{
    /// <summary>
    /// Reads a trace row out of the values of a result set. Returns null when the row is
    /// not a trace row but the output of the routine itself.
    /// </summary>
    public static RoutineTraceRow? ParseTraceRow(IReadOnlyList<object?> values)
    {
        if (values.Count < 6)
        {
            return null;
        }

        string? marker = values[0]?.ToString();

        if (!string.Equals(marker, RoutineInstrumenter.Marker, StringComparison.Ordinal))
        {
            return null;
        }

        int pointId = ToInt(values[1]);
        int line = ToInt(values[2]);
        string kind = values[3]?.ToString() ?? string.Empty;
        string name = values[4]?.ToString() ?? string.Empty;
        string? value = values[5] is null or DBNull ? null : Format(values[5]!);

        return new RoutineTraceRow(0, pointId, line, kind, name, value);
    }

    private static int ToInt(object? value)
    {
        try
        {
            return value is null or DBNull ? 0 : Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture);
        }
        catch
        {
            return 0;
        }
    }

    /// <summary>The largest number of trace rows that are kept.</summary>
    public const int MaxTraceRows = 5_000;

    /// <summary>The largest number of rows of a result set of the routine that are kept.</summary>
    public const int MaxOutputRows = 10_000;

    private readonly ConnectionService _connectionService;
    private readonly SchemaService _schemaService;

    public RoutineDebugService(ConnectionService connectionService, SchemaService schemaService)
    {
        _connectionService = connectionService;
        _schemaService = schemaService;
    }

    /// <summary>
    /// Runs the instrumented copy of the routine. The trace rows are reported through
    /// the progress callback while the routine is still running.
    /// </summary>
    public async Task<RoutineDebugResult> RunAsync(
        string database,
        string routine,
        bool isProcedure,
        IReadOnlyDictionary<string, string?> parameterValues,
        bool rollback,
        IProgress<RoutineTraceRow>? progress,
        CancellationToken cancellationToken = default)
    {
        RoutineDebugResult result = new();

        await using MySqlConnection connection = _connectionService.CreateConnection();
        await connection.OpenAsync(cancellationToken);

        string createSql;

        try
        {
            createSql = await _schemaService.GetRoutineCreateSqlAsync(
                connection, database, routine, isProcedure, cancellationToken);
        }
        catch (MySqlException ex)
        {
            result.Error = ex.Message;
            return result;
        }

        if (createSql.Length == 0)
        {
            result.Error = $"The routine '{routine}' has no create script.";
            return result;
        }

        List<RoutineParameter> parameters = await _schemaService.GetRoutineParametersAsync(
            connection, database, routine, isProcedure, cancellationToken);

        InstrumentedRoutine instrumented = RoutineInstrumenter.Instrument(
            createSql, routine, isProcedure, parameters, parameterValues);

        if (instrumented.Sql.Length == 0)
        {
            result.Error = $"The body of '{routine}' could not be read.";
            return result;
        }

        if (!string.IsNullOrEmpty(database))
        {
            await ExecuteAsync(connection, $"USE `{Escape(database)}`;", cancellationToken);
        }

        // MySQL only accepts a compound statement inside a stored program, so the copy
        // is created as a temporary routine that is removed again after the run. A
        // function is copied as a procedure, because a function must not return a result
        // set and the trace consists of result sets.
        string tempName = "__dbg_" + routine;
        string qualified = $"`{Escape(database)}`.`{Escape(tempName)}`";

        string parameterList = string.Join(", ", instrumented.ParameterDefinitions);
        string create = $"CREATE PROCEDURE {qualified}({parameterList})\r\n{instrumented.Sql}";

        string call = CallProcedure(qualified, parameters, parameterValues);

        try
        {
            await ExecuteAsync(connection, $"DROP PROCEDURE IF EXISTS {qualified};", cancellationToken);
            await ExecuteAsync(connection, $"DROP FUNCTION IF EXISTS {qualified};", cancellationToken);
            await ExecuteAsync(connection, create, cancellationToken);
        }
        catch (MySqlException ex)
        {
            result.Error = "The temporary routine could not be created: " + ex.Message;
            return result;
        }
        if (rollback)
        {
            await ExecuteAsync(connection, "START TRANSACTION;", cancellationToken);
        }

        Stopwatch watch = Stopwatch.StartNew();

        try
        {
            await RunInstrumentedAsync(connection, call, result, progress, cancellationToken);

            if (!isProcedure)
            {
                // The value that the function returned is kept in a user variable.
                result.ReturnValue = await ReadReturnValueAsync(connection, cancellationToken);
            }
        }
        catch (MySqlException ex)
        {
            result.Error = ex.Message;
        }
        finally
        {
            watch.Stop();
            result.Elapsed = watch.Elapsed;

            if (rollback)
            {
                try
                {
                    await ExecuteAsync(connection, "ROLLBACK;", CancellationToken.None);
                }
                catch (MySqlException)
                {
                    // The rollback is a safety net, it must not hide the error of the run.
                }
            }

            try
            {
                await ExecuteAsync(connection, $"DROP PROCEDURE IF EXISTS {qualified};", CancellationToken.None);
                await ExecuteAsync(connection, $"DROP FUNCTION IF EXISTS {qualified};", CancellationToken.None);
            }
            catch (MySqlException)
            {
                // The temporary routine is left behind, the next run removes it again.
            }
        }

        return result;
    }

    /// <summary>The type that the copy of a function returns.</summary>
    private static string ReturnTypeOf(InstrumentedRoutine routine)
    {
        return routine.ReturnType.Length > 0 ? routine.ReturnType : "DECIMAL(30,10)";
    }

    /// <summary>Reads the value that the copy of a function returned.</summary>
    private static async Task<string?> ReadReturnValueAsync(MySqlConnection connection, CancellationToken cancellationToken)
    {
        await using MySqlCommand command = new("SELECT @__dbg_result;", connection);
        object? value = await command.ExecuteScalarAsync(cancellationToken);

        return value is null or DBNull ? null : Format(value);
    }

    /// <summary>Turns a value of the server into text.</summary>
    private static string Format(object value)
    {
        if (value is byte[] bytes)
        {
            return System.Text.Encoding.UTF8.GetString(bytes);
        }

        return Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
    }

    /// <summary>Builds the values of the call of the copy.</summary>
    private static string CallValues(
        IReadOnlyList<RoutineParameter> parameters,
        IReadOnlyDictionary<string, string?> parameterValues)
    {
        List<string> values = new();

        foreach (RoutineParameter parameter in parameters)
        {
            string? value = parameterValues.TryGetValue(parameter.Name, out string? supplied) ? supplied : null;
            values.Add(RoutineInstrumenter.ToLiteral(value));
        }

        return string.Join(", ", values);
    }

    /// <summary>
    /// Builds the call of the copy. MySQL only accepts variables for the OUT and INOUT
    /// arguments of a procedure, so the values are put into user variables first.
    /// </summary>
    private static string CallProcedure(
        string qualified,
        IReadOnlyList<RoutineParameter> parameters,
        IReadOnlyDictionary<string, string?> parameterValues)
    {
        var setters = new List<string>();
        var arguments = new List<string>();

        for (int i = 0; i < parameters.Count; i++)
        {
            RoutineParameter parameter = parameters[i];
            string variable = $"@__dbg_{i + 1}";
            string? value = parameterValues.TryGetValue(parameter.Name, out string? supplied) ? supplied : null;

            setters.Add($"SET {variable} = {RoutineInstrumenter.ToLiteral(value)};");
            arguments.Add(variable);
        }

        setters.Add($"CALL {qualified}({string.Join(", ", arguments)});");

        return string.Join("\r\n", setters);
    }

    private async Task RunInstrumentedAsync(
        MySqlConnection connection,
        string sql,
        RoutineDebugResult result,
        IProgress<RoutineTraceRow>? progress,
        CancellationToken cancellationToken)
    {
        await using MySqlCommand command = new(sql, connection)
        {
            CommandTimeout = 0
        };

        await using MySqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken);

        do
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (reader.FieldCount == 0)
            {
                continue;
            }

            DataTable? table = null;
            bool isTrace = false;
            int rows = 0;

            while (await reader.ReadAsync(cancellationToken))
            {
                if (table is null && !isTrace)
                {
                    // The trace rows carry the marker in their first column.
                    isTrace = IsTraceRow(reader);

                    if (!isTrace)
                    {
                        table = CreateTable(reader);
                    }
                }

                if (isTrace)
                {
                    AddTraceRow(reader, result, progress);
                    continue;
                }

                if (rows >= MaxOutputRows)
                {
                    result.Truncated = true;
                    continue;
                }

                table!.Rows.Add(ReadValues(reader));
                rows++;
            }

            if (table is not null && table.Rows.Count > 0)
            {
                result.Output.Add(table);
            }
        }
        while (await reader.NextResultAsync(cancellationToken));
    }

    private static bool IsTraceRow(MySqlDataReader reader)
    {
        try
        {
            if (reader.FieldCount == 0 || reader.IsDBNull(0))
            {
                return false;
            }

            return string.Equals(reader.GetValue(0)?.ToString(), RoutineInstrumenter.Marker, StringComparison.Ordinal);
        }
        catch
        {
            return false;
        }
    }

    private void AddTraceRow(MySqlDataReader reader, RoutineDebugResult result, IProgress<RoutineTraceRow>? progress)
    {
        if (result.Trace.Count >= MaxTraceRows)
        {
            result.Truncated = true;
            return;
        }

        object?[] values = ReadValues(reader);
        RoutineTraceRow? parsed = ParseTraceRow(values);

        if (parsed is null)
        {
            return;
        }

        if (parsed.Kind == "out")
        {
            result.OutputValues[parsed.Name] = parsed.Value;
            return;
        }

        var row = parsed with { Sequence = result.Trace.Count + 1 };
        result.Trace.Add(row);
        progress?.Report(row);
    }

    private static DataTable CreateTable(MySqlDataReader reader)
    {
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

            string name = reader.GetName(i);

            if (string.IsNullOrEmpty(name))
            {
                name = "column" + (i + 1);
            }

            int suffix = 1;
            string unique = name;

            while (table.Columns.Contains(unique))
            {
                unique = name + suffix++;
            }

            table.Columns.Add(new DataColumn(unique, columnType) { AllowDBNull = true });
        }

        return table;
    }

    private static object[] ReadValues(MySqlDataReader reader)
    {
        object[] values = new object[reader.FieldCount];
        reader.GetValues(values);
        return values;
    }

    private static async Task ExecuteAsync(MySqlConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using MySqlCommand command = new(sql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static string Escape(string value) => value.Replace("`", "``", StringComparison.Ordinal);
}
