using System.Text;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Wb;

namespace MpAnalytics.UnitTests.Accounts;

public sealed class WbTokenServiceTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1798286400);

    [Fact]
    public async Task SetTokenAsync_ValidToken_EncryptsAndStoresCredentials()
    {
        var accounts = new FakeAccountRepository();
        var protector = new FakeSecretProtector();
        var validator = new FakeTokenValidator { Result = true };
        var service = CreateService(accounts, protector, validator);
        var actorId = Guid.NewGuid();

        var result = await service.SetTokenAsync("  wb-token-123  ", actorId, CancellationToken.None);

        Assert.Equal(WbTokenUpdateStatus.Updated, result.Status);
        Assert.Equal(Now, result.UpdatedAt);
        Assert.True(result.IsActive);
        Assert.Equal(["wb-token-123"], validator.ValidatedTokens);
        Assert.Equal(1, protector.ProtectCalls);
        Assert.Equal("""{"token":"wb-token-123"}""", protector.LastPlaintext);
        var account = Assert.Single(accounts.Accounts);
        Assert.Equal(Marketplace.Wb, account.Marketplace);
        Assert.Equal(Account.DefaultName, account.Name);
        Assert.Equal(FakeAccountRepository.WorkspaceId, protector.LastWorkspaceId);
        Assert.Equal(account.Id, protector.LastAccountId);
        Assert.Equal(Marketplace.Wb, protector.LastMarketplace);
        Assert.Equal(FakeSecretProtector.Prefix + protector.LastPlaintext, Decrypt(account));
        Assert.Equal(Now, account.CredentialsUpdatedAt);
        Assert.Equal(actorId, account.Credential!.UpdatedBy);
        Assert.True(account.IsActive);
        Assert.Equal(1, accounts.SaveCalls);
    }

    [Fact]
    public async Task SetTokenAsync_ExistingAccount_ReplacesCredentials()
    {
        var accounts = new FakeAccountRepository();
        var existing = Account.Create(
            Marketplace.Wb,
            Account.DefaultName,
            Now.AddDays(-1),
            workspaceId: FakeAccountRepository.WorkspaceId);
        existing.SetCredentials(
            FakeSecretProtector.CreateEnvelope("old-encrypted"),
            Now.AddDays(-1));
        accounts.Accounts.Add(existing);
        var protector = new FakeSecretProtector();
        var validator = new FakeTokenValidator { Result = true };
        var service = CreateService(accounts, protector, validator, Now);

        var result = await service.SetTokenAsync("new-token", CancellationToken.None);

        Assert.Equal(WbTokenUpdateStatus.Updated, result.Status);
        var account = Assert.Single(accounts.Accounts);
        Assert.Equal(existing.Id, account.Id);
        Assert.Equal(FakeSecretProtector.Prefix + """{"token":"new-token"}""", Decrypt(account));
        Assert.Equal(Now, account.CredentialsUpdatedAt);
        Assert.Equal(Now, account.UpdatedAt);
    }

    [Fact]
    public async Task SetTokenAsync_Rejected_DoesNotOverwriteExistingCredentials()
    {
        var accounts = new FakeAccountRepository();
        var existing = Account.Create(Marketplace.Wb, Account.DefaultName, Now.AddDays(-1));
        existing.SetCredentials(
            FakeSecretProtector.CreateEnvelope("old-encrypted"),
            Now.AddDays(-1));
        accounts.Accounts.Add(existing);
        var protector = new FakeSecretProtector();
        var validator = new FakeTokenValidator { Result = false };
        var service = CreateService(accounts, protector, validator);

        var result = await service.SetTokenAsync("bad-token", CancellationToken.None);

        Assert.Equal(WbTokenUpdateStatus.Rejected, result.Status);
        Assert.Equal(FakeSecretProtector.Prefix + "old-encrypted", Decrypt(existing));
        Assert.Equal(Now.AddDays(-1), existing.CredentialsUpdatedAt);
        Assert.Equal(0, protector.ProtectCalls);
        Assert.Equal(0, accounts.SaveCalls);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task SetTokenAsync_EmptyToken_ReturnsEmptyTokenWithoutValidation(string? token)
    {
        var accounts = new FakeAccountRepository();
        var protector = new FakeSecretProtector();
        var validator = new FakeTokenValidator { Result = true };
        var service = CreateService(accounts, protector, validator);

        var result = await service.SetTokenAsync(token, CancellationToken.None);

        Assert.Equal(WbTokenUpdateStatus.EmptyToken, result.Status);
        Assert.Empty(validator.ValidatedTokens);
        Assert.Equal(0, protector.ProtectCalls);
        Assert.Empty(accounts.Accounts);
    }

    [Fact]
    public async Task SetTokenAsync_ValidatorThrows_PropagatesAndKeepsExisting()
    {
        var accounts = new FakeAccountRepository();
        var existing = Account.Create(Marketplace.Wb, Account.DefaultName, Now.AddDays(-1));
        existing.SetCredentials(
            FakeSecretProtector.CreateEnvelope("old-encrypted"),
            Now.AddDays(-1));
        accounts.Accounts.Add(existing);
        var protector = new FakeSecretProtector();
        var validator = new FakeTokenValidator
        {
            Exception = new WbApiException(503, "WB API is unavailable."),
        };
        var service = CreateService(accounts, protector, validator);

        await Assert.ThrowsAsync<WbApiException>(
            () => service.SetTokenAsync("token", CancellationToken.None));

        Assert.Equal(FakeSecretProtector.Prefix + "old-encrypted", Decrypt(existing));
        Assert.Equal(0, protector.ProtectCalls);
    }

    [Fact]
    public async Task GetStatusAsync_NoAccount_ReturnsNotConfigured()
    {
        var service = CreateService(
            new FakeAccountRepository(),
            new FakeSecretProtector(),
            new FakeTokenValidator());

        var status = await service.GetStatusAsync(CancellationToken.None);

        Assert.False(status.Configured);
        Assert.False(status.IsActive);
        Assert.Null(status.UpdatedAt);
    }

    [Fact]
    public async Task GetStatusAsync_ConfiguredAccount_ReturnsStatus()
    {
        var accounts = new FakeAccountRepository();
        var existing = Account.Create(Marketplace.Wb, Account.DefaultName, Now.AddDays(-1));
        existing.SetCredentials(
            FakeSecretProtector.CreateEnvelope("secret"),
            Now.AddMinutes(-5));
        accounts.Accounts.Add(existing);
        var service = CreateService(accounts, new FakeSecretProtector(), new FakeTokenValidator());

        var status = await service.GetStatusAsync(CancellationToken.None);

        Assert.True(status.Configured);
        Assert.True(status.IsActive);
        Assert.Equal(Now.AddMinutes(-5), status.UpdatedAt);
    }

    [Fact]
    public async Task RemoveTokenAsync_ExistingAccount_RemovesCredentialsAndDeactivates()
    {
        var accounts = new FakeAccountRepository();
        var existing = Account.Create(Marketplace.Wb, Account.DefaultName, Now.AddDays(-1));
        existing.SetCredentials(FakeSecretProtector.CreateEnvelope("secret"), Now.AddDays(-1));
        accounts.Accounts.Add(existing);
        var service = CreateService(accounts, new FakeSecretProtector(), new FakeTokenValidator());

        await service.RemoveTokenAsync(CancellationToken.None);

        Assert.False(existing.HasCredentials);
        Assert.Null(existing.Credential);
        Assert.False(existing.IsActive);
        Assert.Equal(Now, existing.UpdatedAt);
        Assert.Equal(1, accounts.SaveCalls);
    }

    [Fact]
    public async Task RemoveTokenAsync_NoAccount_IsNoOp()
    {
        var accounts = new FakeAccountRepository();
        var service = CreateService(accounts, new FakeSecretProtector(), new FakeTokenValidator());

        await service.RemoveTokenAsync(CancellationToken.None);

        Assert.Equal(0, accounts.SaveCalls);
    }

    [Fact]
    public async Task SetTokenAsync_AfterRemoval_ReactivatesAccount()
    {
        var accounts = new FakeAccountRepository();
        var existing = Account.Create(Marketplace.Wb, Account.DefaultName, Now.AddDays(-1));
        existing.SetCredentials(FakeSecretProtector.CreateEnvelope("secret"), Now.AddDays(-1));
        existing.RemoveCredentials(Now.AddHours(-1));
        accounts.Accounts.Add(existing);
        var service = CreateService(
            accounts,
            new FakeSecretProtector(),
            new FakeTokenValidator { Result = true });

        var result = await service.SetTokenAsync("fresh-token", CancellationToken.None);

        Assert.Equal(WbTokenUpdateStatus.Updated, result.Status);
        Assert.True(existing.IsActive);
        Assert.True(existing.HasCredentials);
        Assert.Equal(FakeSecretProtector.Prefix + """{"token":"fresh-token"}""", Decrypt(existing));
    }

    [Fact]
    public void CredentialsCodec_RoundTripsAndRejectsInvalidJson()
    {
        var json = WbCredentialsCodec.Serialize("abc-123");

        Assert.Equal("""{"token":"abc-123"}""", json);
        Assert.Equal("abc-123", WbCredentialsCodec.TryParseToken(json));
        Assert.Null(WbCredentialsCodec.TryParseToken("not json"));
        Assert.Null(WbCredentialsCodec.TryParseToken("{}"));
        Assert.Null(WbCredentialsCodec.TryParseToken("""{"token":"  "}"""));
        Assert.Null(WbCredentialsCodec.TryParseToken("[]"));
    }

    private static string Decrypt(Account account)
        => Encoding.UTF8.GetString(account.Credential!.Ciphertext);

    private static WbTokenService CreateService(
        FakeAccountRepository accounts,
        FakeSecretProtector protector,
        FakeTokenValidator validator,
        DateTimeOffset? now = null)
        => new(accounts, validator, protector, new FixedTimeProvider(now ?? Now));

    internal sealed class FakeTokenValidator : IWbTokenValidator
    {
        public bool Result { get; init; } = true;

        public Exception? Exception { get; init; }

        public List<string> ValidatedTokens { get; } = [];

        public Task<bool> ValidateTokenAsync(string token, CancellationToken cancellationToken)
        {
            ValidatedTokens.Add(token);
            if (Exception is not null)
            {
                throw Exception;
            }

            return Task.FromResult(Result);
        }
    }

    internal sealed class FakeSecretProtector : IAccountCredentialProtector
    {
        public const string Prefix = "encrypted:";

        public int ProtectCalls { get; private set; }

        public string? LastPlaintext { get; private set; }

        public Guid? LastWorkspaceId { get; private set; }

        public Guid? LastAccountId { get; private set; }

        public Marketplace? LastMarketplace { get; private set; }

        public static AccountCredentialEnvelope CreateEnvelope(
            string plaintext,
            short version = 2,
            string keyId = "primary")
            => new(
                keyId,
                [1, 2, 3],
                Encoding.UTF8.GetBytes(Prefix + plaintext),
                version);

        public AccountCredentialEnvelope Protect(
            Guid workspaceId,
            Guid accountId,
            Marketplace marketplace,
            string plaintext)
        {
            ProtectCalls++;
            LastPlaintext = plaintext;
            LastWorkspaceId = workspaceId;
            LastAccountId = accountId;
            LastMarketplace = marketplace;
            return CreateEnvelope(plaintext);
        }

        public bool TryUnprotect(
            Guid workspaceId,
            Guid accountId,
            Marketplace marketplace,
            AccountCredentialEnvelope envelope,
            out string plaintext)
        {
            plaintext = string.Empty;
            if (envelope.CipherVersion != AccountCredentialEnvelope.CurrentCipherVersion)
            {
                return false;
            }

            var stored = Encoding.UTF8.GetString(envelope.Ciphertext);
            if (!stored.StartsWith(Prefix, StringComparison.Ordinal))
            {
                return false;
            }

            plaintext = stored[Prefix.Length..];
            return true;
        }

        public AccountCredentialEnvelope Rewrap(
            Guid workspaceId,
            Guid accountId,
            Marketplace marketplace,
            AccountCredentialEnvelope envelope)
            => envelope with { KeyId = "primary" };

        public bool TryUnprotectLegacy(string protectedValue, out string plaintext)
        {
            if (protectedValue.StartsWith(Prefix, StringComparison.Ordinal))
            {
                plaintext = protectedValue[Prefix.Length..];
                return true;
            }

            plaintext = string.Empty;
            return false;
        }
    }

    internal sealed class FakeAccountRepository : IAccountRepository
    {
        public static readonly Guid WorkspaceId = Guid.Parse("018f6b8e-2f5b-7c34-9c2e-2d3c4b5a6978");

        public List<Account> Accounts { get; } = [];

        public int SaveCalls { get; private set; }

        public Task<Account?> FindDefaultAsync(
            Marketplace marketplace,
            CancellationToken cancellationToken)
            => Task.FromResult(Accounts.FirstOrDefault(
                account => account.Marketplace == marketplace
                    && account.Name == Account.DefaultName));

        public Task<Account?> FindByIdAsync(Guid accountId, CancellationToken cancellationToken)
            => Task.FromResult(Accounts.FirstOrDefault(account => account.Id == accountId));

        public Task<Account> GetOrCreateDefaultAsync(
            Marketplace marketplace,
            DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            var existing = Accounts.FirstOrDefault(
                account => account.Marketplace == marketplace
                    && account.Name == Account.DefaultName);
            if (existing is not null)
            {
                return Task.FromResult(existing);
            }

            var created = Account.Create(
                marketplace,
                Account.DefaultName,
                now,
                workspaceId: WorkspaceId);
            Accounts.Add(created);
            return Task.FromResult(created);
        }

        public Task SaveAsync(Account account, CancellationToken cancellationToken)
        {
            SaveCalls++;
            return Task.CompletedTask;
        }
    }
}
