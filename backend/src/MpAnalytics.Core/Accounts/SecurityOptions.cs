namespace MpAnalytics.Core.Accounts;

public sealed class SecurityOptions
{
    public const string SectionName = "Security";

    public const string DefaultKeyId = "primary";

    public string TokenEncryptionKey { get; set; } = string.Empty;

    public string ActiveKeyId { get; set; } = string.Empty;

    public Dictionary<string, string> KeyEncryptionKeys { get; set; } = new(StringComparer.Ordinal);

    public bool UsesKeyRing => KeyEncryptionKeys is { Count: > 0 };

    public string ResolveActiveKeyId()
        => UsesKeyRing
            ? (string.IsNullOrWhiteSpace(ActiveKeyId) ? DefaultKeyId : ActiveKeyId)
            : DefaultKeyId;

    public IReadOnlyDictionary<string, string> ResolveKeys()
    {
        if (UsesKeyRing)
        {
            return KeyEncryptionKeys;
        }

        return string.IsNullOrWhiteSpace(TokenEncryptionKey)
            ? new Dictionary<string, string>(StringComparer.Ordinal)
            : new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [DefaultKeyId] = TokenEncryptionKey,
            };
    }
}
