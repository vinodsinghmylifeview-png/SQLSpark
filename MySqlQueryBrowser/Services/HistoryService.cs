using System.Text.Json;
using System.Text.Json.Serialization;
using MySqlQueryBrowser.App;

namespace MySqlQueryBrowser.Services;

public sealed class HistoryEntry
{
    public string Sql { get; set; } = string.Empty;

    public DateTime Timestamp { get; set; } = DateTime.Now;

    public long ElapsedMs { get; set; }

    public int RowCount { get; set; }

    public bool Failed { get; set; }

    public string? Error { get; set; }
}

public sealed class Snippet
{
    public string Name { get; set; } = string.Empty;

    public string Sql { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;
}

public sealed class HistoryService
{
    private const int MaxEntries = 500;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly List<HistoryEntry> _entries = new();

    public IReadOnlyList<HistoryEntry> Entries => _entries;

    public void Add(HistoryEntry entry)
    {
        if (string.IsNullOrWhiteSpace(entry.Sql))
        {
            return;
        }

        _entries.Insert(0, entry);

        if (_entries.Count > MaxEntries)
        {
            _entries.RemoveRange(MaxEntries, _entries.Count - MaxEntries);
        }
    }

    public void Clear() => _entries.Clear();

    public void Remove(HistoryEntry entry) => _entries.Remove(entry);

    public void Load()
    {
        _entries.Clear();

        try
        {
            string path = Path.Combine(SettingsStore.DirectoryPath, "history.json");
            if (!File.Exists(path))
            {
                return;
            }

            List<HistoryEntry>? loaded = JsonSerializer.Deserialize<List<HistoryEntry>>(File.ReadAllText(path), JsonOptions);
            if (loaded is not null)
            {
                _entries.AddRange(loaded);
            }
        }
        catch
        {
            // History is a convenience; failures must never break the app.
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(SettingsStore.DirectoryPath);
            string path = Path.Combine(SettingsStore.DirectoryPath, "history.json");
            File.WriteAllText(path, JsonSerializer.Serialize(_entries, JsonOptions));
        }
        catch
        {
            // Best effort.
        }
    }
}

public sealed class SnippetService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly List<Snippet> _snippets = new();

    public IReadOnlyList<Snippet> Snippets => _snippets;

    public void Load()
    {
        _snippets.Clear();

        try
        {
            string path = Path.Combine(SettingsStore.DirectoryPath, "snippets.json");
            if (!File.Exists(path))
            {
                return;
            }

            List<Snippet>? loaded = JsonSerializer.Deserialize<List<Snippet>>(File.ReadAllText(path), JsonOptions);
            if (loaded is not null)
            {
                _snippets.AddRange(loaded);
            }
        }
        catch
        {
            // Ignore malformed snippet files.
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(SettingsStore.DirectoryPath);
            string path = Path.Combine(SettingsStore.DirectoryPath, "snippets.json");
            File.WriteAllText(path, JsonSerializer.Serialize(_snippets, JsonOptions));
        }
        catch
        {
            // Best effort.
        }
    }

    public void Add(Snippet snippet)
    {
        _snippets.Add(snippet);
        Save();
    }

    public void Remove(Snippet snippet)
    {
        _snippets.Remove(snippet);
        Save();
    }
}
