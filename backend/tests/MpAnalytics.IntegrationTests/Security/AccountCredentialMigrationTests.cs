using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MpAnalytics.Contracts.Workspaces;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Auth;
using MpAnalytics.Infrastructure.Persistence;
using MpAnalytics.Infrastructure.Security;

namespace MpAnalytics.IntegrationTests.Security;

[Collection(ApiTestGroup.Name)]
public sealed class AccountCredentialMigrationTests(ApiFactory factory)
{
    private const string WorkspaceHeader = "X-Workspace-Id";

    [Fact]
    public async Task EnvelopeCredentials_StorePerAccountMetadata_AndMigrateLegacyV1()
    {
        var username = $"cred_{Guid.NewGuid():N}"[..24];
        var telegramUserId = Bot.BotTestApi.NextUserId();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.AllowedUsers.Add(AllowedUser.Create(
                username,
                telegramUserId,
                DateTimeOffset.UtcNow));
            await db.SaveChangesAsync();
        }

        using var client = factory.CreateClient();
        using var authResponse = await client.PostAsJsonAsync(
            "/api/v1/auth/telegram",
            new
            {
                initData = TelegramInitData.Create(
                    telegramUserId,
                    username,
                    DateTimeOffset.UtcNow.AddMinutes(-1)),
            });
        Assert.Equal(HttpStatusCode.OK, authResponse.StatusCode);
        using var authBody = JsonDocument.Parse(await authResponse.Content.ReadAsStringAsync());
        var token = authBody.RootElement.GetProperty("accessToken").GetString();
        var userId = authBody.RootElement.GetProperty("user").GetProperty("id").GetGuid();
        Assert.False(string.IsNullOrWhiteSpace(token));

        using var meRequest = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
        meRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var meResponse = await client.SendAsync(meRequest);
        Assert.Equal(HttpStatusCode.OK, meResponse.StatusCode);
        var me = await meResponse.Content.ReadFromJsonAsync<MeResponse>();
        var workspaceId = Assert.Single(me!.Workspaces).WorkspaceId;

        using var putRequest = new HttpRequestMessage(
            HttpMethod.Put,
            "/api/v1/settings/wb/token")
        {
            Content = JsonContent.Create(new { token = "legacy-migration-token" }),
        };
        putRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        putRequest.Headers.Add(WorkspaceHeader, workspaceId.ToString());
        using var putResponse = await client.SendAsync(putRequest);
        Assert.Equal(HttpStatusCode.OK, putResponse.StatusCode);

        Account account;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            account = await db.Accounts.SingleAsync(candidate =>
                candidate.WorkspaceId == workspaceId
                && candidate.Marketplace == Marketplace.Wb
                && candidate.Name == Account.DefaultName);
            Assert.NotNull(account.Credential);
            Assert.Equal(AccountCredentialEnvelope.CurrentCipherVersion, account.Credential!.CipherVersion);
            Assert.Equal("primary", account.Credential.KeyId);
            Assert.Equal(userId, account.Credential.UpdatedBy);

            var protector = new AesGcmSecretProtector(Options.Create(new SecurityOptions
            {
                TokenEncryptionKey = TestConfiguration.TokenEncryptionKey,
            }));
            var legacyValue = protector.Protect(
                WbCredentialsCodec.Serialize("legacy-v1-token"));
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE account_credentials
                SET ciphertext = convert_to({legacyValue}, 'UTF8'),
                    cipher_version = 1,
                    key_id = '',
                    wrapped_dek = ''::bytea
                WHERE account_id = {account.Id}
                """);
        }

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var migration = scope.ServiceProvider.GetRequiredService<AccountCredentialMigrationService>();
            var first = await migration.MigrateLegacyAsync(CancellationToken.None);
            Assert.True(first.Migrated >= 1);
            Assert.Equal(0, first.Failed);

            var second = await migration.MigrateLegacyAsync(CancellationToken.None);
            Assert.Equal(0, second.Migrated);
            Assert.True(second.AlreadyCurrent >= 1);
            Assert.Equal(0, second.Failed);
        }

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var migrated = await db.Accounts.SingleAsync(candidate => candidate.Id == account.Id);
            Assert.NotNull(migrated.Credential);
            Assert.Equal(AccountCredentialEnvelope.CurrentCipherVersion, migrated.Credential!.CipherVersion);
            Assert.Equal("primary", migrated.Credential.KeyId);
            var protector = scope.ServiceProvider.GetRequiredService<IAccountCredentialProtector>();
            Assert.True(AccountCredentialAccess.TryUnprotect(protector, migrated, out var json));
            Assert.Equal("legacy-v1-token", WbCredentialsCodec.TryParseToken(json));
        }
    }

    [Fact]
    public async Task AccountRepository_WithoutWorkspaceContext_FailsClosed()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IAccountRepository>();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repository.FindDefaultAsync(Marketplace.Wb, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repository.GetOrCreateDefaultAsync(
                Marketplace.Wb,
                DateTimeOffset.UtcNow,
                CancellationToken.None));
    }
}
