using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Infrastructure.Persistence;

namespace MpAnalytics.IntegrationTests.Ozon;

internal static class OzonTestApi
{
    internal const string ValidMockClientId = "mock-ozon-client-for-tests";
    internal const string ValidMockApiKey = "mock-ozon-api-key-for-tests";
    internal const string ValidMockPerformanceApiKey = "mock-ozon-performance-key-for-tests";

    internal static async Task<HttpClient> CreateAuthorizedClientAsync(ApiFactory factory)
    {
        var client = factory.CreateClient();
        var accessToken = await Wb.WbTestApi.SignInAsDevAsync(client);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    internal static async Task EnsureOzonCredentialsConfiguredAsync(
        HttpClient client,
        string clientId = ValidMockClientId,
        string apiKey = ValidMockApiKey,
        string? performanceApiKey = null)
    {
        using var response = await client.PutAsJsonAsync(
            "/api/v1/settings/ozon/credentials",
            new { clientId, apiKey, performanceApiKey });
        response.EnsureSuccessStatusCode();
    }

    internal static async Task RemoveOzonCredentialsAsync(HttpClient client)
    {
        using var response = await client.DeleteAsync("/api/v1/settings/ozon/credentials");
        response.EnsureSuccessStatusCode();
    }

    internal static async Task WaitForIdleAsync(HttpClient client, TimeSpan? timeout = null)
    {
        var deadline = DateTimeOffset.UtcNow + (timeout ?? TimeSpan.FromSeconds(30));
        while (DateTimeOffset.UtcNow < deadline)
        {
            using var response = await client.GetAsync("/api/v1/sync/status?marketplace=ozon");
            response.EnsureSuccessStatusCode();
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            if (!document.RootElement.TryGetProperty("activeRun", out var active)
                || active.ValueKind == JsonValueKind.Null)
            {
                return;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException("Ozon sync did not become idle in time.");
    }

    internal static async Task<JsonElement> RunFullSyncAsync(HttpClient client)
    {
        await EnsureOzonCredentialsConfiguredAsync(
            client,
            performanceApiKey: ValidMockPerformanceApiKey);
        await WaitForIdleAsync(client);
        using var startResponse = await client.PostAsJsonAsync(
            "/api/v1/sync",
            new { type = "full", marketplace = "ozon" });
        Assert.Equal(HttpStatusCode.Accepted, startResponse.StatusCode);
        using var startDocument = JsonDocument.Parse(
            await startResponse.Content.ReadAsStringAsync());
        var runId = startDocument.RootElement.GetProperty("runId").GetGuid();
        return await WaitForRunCompletionAsync(client, runId);
    }

    internal static async Task<JsonElement> WaitForRunCompletionAsync(
        HttpClient client,
        Guid runId,
        TimeSpan? timeout = null)
    {
        var deadline = DateTimeOffset.UtcNow + (timeout ?? TimeSpan.FromSeconds(30));
        while (DateTimeOffset.UtcNow < deadline)
        {
            using var response = await client.GetAsync("/api/v1/sync/status?marketplace=ozon");
            response.EnsureSuccessStatusCode();
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            if (document.RootElement.TryGetProperty("latestRun", out var latest)
                && latest.ValueKind == JsonValueKind.Object
                && latest.GetProperty("id").GetGuid() == runId
                && latest.GetProperty("status").GetString() != "running")
            {
                return latest.Clone();
            }

            await Task.Delay(100);
        }

        throw new TimeoutException($"Ozon sync run {runId} did not finish in time.");
    }

    internal static async Task ResetOzonSyncRunsAsync(ApiFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var workspaceId = await TestWorkspaces.GetDevWorkspaceIdAsync(factory);
        var account = await db.Accounts.SingleAsync(candidate =>
            candidate.WorkspaceId == workspaceId
            && candidate.Marketplace == Marketplace.Ozon
            && candidate.Name == Account.DefaultName);
        await db.RawPayloads
            .Where(payload => payload.AccountId == account.Id)
            .ExecuteDeleteAsync();
        await db.SyncRuns
            .Where(run => run.AccountId == account.Id)
            .ExecuteDeleteAsync();
    }
}
