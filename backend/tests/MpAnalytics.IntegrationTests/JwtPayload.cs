using System.Text.Json;

namespace MpAnalytics.IntegrationTests;

internal static class JwtPayload
{
    internal static JsonDocument Parse(string accessToken)
    {
        var parts = accessToken.Split('.');
        Assert.Equal(3, parts.Length);
        return ParsePart(parts[1]);
    }

    internal static JsonDocument ParseHeader(string accessToken)
    {
        var parts = accessToken.Split('.');
        Assert.Equal(3, parts.Length);
        return ParsePart(parts[0]);
    }

    private static JsonDocument ParsePart(string part)
    {
        var value = part.Replace('-', '+').Replace('_', '/');
        value = value.PadRight(value.Length + ((4 - (value.Length % 4)) % 4), '=');
        return JsonDocument.Parse(Convert.FromBase64String(value));
    }
}
