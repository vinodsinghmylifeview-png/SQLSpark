using MySqlQueryBrowser.Services;
using Xunit;

namespace MySqlQueryBrowser.Tests;

public class DefaultDatabaseTests
{
    [Fact]
    public void DefaultDatabaseIsSetFromTheConnectionOptions()
    {
        var service = new ConnectionService();

        Assert.Null(service.DefaultDatabase);

        service.SetDefaultDatabase("comp1");
        Assert.Equal("comp1", service.DefaultDatabase);

        service.Dispose();
    }

    [Fact]
    public void SettingTheDefaultDatabaseIsRememberedEvenBeforeConnecting()
    {
        var service = new ConnectionService();

        Assert.True(service.SetDefaultDatabase("comp1"));
        Assert.Equal("comp1", service.DefaultDatabase);

        // Setting the same value again is a no-op.
        Assert.False(service.SetDefaultDatabase("comp1"));

        service.Dispose();
    }

    [Fact]
    public void ConnectionStringUsesTheSelectedDatabase()
    {
        ConnectionOptions options = new()
        {
            Host = "localhost",
            Port = 3306,
            User = "root",
            Database = "comp1",
            SslMode = MySqlConnector.MySqlSslMode.Preferred
        };

        string connectionString = ConnectionService.BuildBuilder(options).ConnectionString;

        Assert.Contains("Database=comp1", connectionString, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ConnectionStringOmitsAnEmptyDatabase()
    {
        ConnectionOptions options = new()
        {
            Host = "localhost",
            Port = 3306,
            User = "root",
            Database = null
        };

        string connectionString = ConnectionService.BuildBuilder(options).ConnectionString;

        Assert.DoesNotContain("Database=", connectionString, StringComparison.OrdinalIgnoreCase);
    }
}
