namespace MpAnalytics.Core.Accounts;

public sealed record AccountCredentialEnvelope(
    string KeyId,
    byte[] WrappedDek,
    byte[] Ciphertext,
    short CipherVersion)
{
    public const short CurrentCipherVersion = 2;
}

public interface IAccountCredentialProtector
{
    AccountCredentialEnvelope Protect(
        Guid workspaceId,
        Guid accountId,
        Marketplace marketplace,
        string plaintext);

    bool TryUnprotect(
        Guid workspaceId,
        Guid accountId,
        Marketplace marketplace,
        AccountCredentialEnvelope envelope,
        out string plaintext);

    AccountCredentialEnvelope Rewrap(
        Guid workspaceId,
        Guid accountId,
        Marketplace marketplace,
        AccountCredentialEnvelope envelope);

    bool TryUnprotectLegacy(string protectedValue, out string plaintext);
}

public interface IKeyEncryptionKeyProvider
{
    string ActiveKeyId { get; }

    IReadOnlyCollection<string> KeyIds { get; }

    bool TryGetKey(string keyId, out ReadOnlyMemory<byte> key);
}
