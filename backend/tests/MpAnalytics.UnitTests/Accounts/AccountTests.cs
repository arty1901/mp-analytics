using MpAnalytics.Core.Accounts;

namespace MpAnalytics.UnitTests.Accounts;

public sealed class AccountTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1798286400);
    private static readonly Guid WorkspaceId = Guid.Parse("018f6b8e-2f5b-7c34-9c2e-2d3c4b5a6978");

    [Fact]
    public void Create_SetsDefaults()
    {
        var account = Account.Create(Marketplace.Wb, "default", Now, workspaceId: WorkspaceId);

        Assert.NotEqual(Guid.Empty, account.Id);
        Assert.Equal(7, account.Id.Version);
        Assert.Equal(WorkspaceId, account.WorkspaceId);
        Assert.Equal(Marketplace.Wb, account.Marketplace);
        Assert.Equal("default", account.Name);
        Assert.True(account.IsActive);
        Assert.False(account.HasCredentials);
        Assert.Null(account.Credential);
        Assert.Null(account.CredentialsUpdatedAt);
        Assert.Equal(Now, account.CreatedAt);
        Assert.Equal(Now, account.UpdatedAt);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(" default ")]
    public void Create_InvalidName_Throws(string name)
    {
        Assert.Throws<ArgumentException>(() => Account.Create(Marketplace.Wb, name, Now));
    }

    [Fact]
    public void SetCredentials_StoresEnvelopeAndActivates()
    {
        var account = Account.Create(Marketplace.Wb, "default", Now, isActive: false);
        var actorId = Guid.NewGuid();
        var later = Now.AddMinutes(5);
        var envelope = Envelope(2);

        account.SetCredentials(envelope, later, actorId);

        Assert.True(account.HasCredentials);
        Assert.NotNull(account.Credential);
        Assert.Equal(account.Id, account.Credential.AccountId);
        Assert.Equal(envelope.KeyId, account.Credential.KeyId);
        Assert.Equal(envelope.WrappedDek, account.Credential.WrappedDek);
        Assert.Equal(envelope.Ciphertext, account.Credential.Ciphertext);
        Assert.Equal(envelope.CipherVersion, account.Credential.CipherVersion);
        Assert.Equal(actorId, account.Credential.UpdatedBy);
        Assert.Equal(later, account.CredentialsUpdatedAt);
        Assert.True(account.IsActive);
        Assert.Equal(later, account.UpdatedAt);
    }

    [Fact]
    public void SetCredentials_Twice_UpdatesExistingCredential()
    {
        var account = Account.Create(Marketplace.Wb, "default", Now);
        account.SetCredentials(Envelope(2, "first"), Now);
        var credential = account.Credential;
        var later = Now.AddMinutes(5);

        account.SetCredentials(Envelope(2, "second"), later);

        Assert.Same(credential, account.Credential);
        Assert.Equal("second"u8.ToArray(), account.Credential!.Ciphertext);
        Assert.Equal(later, account.CredentialsUpdatedAt);
    }

    [Fact]
    public void SetCredentials_NullEnvelope_Throws()
    {
        var account = Account.Create(Marketplace.Wb, "default", Now);

        Assert.Throws<ArgumentNullException>(() => account.SetCredentials(null!, Now));
    }

    [Fact]
    public void RemoveCredentials_ClearsCredentialsAndDeactivates()
    {
        var account = Account.Create(Marketplace.Wb, "default", Now);
        account.SetCredentials(Envelope(2), Now);
        var later = Now.AddHours(1);

        account.RemoveCredentials(later);

        Assert.False(account.HasCredentials);
        Assert.Null(account.Credential);
        Assert.Null(account.CredentialsUpdatedAt);
        Assert.False(account.IsActive);
        Assert.Equal(later, account.UpdatedAt);
    }

    [Fact]
    public void RemoveCredentials_WhenAlreadyEmpty_IsIdempotent()
    {
        var account = Account.Create(Marketplace.Wb, "default", Now);

        account.RemoveCredentials(Now.AddMinutes(1));
        account.RemoveCredentials(Now.AddMinutes(2));

        Assert.False(account.HasCredentials);
        Assert.False(account.IsActive);
    }

    private static AccountCredentialEnvelope Envelope(short version, string ciphertext = "cipher")
        => new("primary", [1, 2, 3], System.Text.Encoding.UTF8.GetBytes(ciphertext), version);
}
