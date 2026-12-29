using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Wb;
using MpAnalytics.Infrastructure.Persistence;

namespace MpAnalytics.IntegrationTests.Wb;

[Collection(ApiTestGroup.Name)]
public sealed class WbTokenEndpointsTests(ApiFactory factory)
{
    [Fact]
    public async Task GetTokenStatus_WithoutToken_ReturnsUnauthorizedProblemDetails()
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/api/v1/settings/wb/token");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task PutToken_WithoutToken_ReturnsUnauthorized()
    {
        using var client = factory.CreateClient();
        using var response = await client.PutAsJsonAsync(
            "/api/v1/settings/wb/token",
            new { token = "some-token" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task TokenLifecycle_StoresEncryptedCredentialsReplacesAndDeletes()
    {
        using var client = await WbTestApi.CreateAuthorizedClientAsync(factory);
        try
        {
            using var putResponse = await client.PutAsJsonAsync(
                "/api/v1/settings/wb/token",
                new { token = "wb-token-one" });

            Assert.Equal(HttpStatusCode.OK, putResponse.StatusCode);
            using var putBody = JsonDocument.Parse(await putResponse.Content.ReadAsStringAsync());
            Assert.True(putBody.RootElement.GetProperty("configured").GetBoolean());
            Assert.True(putBody.RootElement.GetProperty("isActive").GetBoolean());
            Assert.True(putBody.RootElement.TryGetProperty("updatedAt", out var updatedAtElement));
            Assert.Equal(JsonValueKind.String, updatedAtElement.ValueKind);

            var firstStored = await LoadDefaultAccountAsync();
            Assert.NotNull(firstStored);
            Assert.True(firstStored.HasCredentials);
            Assert.NotNull(firstStored.Credential);
            Assert.Equal(AccountCredentialEnvelope.CurrentCipherVersion, firstStored.Credential.CipherVersion);
            Assert.Equal("primary", firstStored.Credential.KeyId);
            Assert.NotEmpty(firstStored.Credential.WrappedDek);
            Assert.DoesNotContain(
                "wb-token-one",
                Convert.ToBase64String(firstStored.Credential.Ciphertext),
                StringComparison.Ordinal);
            Assert.NotNull(firstStored.CredentialsUpdatedAt);
            Assert.Equal("wb-token-one", UnprotectToken(firstStored));

            using var statusResponse = await client.GetAsync("/api/v1/settings/wb/token");
            Assert.Equal(HttpStatusCode.OK, statusResponse.StatusCode);
            using var statusBody = JsonDocument.Parse(await statusResponse.Content.ReadAsStringAsync());
            Assert.True(statusBody.RootElement.GetProperty("configured").GetBoolean());
            Assert.True(statusBody.RootElement.GetProperty("isActive").GetBoolean());

            using var replaceResponse = await client.PutAsJsonAsync(
                "/api/v1/settings/wb/token",
                new { token = "wb-token-two" });
            Assert.Equal(HttpStatusCode.OK, replaceResponse.StatusCode);

            var replacedStored = await LoadDefaultAccountAsync();
            Assert.NotNull(replacedStored);
            Assert.NotEqual(
                CiphertextFingerprint(firstStored),
                CiphertextFingerprint(replacedStored));
            Assert.Equal("wb-token-two", UnprotectToken(replacedStored));
            Assert.DoesNotContain(
                "wb-token-two",
                Convert.ToBase64String(replacedStored.Credential!.Ciphertext),
                StringComparison.Ordinal);

            using var deleteResponse = await client.DeleteAsync("/api/v1/settings/wb/token");
            Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);

            var deletedStored = await LoadDefaultAccountAsync();
            Assert.NotNull(deletedStored);
            Assert.False(deletedStored.HasCredentials);
            Assert.Null(deletedStored.Credential);
            Assert.False(deletedStored.IsActive);

            using var deletedStatusResponse = await client.GetAsync("/api/v1/settings/wb/token");
            using var deletedStatusBody = JsonDocument.Parse(
                await deletedStatusResponse.Content.ReadAsStringAsync());
            Assert.False(deletedStatusBody.RootElement.GetProperty("configured").GetBoolean());
            Assert.False(deletedStatusBody.RootElement.GetProperty("isActive").GetBoolean());
        }
        finally
        {
            await WbTestApi.EnsureWbTokenConfiguredAsync(client);
        }
    }

    [Fact]
    public async Task PutToken_EmptyToken_ReturnsBadRequestAndKeepsExisting()
    {
        using var client = await WbTestApi.CreateAuthorizedClientAsync(factory);
        await WbTestApi.EnsureWbTokenConfiguredAsync(client, "keep-existing-token");
        var before = CiphertextFingerprint(await LoadDefaultAccountAsync());

        using var response = await client.PutAsJsonAsync(
            "/api/v1/settings/wb/token",
            new { token = "   " });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var after = CiphertextFingerprint(await LoadDefaultAccountAsync());
        Assert.Equal(before, after);
        Assert.Equal("keep-existing-token", UnprotectToken((await LoadDefaultAccountAsync())!));
    }

    [Fact]
    public async Task PutToken_RejectedByWb_ReturnsBadRequestAndKeepsExisting()
    {
        using var mainClient = await WbTestApi.CreateAuthorizedClientAsync(factory);
        await WbTestApi.EnsureWbTokenConfiguredAsync(mainClient, "keep-existing-token");
        var before = CiphertextFingerprint(await LoadDefaultAccountAsync());

        using var rejectingFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Sync:Scheduling:Enabled"] = "false",
                }));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IWbTokenValidator>();
                services.AddSingleton<IWbTokenValidator>(new StubTokenValidator(false, null));
            });
        });
        using var client = rejectingFactory.CreateClient();
        await AuthorizeAsync(client);

        using var response = await client.PutAsJsonAsync(
            "/api/v1/settings/wb/token",
            new { token = "rejected-token" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var after = CiphertextFingerprint(await LoadDefaultAccountAsync());
        Assert.Equal(before, after);
    }

    [Fact]
    public async Task PutToken_WbUnavailable_ReturnsBadGatewayAndKeepsExisting()
    {
        using var mainClient = await WbTestApi.CreateAuthorizedClientAsync(factory);
        await WbTestApi.EnsureWbTokenConfiguredAsync(mainClient, "keep-existing-token");
        var before = CiphertextFingerprint(await LoadDefaultAccountAsync());

        using var unavailableFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Sync:Scheduling:Enabled"] = "false",
                }));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IWbTokenValidator>();
                services.AddSingleton<IWbTokenValidator>(new StubTokenValidator(
                    false,
                    new WbApiException(503, "WB API is unavailable.")));
            });
        });
        using var client = unavailableFactory.CreateClient();
        await AuthorizeAsync(client);

        using var response = await client.PutAsJsonAsync(
            "/api/v1/settings/wb/token",
            new { token = "some-token" });

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var after = CiphertextFingerprint(await LoadDefaultAccountAsync());
        Assert.Equal(before, after);
    }

    private static async Task AuthorizeAsync(HttpClient client)
    {
        var accessToken = await WbTestApi.SignInAsDevAsync(client);
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
    }

    private async Task<Account?> LoadDefaultAccountAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var workspaceId = await TestWorkspaces.GetDevWorkspaceIdAsync(factory);
        return await dbContext.Accounts
            .AsNoTracking()
            .FirstOrDefaultAsync(account =>
                account.WorkspaceId == workspaceId
                && account.Marketplace == Marketplace.Wb
                && account.Name == Account.DefaultName);
    }

    private static string? CiphertextFingerprint(Account? account)
        => account?.Credential is { } credential
            ? Convert.ToBase64String(credential.Ciphertext)
            : null;

    private string? UnprotectToken(Account account)
    {
        if (account.Credential is null)
        {
            return null;
        }

        using var scope = factory.Services.CreateScope();
        var protector = scope.ServiceProvider.GetRequiredService<IAccountCredentialProtector>();
        Assert.True(AccountCredentialAccess.TryUnprotect(protector, account, out var json));
        return WbCredentialsCodec.TryParseToken(json);
    }

    private sealed class StubTokenValidator(bool result, Exception? exception) : IWbTokenValidator
    {
        public Task<bool> ValidateTokenAsync(string token, CancellationToken cancellationToken)
        {
            if (exception is not null)
            {
                throw exception;
            }

            return Task.FromResult(result);
        }
    }
}
