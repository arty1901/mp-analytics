using System.Text;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Ozon;
using MpAnalytics.UnitTests.Accounts;

namespace MpAnalytics.UnitTests.Ozon;

public sealed class OzonCredentialsServiceTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1798286400);

    [Fact]
    public void CredentialsCodec_RoundTripsWithAndWithoutPerformanceKey()
    {
        var withoutPerformanceKey = OzonCredentialsCodec.Serialize(new OzonCredentials("client-1", "api-key-1"));
        Assert.Equal("""{"clientId":"client-1","apiKey":"api-key-1"}""", withoutPerformanceKey);
        Assert.Equal(
            new OzonCredentials("client-1", "api-key-1"),
            OzonCredentialsCodec.TryParse(withoutPerformanceKey));

        var withPerformanceKey = OzonCredentialsCodec.Serialize(
            new OzonCredentials("client-1", "api-key-1", "performance-key"));
        Assert.Equal(
            """{"clientId":"client-1","apiKey":"api-key-1","performanceApiKey":"performance-key"}""",
            withPerformanceKey);
        Assert.Equal(
            new OzonCredentials("client-1", "api-key-1", "performance-key"),
            OzonCredentialsCodec.TryParse(withPerformanceKey));

        Assert.Null(OzonCredentialsCodec.TryParse(null));
        Assert.Null(OzonCredentialsCodec.TryParse("not json"));
        Assert.Null(OzonCredentialsCodec.TryParse("{}"));
        Assert.Null(OzonCredentialsCodec.TryParse("""{"clientId":"c1"}"""));
        Assert.Null(OzonCredentialsCodec.TryParse("""{"clientId":"  ","apiKey":"k"}"""));
        Assert.Null(OzonCredentialsCodec.TryParse("[]"));
    }

    [Fact]
    public async Task SetCredentialsAsync_ValidCredentials_EncryptsAndStoresThem()
    {
        var accounts = new WbTokenServiceTests.FakeAccountRepository();
        var protector = new WbTokenServiceTests.FakeSecretProtector();
        var validator = new FakeCredentialsValidator { Result = true };
        var service = CreateService(accounts, protector, validator);
        var actorId = Guid.NewGuid();

        var result = await service.SetCredentialsAsync(
            "  ozon-client-1  ",
            "  ozon-api-key-1  ",
            "  perf-key-1  ",
            actorId,
            CancellationToken.None);

        Assert.Equal(OzonCredentialsUpdateStatus.Updated, result.Status);
        Assert.Equal(Now, result.UpdatedAt);
        Assert.True(result.IsActive);
        Assert.True(result.HasPerformanceKey);
        var validated = Assert.Single(validator.Validated);
        Assert.Equal(new OzonCredentials("ozon-client-1", "ozon-api-key-1", "perf-key-1"), validated);
        Assert.Equal(1, protector.ProtectCalls);
        Assert.Equal(
            """{"clientId":"ozon-client-1","apiKey":"ozon-api-key-1","performanceApiKey":"perf-key-1"}""",
            protector.LastPlaintext);
        Assert.Equal(WbTokenServiceTests.FakeAccountRepository.WorkspaceId, protector.LastWorkspaceId);
        Assert.Equal(Marketplace.Ozon, protector.LastMarketplace);
        var account = Assert.Single(accounts.Accounts);
        Assert.Equal(Marketplace.Ozon, account.Marketplace);
        Assert.Equal(Account.DefaultName, account.Name);
        Assert.Equal(account.Id, protector.LastAccountId);
        Assert.Equal(WbTokenServiceTests.FakeSecretProtector.Prefix + protector.LastPlaintext, Decrypt(account));
        Assert.Equal(Now, account.CredentialsUpdatedAt);
        Assert.Equal(actorId, account.Credential!.UpdatedBy);
        Assert.True(account.IsActive);
        Assert.Equal(1, accounts.SaveCalls);
    }

    [Fact]
    public async Task SetCredentialsAsync_WithoutPerformanceKey_StoresOnlyClientIdAndApiKey()
    {
        var accounts = new WbTokenServiceTests.FakeAccountRepository();
        var protector = new WbTokenServiceTests.FakeSecretProtector();
        var validator = new FakeCredentialsValidator { Result = true };
        var service = CreateService(accounts, protector, validator);

        var result = await service.SetCredentialsAsync(
            "ozon-client-1",
            "ozon-api-key-1",
            "   ",
            CancellationToken.None);

        Assert.Equal(OzonCredentialsUpdateStatus.Updated, result.Status);
        Assert.False(result.HasPerformanceKey);
        Assert.Equal("""{"clientId":"ozon-client-1","apiKey":"ozon-api-key-1"}""", protector.LastPlaintext);
        Assert.Null(validator.Validated.Single().PerformanceApiKey);
    }

    [Fact]
    public async Task SetCredentialsAsync_ExistingAccount_ReplacesCredentials()
    {
        var accounts = new WbTokenServiceTests.FakeAccountRepository();
        var existing = Account.Create(Marketplace.Ozon, Account.DefaultName, Now.AddDays(-1));
        existing.SetCredentials(
            WbTokenServiceTests.FakeSecretProtector.CreateEnvelope("old-encrypted"),
            Now.AddDays(-1));
        accounts.Accounts.Add(existing);
        var protector = new WbTokenServiceTests.FakeSecretProtector();
        var validator = new FakeCredentialsValidator { Result = true };
        var service = CreateService(accounts, protector, validator);

        var result = await service.SetCredentialsAsync("client-2", "api-key-2", null, CancellationToken.None);

        Assert.Equal(OzonCredentialsUpdateStatus.Updated, result.Status);
        Assert.Equal(existing.Id, Assert.Single(accounts.Accounts).Id);
        Assert.Equal(
            WbTokenServiceTests.FakeSecretProtector.Prefix + """{"clientId":"client-2","apiKey":"api-key-2"}""",
            Decrypt(existing));
        Assert.Equal(Now, existing.CredentialsUpdatedAt);
    }

    [Fact]
    public async Task SetCredentialsAsync_Rejected_DoesNotOverwriteExistingCredentials()
    {
        var accounts = new WbTokenServiceTests.FakeAccountRepository();
        var existing = Account.Create(Marketplace.Ozon, Account.DefaultName, Now.AddDays(-1));
        existing.SetCredentials(
            WbTokenServiceTests.FakeSecretProtector.CreateEnvelope("old-encrypted"),
            Now.AddDays(-1));
        accounts.Accounts.Add(existing);
        var protector = new WbTokenServiceTests.FakeSecretProtector();
        var validator = new FakeCredentialsValidator { Result = false };
        var service = CreateService(accounts, protector, validator);

        var result = await service.SetCredentialsAsync("client-1", "api-key-1", null, CancellationToken.None);

        Assert.Equal(OzonCredentialsUpdateStatus.Rejected, result.Status);
        Assert.Equal(WbTokenServiceTests.FakeSecretProtector.Prefix + "old-encrypted", Decrypt(existing));
        Assert.Equal(Now.AddDays(-1), existing.CredentialsUpdatedAt);
        Assert.Equal(0, protector.ProtectCalls);
        Assert.Equal(0, accounts.SaveCalls);
    }

    [Theory]
    [InlineData(null, "api-key")]
    [InlineData("", "api-key")]
    [InlineData("   ", "api-key")]
    [InlineData("client-1", null)]
    [InlineData("client-1", "")]
    [InlineData("client-1", "   ")]
    public async Task SetCredentialsAsync_MissingClientIdOrApiKey_ReturnsEmptyCredentials(
        string? clientId,
        string? apiKey)
    {
        var accounts = new WbTokenServiceTests.FakeAccountRepository();
        var protector = new WbTokenServiceTests.FakeSecretProtector();
        var validator = new FakeCredentialsValidator { Result = true };
        var service = CreateService(accounts, protector, validator);

        var result = await service.SetCredentialsAsync(clientId, apiKey, null, CancellationToken.None);

        Assert.Equal(OzonCredentialsUpdateStatus.EmptyCredentials, result.Status);
        Assert.Empty(validator.Validated);
        Assert.Equal(0, protector.ProtectCalls);
        Assert.Empty(accounts.Accounts);
    }

    [Fact]
    public async Task SetCredentialsAsync_ValidatorThrows_PropagatesAndKeepsExisting()
    {
        var accounts = new WbTokenServiceTests.FakeAccountRepository();
        var existing = Account.Create(Marketplace.Ozon, Account.DefaultName, Now.AddDays(-1));
        existing.SetCredentials(
            WbTokenServiceTests.FakeSecretProtector.CreateEnvelope("old-encrypted"),
            Now.AddDays(-1));
        accounts.Accounts.Add(existing);
        var protector = new WbTokenServiceTests.FakeSecretProtector();
        var validator = new FakeCredentialsValidator
        {
            Exception = new OzonApiException(503, "Ozon API is unavailable."),
        };
        var service = CreateService(accounts, protector, validator);

        await Assert.ThrowsAsync<OzonApiException>(
            () => service.SetCredentialsAsync("client-1", "api-key-1", null, CancellationToken.None));

        Assert.Equal(WbTokenServiceTests.FakeSecretProtector.Prefix + "old-encrypted", Decrypt(existing));
        Assert.Equal(0, protector.ProtectCalls);
    }

    [Fact]
    public async Task GetStatusAsync_NoAccount_ReturnsNotConfigured()
    {
        var service = CreateService(
            new WbTokenServiceTests.FakeAccountRepository(),
            new WbTokenServiceTests.FakeSecretProtector(),
            new FakeCredentialsValidator());

        var status = await service.GetStatusAsync(CancellationToken.None);

        Assert.False(status.Configured);
        Assert.False(status.IsActive);
        Assert.False(status.HasPerformanceKey);
        Assert.Null(status.UpdatedAt);
    }

    [Fact]
    public async Task GetStatusAsync_ConfiguredAccount_ReportsPerformanceKeyFromDecryptedCredentials()
    {
        var accounts = new WbTokenServiceTests.FakeAccountRepository();
        var existing = Account.Create(Marketplace.Ozon, Account.DefaultName, Now.AddDays(-1));
        existing.SetCredentials(
            WbTokenServiceTests.FakeSecretProtector.CreateEnvelope(
                """{"clientId":"c1","apiKey":"k1","performanceApiKey":"p1"}"""),
            Now.AddMinutes(-5));
        accounts.Accounts.Add(existing);
        var service = CreateService(
            accounts,
            new WbTokenServiceTests.FakeSecretProtector(),
            new FakeCredentialsValidator());

        var status = await service.GetStatusAsync(CancellationToken.None);

        Assert.True(status.Configured);
        Assert.True(status.IsActive);
        Assert.True(status.HasPerformanceKey);
        Assert.Equal(Now.AddMinutes(-5), status.UpdatedAt);
    }

    [Fact]
    public async Task GetStatusAsync_CorruptedCredentials_ReturnsConfiguredWithoutPerformanceKey()
    {
        var accounts = new WbTokenServiceTests.FakeAccountRepository();
        var existing = Account.Create(Marketplace.Ozon, Account.DefaultName, Now.AddDays(-1));
        existing.SetCredentials(
            new AccountCredentialEnvelope(
                "primary",
                [1],
                Encoding.UTF8.GetBytes("corrupted"),
                AccountCredentialEnvelope.CurrentCipherVersion),
            Now.AddDays(-1));
        accounts.Accounts.Add(existing);
        var service = CreateService(
            accounts,
            new WbTokenServiceTests.FakeSecretProtector(),
            new FakeCredentialsValidator());

        var status = await service.GetStatusAsync(CancellationToken.None);

        Assert.True(status.Configured);
        Assert.False(status.HasPerformanceKey);
    }

    [Fact]
    public async Task GetStatusAsync_LegacyV1Credentials_UsesLegacyDecryption()
    {
        var accounts = new WbTokenServiceTests.FakeAccountRepository();
        var existing = Account.Create(Marketplace.Ozon, Account.DefaultName, Now.AddDays(-1));
        existing.SetCredentials(
            new AccountCredentialEnvelope(
                "primary",
                [1],
                Encoding.UTF8.GetBytes(
                    WbTokenServiceTests.FakeSecretProtector.Prefix
                    + """{"clientId":"c1","apiKey":"k1","performanceApiKey":"p1"}"""),
                1),
            Now.AddMinutes(-5));
        accounts.Accounts.Add(existing);
        var service = CreateService(
            accounts,
            new WbTokenServiceTests.FakeSecretProtector(),
            new FakeCredentialsValidator());

        var status = await service.GetStatusAsync(CancellationToken.None);

        Assert.True(status.Configured);
        Assert.True(status.HasPerformanceKey);
    }

    [Fact]
    public async Task RemoveCredentialsAsync_ExistingAccount_RemovesCredentialsAndDeactivates()
    {
        var accounts = new WbTokenServiceTests.FakeAccountRepository();
        var existing = Account.Create(Marketplace.Ozon, Account.DefaultName, Now.AddDays(-1));
        existing.SetCredentials(
            WbTokenServiceTests.FakeSecretProtector.CreateEnvelope("secret"),
            Now.AddDays(-1));
        accounts.Accounts.Add(existing);
        var service = CreateService(
            accounts,
            new WbTokenServiceTests.FakeSecretProtector(),
            new FakeCredentialsValidator());

        await service.RemoveCredentialsAsync(CancellationToken.None);

        Assert.False(existing.HasCredentials);
        Assert.Null(existing.Credential);
        Assert.False(existing.IsActive);
        Assert.Equal(Now, existing.UpdatedAt);
        Assert.Equal(1, accounts.SaveCalls);
    }

    [Fact]
    public async Task RemoveCredentialsAsync_NoAccount_IsNoOp()
    {
        var accounts = new WbTokenServiceTests.FakeAccountRepository();
        var service = CreateService(
            accounts,
            new WbTokenServiceTests.FakeSecretProtector(),
            new FakeCredentialsValidator());

        await service.RemoveCredentialsAsync(CancellationToken.None);

        Assert.Equal(0, accounts.SaveCalls);
    }

    [Fact]
    public async Task SetCredentialsAsync_AfterRemoval_ReactivatesAccount()
    {
        var accounts = new WbTokenServiceTests.FakeAccountRepository();
        var existing = Account.Create(Marketplace.Ozon, Account.DefaultName, Now.AddDays(-1));
        existing.SetCredentials(
            WbTokenServiceTests.FakeSecretProtector.CreateEnvelope("secret"),
            Now.AddDays(-1));
        existing.RemoveCredentials(Now.AddHours(-1));
        accounts.Accounts.Add(existing);
        var service = CreateService(
            accounts,
            new WbTokenServiceTests.FakeSecretProtector(),
            new FakeCredentialsValidator { Result = true });

        var result = await service.SetCredentialsAsync("client-1", "api-key-1", null, CancellationToken.None);

        Assert.Equal(OzonCredentialsUpdateStatus.Updated, result.Status);
        Assert.True(existing.IsActive);
        Assert.True(existing.HasCredentials);
    }

    private static string Decrypt(Account account)
        => Encoding.UTF8.GetString(account.Credential!.Ciphertext);

    private static OzonCredentialsService CreateService(
        WbTokenServiceTests.FakeAccountRepository accounts,
        WbTokenServiceTests.FakeSecretProtector protector,
        FakeCredentialsValidator validator,
        DateTimeOffset? now = null)
        => new(accounts, validator, protector, new FixedTimeProvider(now ?? Now));

    internal sealed class FakeCredentialsValidator : IOzonCredentialsValidator
    {
        public bool Result { get; init; } = true;

        public Exception? Exception { get; init; }

        public List<OzonCredentials> Validated { get; } = [];

        public Task<bool> ValidateCredentialsAsync(
            OzonCredentials credentials,
            CancellationToken cancellationToken)
        {
            Validated.Add(credentials);
            if (Exception is not null)
            {
                throw Exception;
            }

            return Task.FromResult(Result);
        }
    }
}
