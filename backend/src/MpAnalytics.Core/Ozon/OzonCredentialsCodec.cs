using System.Text.Json;

namespace MpAnalytics.Core.Ozon;

public static class OzonCredentialsCodec
{
    public static string Serialize(OzonCredentials credentials)
    {
        var payload = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["clientId"] = credentials.ClientId,
            ["apiKey"] = credentials.ApiKey,
        };
        if (!string.IsNullOrWhiteSpace(credentials.PerformanceApiKey))
        {
            payload["performanceApiKey"] = credentials.PerformanceApiKey;
        }

        return JsonSerializer.Serialize(payload);
    }

    public static OzonCredentials? TryParse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var clientId = ReadOptionalString(root, "clientId");
            var apiKey = ReadOptionalString(root, "apiKey");
            if (clientId is null || apiKey is null)
            {
                return null;
            }

            var performanceApiKey = ReadOptionalString(root, "performanceApiKey");
            return new OzonCredentials(clientId, apiKey, performanceApiKey);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? ReadOptionalString(JsonElement root, string propertyName)
    {
        if (!root.TryGetProperty(propertyName, out var element)
            || element.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var value = element.GetString();
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
