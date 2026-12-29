using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Ozon;
using MpAnalytics.Infrastructure.Persistence;

namespace MpAnalytics.IntegrationTests.Ozon;

[Collection(ApiTestGroup.Name)]
public sealed class OzonCredentialsEndpointsTests(ApiFactory factory)
{
    [Fact]
    public async Task GetCredentials_WithoutToken_ReturnsUnauthorizedProblemDetails()
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/api/v1/settings/ozon/credentials");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task PutCredentials_WithoutToken_ReturnsUnauthorized()
    {
        using var client = factory.CreateClient();
        using var response = await client.PutAsJsonAsync(
            "/api/v1/settings/ozon/credentials",
            new { clientId = "client", apiKey = "key" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task CredentialsLifecycle_StoresEncryptedReplacesAndDeletes()
    {
        using var client = await OzonTestApi.CreateAuthorizedClientAsync(factory);
        var clientId = "ozon-client-lifecycle-1";
        var apiKey = "ozon-api-key-lifecycle-secret-1";
        var performanceKey = "ozon-performance-secret-1";
        try
        {
            using var putResponse = await client.PutAsJsonAsync(
                "/api/v1/settings/ozon/credentials",
                new { clientId, apiKey, performanceApiKey = performanceKey });

            Assert.Equal(HttpStatusCode.OK, putResponse.StatusCode);
            var putContent = await putResponse.Content.ReadAsStringAsync();
            Assert.DoesNotContain(clientId, putContent, StringComparison.Ordinal);
            Assert.DoesNotContain(apiKey, putContent, StringComparison.Ordinal);
            Assert.DoesNotContain(performanceKey, putContent, StringComparison.Ordinal);
            using var putBody = JsonDocument.Parse(putContent);
            Assert.True(putBody.RootElement.GetProperty("configured").GetBoolean());
            Assert.True(putBody.RootElement.GetProperty("isActive").GetBoolean());
            Assert.True(putBody.RootElement.GetProperty("hasPerformanceKey").GetBoolean());
            Assert.Equal(JsonValueKind.String, putBody.RootElement.GetProperty("updatedAt").ValueKind);

            var firstStored = await LoadDefaultAccountAsync();
            Assert.NotNull(firstStored);
            Assert.True(firstStored.HasCredentials);
            Assert.NotNull(firstStored.Credential);
            Assert.Equal(AccountCredentialEnvelope.CurrentCipherVersion, firstStored.Credential.CipherVersion);
            Assert.Equal("primary", firstStored.Credential.KeyId);
            Assert.NotEmpty(firstStored.Credential.WrappedDek);
            var firstCiphertext = Convert.ToBase64String(firstStored.Credential.Ciphertext);
            Assert.DoesNotContain(clientId, firstCiphertext, StringComparison.Ordinal);
            Assert.DoesNotContain(apiKey, firstCiphertext, StringComparison.Ordinal);
            Assert.DoesNotContain(performanceKey, firstCiphertext, StringComparison.Ordinal);
            Assert.Equal(
                new OzonCredentials(clientId, apiKey, performanceKey),
                UnprotectCredentials(firstStored));

            using var statusResponse = await client.GetAsync("/api/v1/settings/ozon/credentials");
            Assert.Equal(HttpStatusCode.OK, statusResponse.StatusCode);
            var statusContent = await statusResponse.Content.ReadAsStringAsync();
            Assert.DoesNotContain(apiKey, statusContent, StringComparison.Ordinal);
            using var statusBody = JsonDocument.Parse(statusContent);
            Assert.True(statusBody.RootElement.GetProperty("configured").GetBoolean());
            Assert.True(statusBody.RootElement.GetProperty("isActive").GetBoolean());
            Assert.True(statusBody.RootElement.GetProperty("hasPerformanceKey").GetBoolean());

            using var replaceResponse = await client.PutAsJsonAsync(
                "/api/v1/settings/ozon/credentials",
                new { clientId = "ozon-client-lifecycle-2", apiKey = "ozon-api-key-lifecycle-secret-2" });
            Assert.Equal(HttpStatusCode.OK, replaceResponse.StatusCode);
            using var replaceBody = JsonDocument.Parse(await replaceResponse.Content.ReadAsStringAsync());
            Assert.False(replaceBody.RootElement.GetProperty("hasPerformanceKey").GetBoolean());

            var replacedStored = await LoadDefaultAccountAsync();
            Assert.NotNull(replacedStored);
            Assert.NotEqual(
                CiphertextFingerprint(firstStored),
                CiphertextFingerprint(replacedStored));
            Assert.Equal(
                new OzonCredentials("ozon-client-lifecycle-2", "ozon-api-key-lifecycle-secret-2"),
                UnprotectCredentials(replacedStored));

            using var deleteResponse = await client.DeleteAsync("/api/v1/settings/ozon/credentials");
            Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);

            var deletedStored = await LoadDefaultAccountAsync();
            Assert.NotNull(deletedStored);
            Assert.False(deletedStored.HasCredentials);
            Assert.Null(deletedStored.Credential);
            Assert.False(deletedStored.IsActive);

            using var deletedStatusResponse = await client.GetAsync("/api/v1/settings/ozon/credentials");
            using var deletedStatusBody = JsonDocument.Parse(
                await deletedStatusResponse.Content.ReadAsStringAsync());
            Assert.False(deletedStatusBody.RootElement.GetProperty("configured").GetBoolean());
            Assert.False(deletedStatusBody.RootElement.GetProperty("isActive").GetBoolean());
        }
        finally
        {
            await OzonTestApi.EnsureOzonCredentialsConfiguredAsync(client);
        }
    }

    [Theory]
    [InlineData("   ", "api-key")]
    [InlineData("client-id", "   ")]
    public async Task PutCredentials_MissingFields_ReturnsBadRequestAndKeepsExisting(
        string clientId,
        string apiKey)
    {
        using var client = await OzonTestApi.CreateAuthorizedClientAsync(factory);
        await OzonTestApi.EnsureOzonCredentialsConfiguredAsync(client, "keep-client", "keep-api-key");
        var before = CiphertextFingerprint(await LoadDefaultAccountAsync());

        using var response = await client.PutAsJsonAsync(
            "/api/v1/settings/ozon/credentials",
            new { clientId, apiKey });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var after = CiphertextFingerprint(await LoadDefaultAccountAsync());
        Assert.Equal(before, after);
        Assert.Equal(
            new OzonCredentials("keep-client", "keep-api-key"),
            UnprotectCredentials((await LoadDefaultAccountAsync())!));
    }

    [Fact]
    public async Task PutCredentials_RejectedByValidator_ReturnsBadRequestAndKeepsExisting()
    {
        using var mainClient = await OzonTestApi.CreateAuthorizedClientAsync(factory);
        await OzonTestApi.EnsureOzonCredentialsConfiguredAsync(mainClient, "keep-client", "keep-api-key");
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
                services.RemoveAll<IOzonCredentialsValidator>();
                services.AddSingleton<IOzonCredentialsValidator>(new StubCredentialsValidator(false, null));
            });
        });
        using var client = rejectingFactory.CreateClient();
        await AuthorizeAsync(client);

        using var response = await client.PutAsJsonAsync(
            "/api/v1/settings/ozon/credentials",
            new { clientId = "rejected-client", apiKey = "rejected-key" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var after = CiphertextFingerprint(await LoadDefaultAccountAsync());
        Assert.Equal(before, after);
    }

    [Fact]
    public async Task PutCredentials_OzonUnavailable_ReturnsBadGatewayAndKeepsExisting()
    {
        using var mainClient = await OzonTestApi.CreateAuthorizedClientAsync(factory);
        await OzonTestApi.EnsureOzonCredentialsConfiguredAsync(mainClient, "keep-client", "keep-api-key");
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
                services.RemoveAll<IOzonCredentialsValidator>();
                services.AddSingleton<IOzonCredentialsValidator>(new StubCredentialsValidator(
                    false,
                    new OzonApiException(503, "Ozon API is unavailable.")));
            });
        });
        using var client = unavailableFactory.CreateClient();
        await AuthorizeAsync(client);

        using var response = await client.PutAsJsonAsync(
            "/api/v1/settings/ozon/credentials",
            new { clientId = "some-client", apiKey = "some-key" });

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var after = CiphertextFingerprint(await LoadDefaultAccountAsync());
        Assert.Equal(before, after);
    }

    [Fact]
    public async Task DevSeed_CreatesMockOzonAccountWhenNotConfigured()
    {
        using var client = await OzonTestApi.CreateAuthorizedClientAsync(factory);
        await OzonTestApi.RemoveOzonCredentialsAsync(client);
        try
        {
            using var derivedFactory = factory.WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, configuration) =>
                    configuration.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Sync:Scheduling:Enabled"] = "false",
                    }));
            });
            using var seededClient = derivedFactory.CreateClient();
            using var healthResponse = await seededClient.GetAsync("/health");
            healthResponse.EnsureSuccessStatusCode();
            await AuthorizeAsync(seededClient);

            var status = await LoadStatusAsync(seededClient);
            Assert.True(status.GetProperty("configured").GetBoolean());
            Assert.True(status.GetProperty("hasPerformanceKey").GetBoolean());
        }
        finally
        {
            await OzonTestApi.EnsureOzonCredentialsConfiguredAsync(client);
        }
    }

    private static async Task AuthorizeAsync(HttpClient client)
    {
        var accessToken = await Wb.WbTestApi.SignInAsDevAsync(client);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
    }

    private static async Task<JsonElement> LoadStatusAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/api/v1/settings/ozon/credentials");
        response.EnsureSuccessStatusCode();
        var content = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("dev-mock-ozon-api-key", content, StringComparison.Ordinal);
        using var document = JsonDocument.Parse(content);
        return document.RootElement.Clone();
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
                && account.Marketplace == Marketplace.Ozon
                && account.Name == Account.DefaultName);
    }

    private static string? CiphertextFingerprint(Account? account)
        => account?.Credential is { } credential
            ? Convert.ToBase64String(credential.Ciphertext)
            : null;

    private OzonCredentials? UnprotectCredentials(Account account)
    {
        if (account.Credential is null)
        {
            return null;
        }

        using var scope = factory.Services.CreateScope();
        var protector = scope.ServiceProvider.GetRequiredService<IAccountCredentialProtector>();
        Assert.True(AccountCredentialAccess.TryUnprotect(protector, account, out var json));
        return OzonCredentialsCodec.TryParse(json);
    }

    private sealed class StubCredentialsValidator(bool result, Exception? exception) : IOzonCredentialsValidator
    {
        public Task<bool> ValidateCredentialsAsync(
            OzonCredentials credentials,
            CancellationToken cancellationToken)
        {
            if (exception is not null)
            {
                throw exception;
            }

            return Task.FromResult(result);
        }
    }
}
