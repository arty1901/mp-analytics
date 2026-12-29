using Microsoft.Extensions.Options;
using MpAnalytics.Core.Accounts;

namespace MpAnalytics.Infrastructure.Security;

public sealed class KeyRingEncryptionKeyProvider : IKeyEncryptionKeyProvider
{
    private readonly Dictionary<string, byte[]> keys;

    public KeyRingEncryptionKeyProvider(IOptions<SecurityOptions> options)
    {
        var resolved = options.Value.ResolveKeys();
        if (resolved.Count == 0)
        {
            throw new InvalidOperationException(
                "Security:TokenEncryptionKey or Security:KeyEncryptionKeys must be configured.");
        }

        keys = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var (keyId, value) in resolved)
        {
            if (!AesGcmSecretProtector.IsValidKey(value))
            {
                throw new InvalidOperationException(
                    $"Security key '{keyId}' must be a base64-encoded 32-byte key.");
            }

            keys[keyId] = Convert.FromBase64String(value);
        }

        ActiveKeyId = options.Value.ResolveActiveKeyId();
        if (!keys.ContainsKey(ActiveKeyId))
        {
            throw new InvalidOperationException(
                $"Security:ActiveKeyId '{ActiveKeyId}' is not present in Security:KeyEncryptionKeys.");
        }
    }

    public string ActiveKeyId { get; }

    public IReadOnlyCollection<string> KeyIds => keys.Keys.ToList();

    public static bool IsValidKeyId(string? value)
        => !string.IsNullOrEmpty(value)
            && value.Length <= 64
            && value.All(character =>
                char.IsAsciiLetterOrDigit(character)
                || character is '_' or '-');

    public bool TryGetKey(string keyId, out ReadOnlyMemory<byte> key)
    {
        if (!string.IsNullOrEmpty(keyId) && keys.TryGetValue(keyId, out var value))
        {
            key = value;
            return true;
        }

        key = ReadOnlyMemory<byte>.Empty;
        return false;
    }
}
