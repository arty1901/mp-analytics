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
        Guid workspaceId,
        Marketplace marketplace,
        string name,
        bool isActive,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt)
    {
        Id = id;
        WorkspaceId = workspaceId;
        Marketplace = marketplace;
        Name = name;
        IsActive = isActive;
        CreatedAt = createdAt;
        UpdatedAt = updatedAt;
    }

    public Guid Id { get; private set; }

    public Guid WorkspaceId { get; private set; }

    public Marketplace Marketplace { get; private set; }

    public string Name { get; private set; }

    public AccountCredential? Credential { get; private set; }

    public DateTimeOffset? CredentialsUpdatedAt => Credential?.UpdatedAt;

    public bool IsActive { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public bool HasCredentials => Credential is not null;

    public static Account Create(
        Marketplace marketplace,
        string name,
        DateTimeOffset now,
        bool isActive = true,
        Guid workspaceId = default)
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
            workspaceId,
            marketplace,
            name,
            isActive,
            now,
            now);
    }

    public void SetCredentials(
        AccountCredentialEnvelope envelope,
        DateTimeOffset now,
        Guid? updatedBy = null)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        if (Credential is null)
        {
            Credential = AccountCredential.Create(Id, envelope, now, updatedBy);
        }
        else
        {
            Credential.Update(envelope, now, updatedBy);
        }

        IsActive = true;
        UpdatedAt = now;
    }

    public void RemoveCredentials(DateTimeOffset now)
    {
        Credential = null;
        IsActive = false;
        UpdatedAt = now;
    }
}
