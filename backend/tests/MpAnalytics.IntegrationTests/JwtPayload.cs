using System.Text.Json;

namespace MpAnalytics.IntegrationTests;

internal static class JwtPayload
{
    internal static JsonDocument Parse(string accessToken)
    {
        var parts = accessToken.Split('.');
        Assert.Equal(3, parts.Length);

        var payload = parts[1].Replace('-', '+').Replace('_', '/');
        payload = payload.PadRight(payload.Length + ((4 - (payload.Length % 4)) % 4), '=');

        return JsonDocument.Parse(Convert.FromBase64String(payload));
    }
}
