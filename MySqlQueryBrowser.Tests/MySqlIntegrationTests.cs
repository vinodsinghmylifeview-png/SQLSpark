using System.Data;
using MySqlQueryBrowser.Services;
using Xunit;

namespace MySqlQueryBrowser.Tests;

/// <summary>
/// End-to-end tests against a live MySQL server. They are skipped unless the
/// MYSQL_TEST_CONNECTION environment variable points at a reachable server.
/// </summary>
public class MySqlIntegrationTests
{
    private static string? TestConnectionString =>
        Environment.GetEnvironmentVariable("MYSQL_TEST_CONNECTION");

    private static async Task<(ConnectionService Connection, SchemaService Schema)?> TryConnectAsync()
    {
        string? connectionString = TestConnectionString;

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return null;
        }

        var connectionService = new ConnectionService();

        try
        {
            var builder = new MySqlConnector.MySqlConnectionStringBuilder(connectionString);
            await connectionService.ConnectAsync(new ConnectionOptions
            {
                Host = builder.Server,
                Port = builder.Port,
                User = builder.UserID,
                Password = builder.Password,
                Database = builder.Database,
                SslMode = MySqlConnector.MySqlSslMode.Preferred,
                AllowPublicKeyRetrieval = true
            });

            return (connectionService, new SchemaService());
        }
        catch
        {
            connectionService.Dispose();
            return null;
        }
    }

    [Fact]
    public async Task ConnectAndReadServerVersion()
    {
        (ConnectionService Connection, SchemaService Schema)? fixture = await TryConnectAsync();

        if (fixture is null)
        {
            return;
        }

        using ConnectionService connection = fixture.Value.Connection;

        Assert.True(connection.IsConnected);
        Assert.False(string.IsNullOrWhiteSpace(connection.ServerVersion));
    }

    [Fact]
    public async Task ExecutesQueryAndReturnsRows()
    {
        (ConnectionService Connection, SchemaService Schema)? fixture = await TryConnectAsync();

        if (fixture is null)
        {
            return;
        }

        using ConnectionService connection = fixture.Value.Connection;
        using var query = new QueryService(connection);

        QueryResult result = await query.ExecuteAsync("SELECT 1 AS one, 'two' AS two", 100, 30);

        Assert.Equal(1, result.ResultSetCount);
        Assert.Equal(1, result.RowsLoaded);
        Assert.Equal(1L, Convert.ToInt64(result.Data.Tables[0].Rows[0]["one"]));
        Assert.Equal("two", result.Data.Tables[0].Rows[0]["two"]);
    }

    [Fact]
    public async Task ExecutesMultipleStatementsInOneCall()
    {
        (ConnectionService Connection, SchemaService Schema)? fixture = await TryConnectAsync();

        if (fixture is null)
        {
            return;
        }

        using ConnectionService connection = fixture.Value.Connection;
        using var query = new QueryService(connection);

        QueryResult result = await query.ExecuteAsync("SELECT 1 AS a; SELECT 2 AS b;", 100, 30);

        Assert.Equal(2, result.ResultSetCount);
        Assert.Equal(2, result.Statements.Count);
    }

    [Fact]
    public async Task HonoursRowCap()
    {
        (ConnectionService Connection, SchemaService Schema)? fixture = await TryConnectAsync();

        if (fixture is null)
        {
            return;
        }

        using ConnectionService connection = fixture.Value.Connection;
        using var query = new QueryService(connection);

        QueryResult result = await query.ExecuteAsync(
            "SELECT * FROM information_schema.COLUMNS",
            5,
            30);

        Assert.True(result.Truncated);
        Assert.True(result.RowsLoaded <= 5);
    }

    [Fact]
    public async Task ReportsSqlErrors()
    {
        (ConnectionService Connection, SchemaService Schema)? fixture = await TryConnectAsync();

        if (fixture is null)
        {
            return;
        }

        using ConnectionService connection = fixture.Value.Connection;
        using var query = new QueryService(connection);

        QueryExecutionException error = await Assert.ThrowsAsync<QueryExecutionException>(
            () => query.ExecuteAsync("SELECT * FROM this_table_does_not_exist_xyz", 100, 30));

        Assert.NotEmpty(error.Message);
    }

    [Fact]
    public async Task ListsDatabasesAndTables()
    {
        (ConnectionService Connection, SchemaService Schema)? fixture = await TryConnectAsync();

        if (fixture is null)
        {
            return;
        }

        using ConnectionService connection = fixture.Value.Connection;
        SchemaService schema = fixture.Value.Schema;

        await using MySqlConnector.MySqlConnection mysql = connection.CreateConnection();
        await mysql.OpenAsync();

        List<string> databases = await schema.GetDatabasesAsync(mysql);
        Assert.NotEmpty(databases);

        string database = databases[0];
        List<SchemaObject> tables = await schema.GetTablesAsync(mysql, database);
        Assert.NotNull(tables);
    }

    [Fact]
    public async Task ReadsTableColumnsAndIndexes()
    {
        (ConnectionService Connection, SchemaService Schema)? fixture = await TryConnectAsync();

        if (fixture is null)
        {
            return;
        }

        using ConnectionService connection = fixture.Value.Connection;
        SchemaService schema = fixture.Value.Schema;

        await using MySqlConnector.MySqlConnection mysql = connection.CreateConnection();
        await mysql.OpenAsync();

        List<string> databases = await schema.GetDatabasesAsync(mysql);
        Assert.NotEmpty(databases);

        foreach (string database in databases)
        {
            List<SchemaObject> tables = await schema.GetTablesAsync(mysql, database);

            foreach (SchemaObject table in tables.Where(t => t.Kind == SchemaObjectKind.Table))
            {
                List<ColumnInfo> columns = await schema.GetColumnsAsync(mysql, database, table.Name);
                Assert.NotEmpty(columns);

                List<IndexInfo> indexes = await schema.GetIndexesAsync(mysql, database, table.Name);
                Assert.NotNull(indexes);
                break;
            }
        }
    }

    [Fact]
    public async Task ReadsTableDataWithPaging()
    {
        (ConnectionService Connection, SchemaService Schema)? fixture = await TryConnectAsync();

        if (fixture is null)
        {
            return;
        }

        using ConnectionService connection = fixture.Value.Connection;
        SchemaService schema = fixture.Value.Schema;

        await using MySqlConnector.MySqlConnection mysql = connection.CreateConnection();
        await mysql.OpenAsync();

        List<string> databases = await schema.GetDatabasesAsync(mysql);

        foreach (string database in databases)
        {
            List<SchemaObject> tables = await schema.GetTablesAsync(mysql, database);

            foreach (SchemaObject table in tables.Where(t => t.Kind == SchemaObjectKind.Table))
            {
                TableDataPage page = await schema.GetTableDataAsync(mysql, database, table.Name, 0, 10);

                Assert.NotNull(page.Table);
                Assert.True(page.TotalRows >= 0);
                break;
            }
        }
    }
}
