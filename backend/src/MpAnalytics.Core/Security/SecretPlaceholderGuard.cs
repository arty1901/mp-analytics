namespace MpAnalytics.Core.Security;

public static class SecretPlaceholderGuard
{
    public const string DevTokenEncryptionKey =
        "bXAtYW5hbHl0aWNzLWRldi1vbmx5LTMyYnl0ZS1rZXk=";

    public const string DevStorageSecretKey = "mp_analytics_dev_password";

    private static readonly string[] PlaceholderMarkers =
    [
        "not-for-production",
        "dev-only",
        "change-me",
        "change_me",
        "replace-me",
        "replace_me",
    ];

    public static bool IsPlaceholder(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        var trimmed = value.Trim();
        if (string.Equals(trimmed, DevTokenEncryptionKey, StringComparison.Ordinal)
            || string.Equals(trimmed, DevStorageSecretKey, StringComparison.Ordinal))
        {
            return true;
        }

        return PlaceholderMarkers.Any(marker =>
            trimmed.Contains(marker, StringComparison.OrdinalIgnoreCase));
    }
}
