using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;

namespace MySqlQueryBrowser.Services;

public sealed record UpdateInfo(
    string TagName,
    string VersionText,
    Version ParsedVersion,
    string Title,
    string ReleaseNotes,
    string ReleaseUrl,
    string? DownloadUrl,
    long? AssetSizeBytes);

/// <summary>
/// Checks GitHub Releases for newer versions of SQLSpark and downloads the installer asset.
/// </summary>
public sealed class UpdateService
{
    public const string LatestReleaseApiUrl =
        "https://api.github.com/repos/vinodsinghmylifeview-png/SQLSpark/releases/latest";

    public const string ReleasesPageUrl =
        "https://github.com/vinodsinghmylifeview-png/SQLSpark/releases";

    private static readonly HttpClient SharedClient = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("SQLSpark", "2.1"));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    public static Version ParseVersion(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return new Version(0, 0);
        }

        string cleaned = raw.Trim();
        if (cleaned.StartsWith('v') || cleaned.StartsWith('V'))
        {
            cleaned = cleaned[1..];
        }

        int plus = cleaned.IndexOf('+');
        if (plus >= 0) cleaned = cleaned[..plus];

        int dash = cleaned.IndexOf('-');
        if (dash >= 0) cleaned = cleaned[..dash];

        if (Version.TryParse(cleaned, out Version? parsed))
        {
            return new Version(
                Math.Max(0, parsed.Major),
                Math.Max(0, parsed.Minor),
                Math.Max(0, parsed.Build),
                Math.Max(0, parsed.Revision));
        }

        return new Version(0, 0);
    }

    public async Task<UpdateInfo?> CheckForUpdateAsync(string currentVersionText, CancellationToken cancellationToken = default)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(TimeSpan.FromSeconds(15));

        using HttpResponseMessage response = await SharedClient.GetAsync(LatestReleaseApiUrl, cts.Token);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        string json = await response.Content.ReadAsStringAsync(cts.Token);

        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement root = doc.RootElement;

        string tagName = root.TryGetProperty("tag_name", out JsonElement tagEl) ? tagEl.GetString() ?? string.Empty : string.Empty;
        string title = root.TryGetProperty("name", out JsonElement nameEl) ? nameEl.GetString() ?? tagName : tagName;
        string notes = root.TryGetProperty("body", out JsonElement bodyEl) ? bodyEl.GetString() ?? string.Empty : string.Empty;
        string releaseUrl = root.TryGetProperty("html_url", out JsonElement urlEl) ? urlEl.GetString() ?? ReleasesPageUrl : ReleasesPageUrl;

        Version latest = ParseVersion(tagName);
        Version current = ParseVersion(currentVersionText);
        if (latest <= current)
        {
            return null;
        }

        string? downloadUrl = null;
        long? assetSize = null;

        if (root.TryGetProperty("assets", out JsonElement assets) && assets.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement asset in assets.EnumerateArray())
            {
                string assetName = asset.TryGetProperty("name", out JsonElement aName) ? aName.GetString() ?? string.Empty : string.Empty;
                if (!assetName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                downloadUrl = asset.TryGetProperty("browser_download_url", out JsonElement dlEl) ? dlEl.GetString() : null;
                if (asset.TryGetProperty("size", out JsonElement szEl) && szEl.TryGetInt64(out long sz))
                {
                    assetSize = sz;
                }

                if (assetName.Contains("Setup", StringComparison.OrdinalIgnoreCase))
                {
                    break;
                }
            }
        }

        string versionText = tagName.TrimStart('v', 'V');
        return new UpdateInfo(tagName, versionText, latest, title, notes, releaseUrl, downloadUrl, assetSize);
    }

    public async Task<string> DownloadInstallerAsync(
        UpdateInfo info,
        IProgress<(long BytesRead, long? TotalBytes)>? progress,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(info.DownloadUrl))
        {
            throw new InvalidOperationException("This release does not have a setup executable attached.");
        }

        string safeTag = string.Concat(info.TagName.Where(c => char.IsLetterOrDigit(c) || c == '.' || c == '-' || c == '_'));
        string tempDir = Path.Combine(Path.GetTempPath(), $"SQLSpark-Update-{safeTag}");
        Directory.CreateDirectory(tempDir);
        string destination = Path.Combine(tempDir, "SQLSpark-Setup.exe");

        using HttpResponseMessage response = await SharedClient.GetAsync(
            info.DownloadUrl,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        response.EnsureSuccessStatusCode();

        long? totalBytes = response.Content.Headers.ContentLength ?? info.AssetSizeBytes;

        await using Stream source = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using FileStream target = new(destination, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);

        byte[] buffer = new byte[81920];
        long totalRead = 0;
        int read;
        while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
        {
            await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            totalRead += read;
            progress?.Report((totalRead, totalBytes));
        }

        return destination;
    }
}
