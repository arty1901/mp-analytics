using System.Text.Json;

namespace MpAnalytics.Core.Accounts;

public static class WbCredentialsCodec
{
    public static string Serialize(string token)
        => JsonSerializer.Serialize(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["token"] = token,
        });

    public static string? TryParseToken(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("token", out var tokenElement)
                || tokenElement.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            var token = tokenElement.GetString();
            return string.IsNullOrWhiteSpace(token) ? null : token;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
