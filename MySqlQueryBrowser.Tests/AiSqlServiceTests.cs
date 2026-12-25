using System.Text.Json;
using MySqlQueryBrowser.App;
using MySqlQueryBrowser.Services;
using Xunit;

namespace MySqlQueryBrowser.Tests;

public class AiSqlServiceTests
{
    [Fact]
    public void ApiKeyRoundTripsThroughDpapiEncryption()
    {
        var settings = new AiSettings();
        settings.SetApiKey("test-gemini-key-123");

        Assert.NotNull(settings.EncryptedApiKey);
        Assert.DoesNotContain("test-gemini-key-123", settings.EncryptedApiKey);
        Assert.Equal("test-gemini-key-123", settings.GetApiKey());

        settings.SetApiKey(null);
        Assert.Null(settings.EncryptedApiKey);
        Assert.Equal(string.Empty, settings.GetApiKey());
    }

    [Fact]
    public void DefaultsToGoogleGeminiFreeEndpoint()
    {
        var settings = new AiSettings();
        Assert.Equal("Google Gemini", settings.Provider);
        Assert.Contains("generativelanguage.googleapis.com", settings.EndpointUrl);
        Assert.Equal("gemini-3.5-flash-lite", settings.Model);
    }

    [Fact]
    public void BuildSystemPromptIncludesDelimiterRuleAndSchema()
    {
        var cache = new SchemaCache();
        cache.AddColumns("shop", "orders", new[] { "id", "customer_id", "total" });

        string prompt = AiSqlService.BuildSystemPrompt("shop", cache, includeSchema: true);

        Assert.Contains("DELIMITER $$", prompt);
        Assert.Contains("Active database: `shop`", prompt);
        Assert.Contains("shop.orders (id, customer_id, total)", prompt);
    }

    [Fact]
    public void BuildSystemPromptOmitsSchemaWhenDisabled()
    {
        var cache = new SchemaCache();
        cache.AddColumns("shop", "orders", new[] { "id", "total" });

        string prompt = AiSqlService.BuildSystemPrompt("shop", cache, includeSchema: false);

        Assert.DoesNotContain("shop.orders", prompt);
    }

    [Fact]
    public void ExtractSqlBlockExtractsFencedSqlIncludingDelimiter()
    {
        const string response = """
            Here is your stored procedure:

            ```sql
            DELIMITER $$
            CREATE PROCEDURE `p`()
            BEGIN
              SELECT 1;
            END$$
            DELIMITER ;
            ```
            """;

        string sql = AiSqlService.ExtractSqlBlock(response);

        Assert.StartsWith("DELIMITER $$", sql);
        Assert.EndsWith("DELIMITER ;", sql);
    }

    [Fact]
    public void BuildRequestJsonProducesOpenAiCompatiblePayload()
    {
        string json = AiSqlService.BuildRequestJson(
            "gemini-2.5-flash",
            "system text",
            new[] { new AiChatMessage("user", "get all users") });

        using JsonDocument doc = JsonDocument.Parse(json);
        Assert.Equal("gemini-2.5-flash", doc.RootElement.GetProperty("model").GetString());
        JsonElement messages = doc.RootElement.GetProperty("messages");
        Assert.Equal(2, messages.GetArrayLength());
        Assert.Equal("system", messages[0].GetProperty("role").GetString());
        Assert.Equal("user", messages[1].GetProperty("role").GetString());
    }

    [Fact]
    public void ParseResponseContentReadsMessageOrThrowsApiError()
    {
        const string okJson = """
            {
              "choices": [
                { "message": { "content": "```sql\nSELECT 1;\n```" } }
              ]
            }
            """;

        Assert.Contains("SELECT 1;", AiSqlService.ParseResponseContent(okJson));

        const string errJson = """{ "error": { "message": "Invalid API key" } }""";
        var ex = Assert.Throws<InvalidOperationException>(() => AiSqlService.ParseResponseContent(errJson));
        Assert.Contains("Invalid API key", ex.Message);
    }
}
