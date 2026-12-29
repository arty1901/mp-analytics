namespace MpAnalytics.Core.Auth;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";
    public const string DefaultKeyId = "primary";
    public const int MinLifetimeMinutes = 5;
    public const int MaxLifetimeMinutes = 30;

    public string Issuer { get; set; } = string.Empty;

    public string Audience { get; set; } = string.Empty;

    public string SigningKey { get; set; } = string.Empty;

    public string ActiveKeyId { get; set; } = string.Empty;

    public Dictionary<string, string> SigningKeys { get; set; } = new(StringComparer.Ordinal);

    public TimeSpan Lifetime { get; set; } = TimeSpan.FromMinutes(15);

    public bool UsesKeyRing => SigningKeys is { Count: > 0 };

    public IReadOnlyDictionary<string, string> ResolveSigningKeys()
    {
        if (UsesKeyRing)
        {
            return SigningKeys;
        }

        if (string.IsNullOrWhiteSpace(SigningKey))
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [DefaultKeyId] = SigningKey,
        };
    }

    public string ResolveActiveKeyId()
        => UsesKeyRing ? ActiveKeyId : DefaultKeyId;
}
