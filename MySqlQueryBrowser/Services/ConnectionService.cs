using MySqlConnector;

namespace MySqlQueryBrowser.Services;

public sealed record ConnectionOptions
{
    public string Host { get; init; } = "localhost";

    public uint Port { get; init; } = 3306;

    public string User { get; init; } = "root";

    public string Password { get; init; } = string.Empty;

    public string? Database { get; init; }

    public MySqlSslMode SslMode { get; init; } = MySqlSslMode.Preferred;

    public uint ConnectionTimeout { get; init; } = 15;

    public uint CommandTimeout { get; init; } = 60;

    public string CharacterSet { get; init; } = "utf8mb4";

    public bool AllowPublicKeyRetrieval { get; init; } = true;

    public bool Pooling { get; init; } = true;

    public bool AllowUserVariables { get; init; } = true;
}

public sealed class ConnectionService : IDisposable
{
    private bool _disposed;

    public string ConnectionString { get; private set; } = string.Empty;

    public bool IsConnected { get; private set; }

    public string ServerVersion { get; private set; } = string.Empty;

    public string ServerDescription { get; private set; } = string.Empty;

    public ConnectionOptions? Current { get; private set; }

    /// <summary>
    /// The database used when a table, procedure or function name is not qualified.
    /// It becomes the default schema of every new connection.
    /// </summary>
    public string? DefaultDatabase { get; private set; }

    public event EventHandler? StateChanged;

    public static MySqlConnectionStringBuilder BuildBuilder(ConnectionOptions options)
    {
        return new MySqlConnectionStringBuilder
        {
            Server = options.Host.Trim(),
            Port = options.Port,
            UserID = options.User.Trim(),
            Password = options.Password,
            Database = options.Database,
            Pooling = options.Pooling,
            ConnectionTimeout = options.ConnectionTimeout,
            DefaultCommandTimeout = options.CommandTimeout,
            AllowUserVariables = options.AllowUserVariables,
            SslMode = options.SslMode,
            CharacterSet = options.CharacterSet,
            AllowPublicKeyRetrieval = options.AllowPublicKeyRetrieval
        };
    }

    public async Task ConnectAsync(
        ConnectionOptions options,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        progress?.Report("Building connection string...");

        MySqlConnectionStringBuilder builder = BuildBuilder(options);
        string connectionString = builder.ConnectionString;

        progress?.Report($"Opening connection to {options.Host}:{options.Port}...");

        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);

        progress?.Report("Authenticated. Reading server information...");

        string serverVersion = connection.ServerVersion;
        string? database = connection.Database;

        ConnectionString = connectionString;
        Current = options with { Database = database };
        DefaultDatabase = string.IsNullOrWhiteSpace(database) ? null : database;
        ServerVersion = serverVersion;
        ServerDescription = DescribeServer(serverVersion);
        IsConnected = true;

        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Changes the default database. The connection string is rebuilt so that every
    /// new connection opens in that schema, which makes unqualified table, procedure
    /// and function names resolve correctly.
    /// </summary>
    public bool SetDefaultDatabase(string? database)
    {
        string? normalised = string.IsNullOrWhiteSpace(database) ? null : database.Trim();

        if (string.Equals(DefaultDatabase, normalised, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        DefaultDatabase = normalised;

        if (Current is not null)
        {
            ConnectionOptions options = Current with { Database = normalised };
            ConnectionString = BuildBuilder(options).ConnectionString;
            Current = options;
        }

        MySqlConnection.ClearAllPools();

        StateChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public async Task<bool> TestAsync(ConnectionOptions options, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection = new MySqlConnection(BuildBuilder(options).ConnectionString);
            await connection.OpenAsync(cancellationToken);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public void Disconnect()
    {
        if (!IsConnected && ConnectionString.Length == 0)
        {
            return;
        }

        IsConnected = false;
        ConnectionString = string.Empty;
        ServerVersion = string.Empty;
        ServerDescription = string.Empty;
        Current = null;
        DefaultDatabase = null;

        MySqlConnection.ClearAllPools();
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public MySqlConnection CreateConnection()
    {
        if (ConnectionString.Length == 0)
        {
            throw new InvalidOperationException("Not connected to a MySQL server.");
        }

        return new MySqlConnection(ConnectionString);
    }

    public string DescribeServer(string version)
    {
        if (string.IsNullOrWhiteSpace(version))
        {
            return "MySQL";
        }

        string first = version.Split('-')[0];
        return $"MySQL {first}";
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Disconnect();
    }
}
