namespace MpAnalytics.Core.Accounts;

public sealed class Account
{
    public const string DefaultName = "default";

    private Account()
    {
        Name = string.Empty;
    }

    private Account(
        Guid id,
        Marketplace marketplace,
        string name,
        bool isActive,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt)
    {
        Id = id;
        Marketplace = marketplace;
        Name = name;
        IsActive = isActive;
        CreatedAt = createdAt;
        UpdatedAt = updatedAt;
    }

    public Guid Id { get; private set; }

    public Marketplace Marketplace { get; private set; }

    public string Name { get; private set; }

    public string? EncryptedCredentials { get; private set; }

    public DateTimeOffset? CredentialsUpdatedAt { get; private set; }

    public bool IsActive { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public bool HasCredentials => !string.IsNullOrEmpty(EncryptedCredentials);

    public static Account Create(
        Marketplace marketplace,
        string name,
        DateTimeOffset now,
        bool isActive = true)
    {
        if (string.IsNullOrWhiteSpace(name)
            || !string.Equals(name, name.Trim(), StringComparison.Ordinal))
        {
            throw new ArgumentException(
                "Account name must be non-empty and trimmed.",
                nameof(name));
        }

        return new Account(
            Guid.CreateVersion7(),
            marketplace,
            name,
            isActive,
            now,
            now);
    }

    public void SetCredentials(string encryptedCredentials, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(encryptedCredentials))
        {
            throw new ArgumentException(
                "Encrypted credentials must not be empty.",
                nameof(encryptedCredentials));
        }

        EncryptedCredentials = encryptedCredentials;
        CredentialsUpdatedAt = now;
        IsActive = true;
        UpdatedAt = now;
    }

    public void RemoveCredentials(DateTimeOffset now)
    {
        EncryptedCredentials = null;
        CredentialsUpdatedAt = null;
        IsActive = false;
        UpdatedAt = now;
    }
}
