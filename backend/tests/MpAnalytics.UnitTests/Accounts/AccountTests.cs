using MpAnalytics.Core.Accounts;

namespace MpAnalytics.UnitTests.Accounts;

public sealed class AccountTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1798286400);

    [Fact]
    public void Create_SetsDefaults()
    {
        var account = Account.Create(Marketplace.Wb, "default", Now);

        Assert.NotEqual(Guid.Empty, account.Id);
        Assert.Equal(7, account.Id.Version);
        Assert.Equal(Marketplace.Wb, account.Marketplace);
        Assert.Equal("default", account.Name);
        Assert.True(account.IsActive);
        Assert.False(account.HasCredentials);
        Assert.Null(account.EncryptedCredentials);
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
    public void SetCredentials_StoresEncryptedValueAndActivates()
    {
        var account = Account.Create(Marketplace.Wb, "default", Now, isActive: false);
        var later = Now.AddMinutes(5);

        account.SetCredentials("encrypted-value", later);

        Assert.True(account.HasCredentials);
        Assert.Equal("encrypted-value", account.EncryptedCredentials);
        Assert.Equal(later, account.CredentialsUpdatedAt);
        Assert.True(account.IsActive);
        Assert.Equal(later, account.UpdatedAt);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void SetCredentials_BlankValue_Throws(string encryptedCredentials)
    {
        var account = Account.Create(Marketplace.Wb, "default", Now);

        Assert.Throws<ArgumentException>(() => account.SetCredentials(encryptedCredentials, Now));
    }

    [Fact]
    public void RemoveCredentials_ClearsCredentialsAndDeactivates()
    {
        var account = Account.Create(Marketplace.Wb, "default", Now);
        account.SetCredentials("encrypted-value", Now);
        var later = Now.AddHours(1);

        account.RemoveCredentials(later);

        Assert.False(account.HasCredentials);
        Assert.Null(account.EncryptedCredentials);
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
}
