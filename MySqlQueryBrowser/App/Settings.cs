using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MySqlQueryBrowser.App;

public sealed class AppSettings
{
    public string ThemeMode { get; set; } = nameof(AppThemeMode.Light);

    public int SidebarWidth { get; set; } = 300;

    public int EditorSplitDistance { get; set; } = 460;

    public Int64 MaxRows { get; set; } = 1000000;

    public int CommandTimeoutSeconds { get; set; } = 60;

    public int ConnectionTimeoutSeconds { get; set; } = 15;

    public string SslMode { get; set; } = "Preferred";

    public string CharacterSet { get; set; } = "utf8mb4";

    public bool AllowPublicKeyRetrieval { get; set; } = true;

    public string? LastProfileId { get; set; }

    public bool RestoreSession { get; set; } = true;

    public bool ShowNullsAsText { get; set; } = true;

    public List<SessionTab> OpenTabs { get; set; } = new();

    public string? ActiveTabTitle { get; set; }

    public AiSettings Ai { get; set; } = new();
}

public sealed class AiSettings
{
    private const string Entropy = "MySqlQueryBrowser.AiApiKey";

    public string Provider { get; set; } = "Google Gemini";

    public string EndpointUrl { get; set; } = "https://generativelanguage.googleapis.com/v1beta/openai/chat/completions";

    public string Model { get; set; } = "gemini-3.5-flash-lite";

    public string? EncryptedApiKey { get; set; }

    public bool IncludeSchemaContext { get; set; } = true;

    public void SetApiKey(string? apiKey)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            EncryptedApiKey = null;
            return;
        }

        byte[] protectedBytes = ProtectedData.Protect(
            Encoding.UTF8.GetBytes(apiKey.Trim()),
            Encoding.UTF8.GetBytes(Entropy),
            DataProtectionScope.CurrentUser);

        EncryptedApiKey = Convert.ToBase64String(protectedBytes);
    }

    public string GetApiKey()
    {
        if (string.IsNullOrEmpty(EncryptedApiKey))
        {
            return string.Empty;
        }

        try
        {
            byte[] plain = ProtectedData.Unprotect(
                Convert.FromBase64String(EncryptedApiKey),
                Encoding.UTF8.GetBytes(Entropy),
                DataProtectionScope.CurrentUser);

            return Encoding.UTF8.GetString(plain);
        }
        catch
        {
            return string.Empty;
        }
    }
}

public sealed class SessionTab
{
    public string Title { get; set; } = "Query";

    public string Text { get; set; } = string.Empty;

    public int CaretPosition { get; set; }
}

public static class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly object Gate = new();
    private static AppSettings _current = new();

    public static string DirectoryPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "MySqlQueryBrowser");

    public static string SettingsPath => Path.Combine(DirectoryPath, "settings.json");

    public static AppSettings Current
    {
        get
        {
            lock (Gate)
            {
                return _current;
            }
        }
    }

    public static void Load()
    {
        lock (Gate)
        {
            try
            {
                if (File.Exists(SettingsPath))
                {
                    string json = File.ReadAllText(SettingsPath);
                    _current = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
                    return;
                }
            }
            catch
            {
                // Corrupt settings should never prevent the app from starting.
            }

            _current = new AppSettings();
        }
    }

    public static void Save()
    {
        lock (Gate)
        {
            try
            {
                Directory.CreateDirectory(DirectoryPath);
                string json = JsonSerializer.Serialize(_current, JsonOptions);
                File.WriteAllText(SettingsPath, json);
            }
            catch
            {
                // Persisting settings is best-effort.
            }
        }
    }

    public static AppThemeMode ResolveThemeMode()
    {
        return Enum.TryParse(Current.ThemeMode, out AppThemeMode mode) ? mode : AppThemeMode.Light;
    }
}
