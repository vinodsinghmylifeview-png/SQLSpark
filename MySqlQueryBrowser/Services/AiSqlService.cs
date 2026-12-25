using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MySqlQueryBrowser.App;

namespace MySqlQueryBrowser.Services;

public sealed record AiProviderPreset(
    string Name,
    string EndpointUrl,
    string DefaultModel,
    bool RequiresApiKey,
    string KeyHint,
    IReadOnlyList<string> SuggestedModels);

public sealed record AiChatMessage(string Role, string Content);

public sealed record AiSqlResponse(string RawText, string ExtractedSql);

/// <summary>
/// Converts natural-language chat prompts into MySQL statements, stored procedures,
/// and functions using any OpenAI-compatible <c>/chat/completions</c> endpoint
/// (defaulting to the Google Gemini free tier).
/// </summary>
public sealed class AiSqlService
{
    private static readonly HttpClient SharedClient = new() { Timeout = TimeSpan.FromSeconds(90) };

    private static readonly Regex SqlFenceRegex = new(
        @"```(?:sql|mysql)?\s*\r?\n(?<code>[\s\S]*?)```",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static IReadOnlyList<AiProviderPreset> Presets { get; } = new[]
    {
        new AiProviderPreset(
            "Google Gemini",
            "https://generativelanguage.googleapis.com/v1beta/openai/chat/completions",
            "gemini-3.5-flash-lite",
            true,
            "Free API key from Google AI Studio (aistudio.google.com)",
            new[]
            {
                "gemini-3.5-flash-lite",
                "gemini-2.5-flash",
                "gemini-2.5-pro",
                "gemini-2.0-flash",
                "gemini-2.0-flash-lite"
            }),
        new AiProviderPreset(
            "OpenAI (ChatGPT)",
            "https://api.openai.com/v1/chat/completions",
            "gpt-4.1-mini",
            true,
            "API key from platform.openai.com",
            new[]
            {
                "gpt-4.1",
                "gpt-4.1-mini",
                "gpt-4.1-nano",
                "gpt-4o",
                "gpt-4o-mini",
                "o3-mini"
            }),
        new AiProviderPreset(
            "Groq",
            "https://api.groq.com/openai/v1/chat/completions",
            "llama-3.3-70b-versatile",
            true,
            "Free API key from console.groq.com",
            new[]
            {
                "llama-3.3-70b-versatile",
                "llama-3.1-8b-instant",
                "meta-llama/llama-4-scout-17b-16e-instruct",
                "deepseek-r1-distill-llama-70b",
                "qwen-qwq-32b"
            }),
        new AiProviderPreset(
            "OpenRouter (Free)",
            "https://openrouter.ai/api/v1/chat/completions",
            "meta-llama/llama-3.3-70b-instruct:free",
            true,
            "Free API key from openrouter.ai",
            new[]
            {
                "meta-llama/llama-3.3-70b-instruct:free",
                "deepseek/deepseek-r1:free",
                "deepseek/deepseek-chat-v3-0324:free",
                "qwen/qwen-2.5-coder-32b-instruct:free",
                "google/gemini-2.0-flash-exp:free",
                "mistralai/mistral-small-3.1-24b-instruct:free"
            }),
        new AiProviderPreset(
            "DeepSeek",
            "https://api.deepseek.com/v1/chat/completions",
            "deepseek-chat",
            true,
            "API key from platform.deepseek.com",
            new[]
            {
                "deepseek-chat",
                "deepseek-reasoner"
            }),
        new AiProviderPreset(
            "Mistral AI",
            "https://api.mistral.ai/v1/chat/completions",
            "codestral-latest",
            true,
            "API key from console.mistral.ai",
            new[]
            {
                "codestral-latest",
                "mistral-large-latest",
                "mistral-small-latest",
                "devstral-small-latest"
            }),
        new AiProviderPreset(
            "xAI (Grok)",
            "https://api.x.ai/v1/chat/completions",
            "grok-3-mini",
            true,
            "API key from console.x.ai",
            new[]
            {
                "grok-3",
                "grok-3-mini",
                "grok-2-latest"
            }),
        new AiProviderPreset(
            "Together AI",
            "https://api.together.xyz/v1/chat/completions",
            "Qwen/Qwen2.5-Coder-32B-Instruct",
            true,
            "API key from api.together.xyz",
            new[]
            {
                "Qwen/Qwen2.5-Coder-32B-Instruct",
                "meta-llama/Llama-3.3-70B-Instruct-Turbo",
                "deepseek-ai/DeepSeek-V3"
            }),
        new AiProviderPreset(
            "Ollama (Local)",
            "http://localhost:11434/v1/chat/completions",
            "qwen2.5-coder",
            false,
            "Runs locally; no API key required",
            new[]
            {
                "qwen2.5-coder",
                "qwen2.5-coder:14b",
                "llama3.2",
                "deepseek-r1:8b",
                "codellama",
                "sqlcoder"
            }),
        new AiProviderPreset(
            "LM Studio (Local)",
            "http://localhost:1234/v1/chat/completions",
            "local-model",
            false,
            "Runs locally on port 1234; no API key required",
            new[]
            {
                "local-model",
                "qwen2.5-coder-7b-instruct",
                "deepseek-coder-v2-lite-instruct"
            }),
        new AiProviderPreset(
            "Custom OpenAI-compatible",
            string.Empty,
            string.Empty,
            false,
            "Optional API key for your custom endpoint",
            Array.Empty<string>())
    };

    public async Task<AiSqlResponse> SendAsync(
        AiSettings settings,
        string? activeDatabase,
        SchemaCache? schemaCache,
        IReadOnlyList<AiChatMessage> history,
        CancellationToken cancellationToken = default)
    {
        string endpoint = settings.EndpointUrl.Trim();
        if (string.IsNullOrWhiteSpace(endpoint))
        {
            throw new InvalidOperationException("Configure an AI endpoint URL in Settings first.");
        }

        string model = settings.Model.Trim();
        if (string.IsNullOrWhiteSpace(model))
        {
            throw new InvalidOperationException("Configure an AI model name in Settings first.");
        }

        AiProviderPreset? preset = Presets.FirstOrDefault(p =>
            string.Equals(p.Name, settings.Provider, StringComparison.OrdinalIgnoreCase));

        string apiKey = settings.GetApiKey();
        if ((preset?.RequiresApiKey ?? false) && string.IsNullOrWhiteSpace(apiKey))
        {
            throw new InvalidOperationException($"Enter your {settings.Provider} API key in Settings first.");
        }

        string systemPrompt = BuildSystemPrompt(activeDatabase, schemaCache, settings.IncludeSchemaContext);
        string requestJson = BuildRequestJson(model, systemPrompt, history);

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(requestJson, Encoding.UTF8, "application/json")
        };

        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        }

