using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using MpAnalytics.Core.Accounts;

namespace MpAnalytics.Infrastructure.Security;

public sealed class AesGcmSecretProtector : ISecretProtector
{
    private const string VersionPrefix = "v1.";
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const int KeySize = 32;

    private static ReadOnlySpan<byte> AssociatedData => "mp-analytics:secret:v1"u8;

    private readonly byte[] key;

    public AesGcmSecretProtector(IOptions<SecurityOptions> options)
    {
        key = DecodeKey(options.Value.TokenEncryptionKey);
    }

    public static bool IsValidKey(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        try
        {
            return Convert.FromBase64String(value).Length == KeySize;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    public string Protect(string plaintext)
    {
        ArgumentNullException.ThrowIfNull(plaintext);

        var plainBytes = Encoding.UTF8.GetBytes(plaintext);
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var ciphertext = new byte[plainBytes.Length];
        var tag = new byte[TagSize];

        using (var aes = new AesGcm(key, TagSize))
        {
            aes.Encrypt(nonce, plainBytes, ciphertext, tag, AssociatedData);
        }

        var payload = new byte[NonceSize + TagSize + ciphertext.Length];
        nonce.CopyTo(payload, 0);
        tag.CopyTo(payload, NonceSize);
        ciphertext.CopyTo(payload, NonceSize + TagSize);

        return VersionPrefix + Convert.ToBase64String(payload);
    }

    public bool TryUnprotect(string protectedValue, out string plaintext)
    {
        plaintext = string.Empty;

        if (string.IsNullOrEmpty(protectedValue)
            || !protectedValue.StartsWith(VersionPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        byte[] payload;
        try
        {
            payload = Convert.FromBase64String(protectedValue[VersionPrefix.Length..]);
        }
        catch (FormatException)
        {
            return false;
        }

        if (payload.Length < NonceSize + TagSize)
        {
            return false;
        }

        var nonce = payload.AsSpan(0, NonceSize);
        var tag = payload.AsSpan(NonceSize, TagSize);
        var ciphertext = payload.AsSpan(NonceSize + TagSize);
        var plainBytes = new byte[ciphertext.Length];

        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(nonce, ciphertext, tag, plainBytes, AssociatedData);
        }
        catch (CryptographicException)
        {
            return false;
        }

        plaintext = Encoding.UTF8.GetString(plainBytes);
        return true;
    }

    private static byte[] DecodeKey(string keyValue)
    {
        if (string.IsNullOrWhiteSpace(keyValue))
        {
            throw new InvalidOperationException("Security:TokenEncryptionKey is not configured.");
        }

        byte[] decoded;
        try
        {
            decoded = Convert.FromBase64String(keyValue);
        }
        catch (FormatException exception)
        {
            throw new InvalidOperationException(
                "Security:TokenEncryptionKey must be a base64-encoded 32-byte key.",
                exception);
        }

        if (decoded.Length != KeySize)
        {
            throw new InvalidOperationException(
                "Security:TokenEncryptionKey must decode to 32 bytes.");
        }

        return decoded;
    }
}
