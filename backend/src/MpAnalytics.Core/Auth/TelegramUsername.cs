namespace MpAnalytics.Core.Auth;

public static class TelegramUsername
{
    public static string? Normalize(string? username)
    {
        if (string.IsNullOrWhiteSpace(username))
        {
            return null;
        }

        var normalized = username.Trim();
        if (normalized.StartsWith('@'))
        {
            normalized = normalized[1..];
        }

        return normalized.Length == 0 ? null : normalized.ToLowerInvariant();
    }
}
