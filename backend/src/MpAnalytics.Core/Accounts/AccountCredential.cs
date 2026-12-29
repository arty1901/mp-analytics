namespace MpAnalytics.Core.Accounts;

public sealed class AccountCredential
{
    private AccountCredential()
    {
        KeyId = string.Empty;
        WrappedDek = [];
        Ciphertext = [];
    }

    private AccountCredential(
        Guid accountId,
        AccountCredentialEnvelope envelope,
        DateTimeOffset updatedAt,
        Guid? updatedBy)
    {
        AccountId = accountId;
        KeyId = envelope.KeyId;
        WrappedDek = envelope.WrappedDek;
        Ciphertext = envelope.Ciphertext;
        CipherVersion = envelope.CipherVersion;
        UpdatedAt = updatedAt;
        UpdatedBy = updatedBy;
    }

    public Guid AccountId { get; private set; }

    public string KeyId { get; private set; }

    public byte[] WrappedDek { get; private set; }

    public byte[] Ciphertext { get; private set; }

    public short CipherVersion { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public AccountCredentialEnvelope ToEnvelope()
        => new(KeyId, WrappedDek, Ciphertext, CipherVersion);

    public static AccountCredential Create(
        Guid accountId,
        AccountCredentialEnvelope envelope,
        DateTimeOffset updatedAt,
        Guid? updatedBy = null)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        ValidateEnvelope(envelope);
        if (accountId == Guid.Empty)
        {
            throw new ArgumentException("Account ID must not be empty.", nameof(accountId));
        }

        return new AccountCredential(accountId, envelope, updatedAt, updatedBy);
    }

    public void Update(
        AccountCredentialEnvelope envelope,
        DateTimeOffset updatedAt,
        Guid? updatedBy = null)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        ValidateEnvelope(envelope);
        KeyId = envelope.KeyId;
        WrappedDek = envelope.WrappedDek;
        Ciphertext = envelope.Ciphertext;
        CipherVersion = envelope.CipherVersion;
        UpdatedAt = updatedAt;
        UpdatedBy = updatedBy;
    }

    public void Rewrap(
        string keyId,
        byte[] wrappedDek,
        DateTimeOffset updatedAt)
    {
        if (string.IsNullOrWhiteSpace(keyId))
        {
            throw new ArgumentException("Key ID must not be empty.", nameof(keyId));
        }

        if (wrappedDek.Length == 0)
        {
            throw new ArgumentException("Wrapped DEK must not be empty.", nameof(wrappedDek));
        }

        KeyId = keyId;
        WrappedDek = wrappedDek;
        UpdatedAt = updatedAt;
    }

    private static void ValidateEnvelope(AccountCredentialEnvelope envelope)
    {
        if (string.IsNullOrWhiteSpace(envelope.KeyId))
        {
            throw new ArgumentException("Envelope key ID must not be empty.", nameof(envelope));
        }

        if (envelope.WrappedDek.Length == 0)
        {
            throw new ArgumentException("Envelope wrapped DEK must not be empty.", nameof(envelope));
        }

        if (envelope.Ciphertext.Length == 0)
        {
            throw new ArgumentException("Envelope ciphertext must not be empty.", nameof(envelope));
        }

        if (envelope.CipherVersion <= 0)
        {
            throw new ArgumentException(
                "Envelope cipher version must be positive.",
                nameof(envelope));
        }
    }
}
