using System.Security.Cryptography;
using System.Text;
using MpAnalytics.Core.Accounts;

namespace MpAnalytics.Infrastructure.Security;

public sealed class EnvelopeCredentialProtector(IKeyEncryptionKeyProvider keyProvider)
    : IAccountCredentialProtector
{
    private const string LegacyVersionPrefix = "v1.";
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const int KeySize = 32;

    private static ReadOnlySpan<byte> LegacyAssociatedData => "mp-analytics:secret:v1"u8;

    public AccountCredentialEnvelope Protect(
        Guid workspaceId,
        Guid accountId,
        Marketplace marketplace,
        string plaintext)
    {
        ArgumentNullException.ThrowIfNull(plaintext);

        var activeKeyId = keyProvider.ActiveKeyId;
        if (!keyProvider.TryGetKey(activeKeyId, out var kek))
        {
            throw new InvalidOperationException(
                $"Active encryption key '{activeKeyId}' is not configured.");
        }

        var dek = RandomNumberGenerator.GetBytes(KeySize);
        var plainBytes = Encoding.UTF8.GetBytes(plaintext);
        try
        {
            var ciphertext = Encrypt(
                dek,
                plainBytes,
                BuildCredentialAad(workspaceId, accountId, marketplace));
            var wrappedDek = Encrypt(
                kek.Span,
                dek,
                BuildDekAad(activeKeyId, workspaceId, accountId, marketplace));
            return new AccountCredentialEnvelope(
                activeKeyId,
                wrappedDek,
                ciphertext,
                AccountCredentialEnvelope.CurrentCipherVersion);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(dek);
            CryptographicOperations.ZeroMemory(plainBytes);
        }
    }

    public bool TryUnprotect(
        Guid workspaceId,
        Guid accountId,
        Marketplace marketplace,
        AccountCredentialEnvelope envelope,
        out string plaintext)
    {
        plaintext = string.Empty;
        if (envelope.CipherVersion != AccountCredentialEnvelope.CurrentCipherVersion
            || envelope.WrappedDek.Length == 0
            || envelope.Ciphertext.Length == 0
            || !keyProvider.TryGetKey(envelope.KeyId, out var kek))
        {
            return false;
        }

        if (!TryDecrypt(
                kek.Span,
                envelope.WrappedDek,
                BuildDekAad(envelope.KeyId, workspaceId, accountId, marketplace),
                out var dek))
        {
            return false;
        }

        try
        {
            if (dek.Length != KeySize)
            {
                return false;
            }

            if (!TryDecrypt(
                    dek,
                    envelope.Ciphertext,
                    BuildCredentialAad(workspaceId, accountId, marketplace),
                    out var plainBytes))
            {
                return false;
            }

            plaintext = Encoding.UTF8.GetString(plainBytes);
            CryptographicOperations.ZeroMemory(plainBytes);
            return true;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(dek);
        }
    }

    public AccountCredentialEnvelope Rewrap(
        Guid workspaceId,
        Guid accountId,
        Marketplace marketplace,
        AccountCredentialEnvelope envelope)
    {
        ArgumentNullException.ThrowIfNull(envelope);

        if (envelope.CipherVersion != AccountCredentialEnvelope.CurrentCipherVersion)
        {
            throw new CryptographicException("Unsupported credential cipher version.");
        }

        if (!keyProvider.TryGetKey(envelope.KeyId, out var oldKek)
            || !TryDecrypt(
                oldKek.Span,
                envelope.WrappedDek,
                BuildDekAad(envelope.KeyId, workspaceId, accountId, marketplace),
                out var dek))
        {
            throw new CryptographicException("Credential envelope cannot be unwrapped.");
        }

        try
        {
            var activeKeyId = keyProvider.ActiveKeyId;
            if (!keyProvider.TryGetKey(activeKeyId, out var newKek))
            {
                throw new InvalidOperationException(
                    $"Active encryption key '{activeKeyId}' is not configured.");
            }

            var wrappedDek = Encrypt(
                newKek.Span,
                dek,
                BuildDekAad(activeKeyId, workspaceId, accountId, marketplace));
            return envelope with
            {
                KeyId = activeKeyId,
                WrappedDek = wrappedDek,
            };
        }
        finally
        {
            CryptographicOperations.ZeroMemory(dek);
        }
    }

    public bool TryUnprotectLegacy(string protectedValue, out string plaintext)
    {
        plaintext = string.Empty;
        if (string.IsNullOrEmpty(protectedValue)
            || !protectedValue.StartsWith(LegacyVersionPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        byte[] payload;
        try
        {
            payload = Convert.FromBase64String(protectedValue[LegacyVersionPrefix.Length..]);
        }
        catch (FormatException)
        {
            return false;
        }

        if (payload.Length < NonceSize + TagSize)
        {
            return false;
        }

        foreach (var keyId in keyProvider.KeyIds)
        {
            if (keyProvider.TryGetKey(keyId, out var key)
                && TryDecrypt(key.Span, payload, LegacyAssociatedData, out var plainBytes))
            {
                plaintext = Encoding.UTF8.GetString(plainBytes);
                CryptographicOperations.ZeroMemory(plainBytes);
                return true;
            }
        }

        return false;
    }

    private static byte[] BuildCredentialAad(
        Guid workspaceId,
        Guid accountId,
        Marketplace marketplace)
        => Encoding.UTF8.GetBytes(
            $"mp-analytics:credential:v2:{workspaceId:D}:{accountId:D}:{MarketplaceCode(marketplace)}");

    private static byte[] BuildDekAad(
        string keyId,
        Guid workspaceId,
        Guid accountId,
        Marketplace marketplace)
        => Encoding.UTF8.GetBytes(
            $"mp-analytics:dek:v2:{keyId}:{workspaceId:D}:{accountId:D}:{MarketplaceCode(marketplace)}");

    private static string MarketplaceCode(Marketplace marketplace)
        => marketplace switch
        {
            Marketplace.Wb => "wb",
            Marketplace.Ozon => "ozon",
            _ => throw new ArgumentOutOfRangeException(nameof(marketplace), marketplace, null),
        };

    private static byte[] Encrypt(
        ReadOnlySpan<byte> key,
        ReadOnlySpan<byte> plaintext,
        ReadOnlySpan<byte> associatedData)
    {
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[TagSize];

        using (var aes = new AesGcm(key, TagSize))
        {
            aes.Encrypt(nonce, plaintext, ciphertext, tag, associatedData);
        }

        var payload = new byte[NonceSize + TagSize + ciphertext.Length];
        nonce.CopyTo(payload, 0);
        tag.CopyTo(payload, NonceSize);
        ciphertext.CopyTo(payload, NonceSize + TagSize);
        CryptographicOperations.ZeroMemory(nonce);
        CryptographicOperations.ZeroMemory(tag);
        CryptographicOperations.ZeroMemory(ciphertext);
        return payload;
    }

    private static bool TryDecrypt(
        ReadOnlySpan<byte> key,
        ReadOnlySpan<byte> payload,
        ReadOnlySpan<byte> associatedData,
        out byte[] plaintext)
    {
        plaintext = [];
        if (payload.Length < NonceSize + TagSize)
        {
            return false;
        }

        var nonce = payload[..NonceSize];
        var tag = payload.Slice(NonceSize, TagSize);
        var ciphertext = payload[(NonceSize + TagSize)..];
        var plainBytes = new byte[ciphertext.Length];

        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(nonce, ciphertext, tag, plainBytes, associatedData);
            plaintext = plainBytes;
            return true;
        }
        catch (CryptographicException)
        {
            CryptographicOperations.ZeroMemory(plainBytes);
            return false;
        }
    }
}