        using HttpResponseMessage response = await SharedClient.SendAsync(request, cancellationToken);
        string body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            string message = TryReadErrorMessage(body);
            throw new InvalidOperationException($"AI request failed ({(int)response.StatusCode}): {message}");
        }

        string content = ParseResponseContent(body);
        return new AiSqlResponse(content, ExtractSqlBlock(content));
    }

    public static string BuildSystemPrompt(string? activeDatabase, SchemaCache? schemaCache, bool includeSchema)
    {
        StringBuilder sb = new();
        sb.AppendLine("You are an expert MySQL assistant embedded inside SQLSpark, a modern MySQL client.");
        sb.AppendLine("Convert the user's natural-language request into accurate, executable MySQL SQL.");
        sb.AppendLine("Rules:");
        sb.AppendLine("- Always place the generated SQL inside a single ```sql ... ``` code block.");
        sb.AppendLine("- Use valid MySQL syntax and backtick-quote identifiers when helpful.");
        sb.AppendLine("- When generating a stored PROCEDURE, FUNCTION, or TRIGGER, wrap it in DELIMITER $$ ... END$$ and restore with DELIMITER ; so it can be saved and reused in any MySQL client.");
        sb.AppendLine("- Keep any explanation outside the SQL block short and clear.");

        if (!string.IsNullOrWhiteSpace(activeDatabase))
        {
            sb.AppendLine($"- Active database: `{activeDatabase}`");
        }

        if (includeSchema && schemaCache is not null && schemaCache.Tables.Count > 0)
        {
            const int maxTables = 60;
            IEnumerable<KeyValuePair<string, List<string>>> ordered = schemaCache.Tables
                .OrderByDescending(kv => !string.IsNullOrWhiteSpace(activeDatabase) &&
                                         kv.Key.StartsWith(activeDatabase + ".", StringComparison.OrdinalIgnoreCase))
                .ThenBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
                .Take(maxTables);

            sb.AppendLine();
            sb.AppendLine("Available schema (tables and columns):");
            foreach (KeyValuePair<string, List<string>> entry in ordered)
            {
                if (schemaCache.Columns.TryGetValue(entry.Key, out List<string>? cols) && cols.Count > 0)
                {
                    sb.AppendLine($"- {entry.Key} ({string.Join(", ", cols.Take(40))})");
                }
                else
                {
                    sb.AppendLine($"- {entry.Key}");
                }
            }
        }

        return sb.ToString().TrimEnd();
    }

    public static string BuildRequestJson(string model, string systemPrompt, IReadOnlyList<AiChatMessage> history)
    {
        var messages = new List<object>(history.Count + 1)
        {
            new { role = "system", content = systemPrompt }
        };

        foreach (AiChatMessage msg in history)
        {
            messages.Add(new { role = msg.Role, content = msg.Content });
        }

        var payload = new
        {
            model,
            messages,
            temperature = 0.2
        };

        return JsonSerializer.Serialize(payload);
    }

    public static string ParseResponseContent(string responseJson)
    {
        using JsonDocument doc = JsonDocument.Parse(responseJson);
        JsonElement root = doc.RootElement;

        if (root.TryGetProperty("choices", out JsonElement choices) &&
            choices.ValueKind == JsonValueKind.Array &&
            choices.GetArrayLength() > 0)
        {
            JsonElement first = choices[0];
            if (first.TryGetProperty("message", out JsonElement message) &&
                message.TryGetProperty("content", out JsonElement content))
            {
                return content.GetString()?.Trim() ?? string.Empty;
            }
        }

        string error = TryReadErrorMessage(responseJson);
        throw new InvalidOperationException($"Unexpected AI response: {error}");
    }

    public static string ExtractSqlBlock(string response)
    {
        if (string.IsNullOrWhiteSpace(response))
        {
            return string.Empty;
        }

        Match match = SqlFenceRegex.Match(response);
        if (match.Success)
        {
            return match.Groups["code"].Value.Trim();
        }

        return response.Trim();
    }

    private static string TryReadErrorMessage(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return "Empty response body.";
        }

        try
        {
            using JsonDocument doc = JsonDocument.Parse(body);
            JsonElement root = doc.RootElement;

            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("error", out JsonElement error))
            {
                if (error.ValueKind == JsonValueKind.String)
                {
                    return error.GetString() ?? body;
                }

                if (error.ValueKind == JsonValueKind.Object &&
                    error.TryGetProperty("message", out JsonElement msg))
                {
                    return msg.GetString() ?? body;
                }
            }

            if (root.ValueKind == JsonValueKind.Array && root.GetArrayLength() > 0)
            {
                JsonElement first = root[0];
                if (first.TryGetProperty("error", out JsonElement arrError) &&
                    arrError.TryGetProperty("message", out JsonElement arrMsg))
                {
                    return arrMsg.GetString() ?? body;
                }
            }
        }
        catch
        {
            // Fall through to raw snippet.
        }

        return body.Length > 300 ? body[..300] + "..." : body;
    }
}
