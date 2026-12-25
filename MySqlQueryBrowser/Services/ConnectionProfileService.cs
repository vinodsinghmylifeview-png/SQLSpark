using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using MySqlConnector;

namespace MySqlQueryBrowser.Services;

public sealed class ConnectionProfile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string Name { get; set; } = "New profile";

    public string Host { get; set; } = "localhost";

    public uint Port { get; set; } = 3306;

    public string User { get; set; } = "root";

    public string? EncryptedPassword { get; set; }

    public string? Database { get; set; }

    public string SslMode { get; set; } = nameof(MySqlSslMode.Preferred);

    public uint ConnectionTimeout { get; set; } = 15;

    public uint CommandTimeout { get; set; } = 60;

    public string CharacterSet { get; set; } = "utf8mb4";

    public bool AllowPublicKeyRetrieval { get; set; } = true;

    [JsonIgnore]
    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? $"{User}@{Host}:{Port}" : Name;

    public override string ToString() => DisplayName;

    public void SetPassword(string? password)
    {
        if (string.IsNullOrEmpty(password))
        {
            EncryptedPassword = null;
            return;
        }

        byte[] entropy = Encoding.UTF8.GetBytes("MySqlQueryBrowser.Profile");
        byte[] protectedBytes = ProtectedData.Protect(
            Encoding.UTF8.GetBytes(password),
            entropy,
            DataProtectionScope.CurrentUser);

        EncryptedPassword = Convert.ToBase64String(protectedBytes);
    }

    public string GetPassword()
    {
        if (string.IsNullOrEmpty(EncryptedPassword))
        {
            return string.Empty;
        }

        try
        {
            byte[] entropy = Encoding.UTF8.GetBytes("MySqlQueryBrowser.Profile");
            byte[] plain = ProtectedData.Unprotect(
                Convert.FromBase64String(EncryptedPassword),
                entropy,
                DataProtectionScope.CurrentUser);

            return Encoding.UTF8.GetString(plain);
        }
        catch
        {
            // The password was encrypted by a different user or machine.
            return string.Empty;
        }
    }

    public ConnectionOptions ToOptions() => new()
    {
        Host = Host,
        Port = Port,
        User = User,
        Password = GetPassword(),
        Database = string.IsNullOrWhiteSpace(Database) ? null : Database,
        SslMode = Enum.TryParse(SslMode, out MySqlSslMode ssl) ? ssl : MySqlSslMode.Preferred,
        ConnectionTimeout = ConnectionTimeout,
        CommandTimeout = CommandTimeout,
        CharacterSet = CharacterSet,
        AllowPublicKeyRetrieval = AllowPublicKeyRetrieval
    };
}

public sealed class ConnectionProfileService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly List<ConnectionProfile> _profiles = new();

    public IReadOnlyList<ConnectionProfile> Profiles => _profiles;

    public string FilePath => Path.Combine(App.SettingsStore.DirectoryPath, "profiles.json");

    public void Load()
    {
        _profiles.Clear();

        try
        {
            if (!File.Exists(FilePath))
            {
                return;
            }

            List<ConnectionProfile>? loaded = JsonSerializer.Deserialize<List<ConnectionProfile>>(File.ReadAllText(FilePath), JsonOptions);
            if (loaded is not null)
            {
                _profiles.AddRange(loaded);
            }
        }
        catch
        {
            // Ignore malformed profile files.
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(App.SettingsStore.DirectoryPath);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(_profiles, JsonOptions));
        }
        catch
        {
            // Best effort.
        }
    }

    public void Add(ConnectionProfile profile)
    {
        _profiles.Add(profile);
        Save();
    }

    public void Remove(ConnectionProfile profile)
    {
        _profiles.Remove(profile);
        Save();
    }

    public ConnectionProfile? Find(string? id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return null;
        }

        return _profiles.FirstOrDefault(profile => profile.Id == id);
    }
}
