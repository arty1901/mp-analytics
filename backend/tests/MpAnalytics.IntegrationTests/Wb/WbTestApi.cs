using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace MpAnalytics.IntegrationTests.Wb;

internal static class WbTestApi
{
    internal const string ValidMockToken = "mock-wb-token-for-tests";

    internal static async Task<HttpClient> CreateAuthorizedClientAsync(ApiFactory factory)
    {
        var client = factory.CreateClient();
        var accessToken = await SignInAsDevAsync(client);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    internal static async Task<string> SignInAsDevAsync(HttpClient client)
    {
        using var response = await client.PostAsync("/api/v1/auth/dev", content: null);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var accessToken = document.RootElement.GetProperty("accessToken").GetString()!;
        var workspaceId = await GetPrimaryWorkspaceIdAsync(client, accessToken);
        client.DefaultRequestHeaders.Remove("X-Workspace-Id");
        client.DefaultRequestHeaders.Add("X-Workspace-Id", workspaceId.ToString());
        return accessToken;
    }

    internal static async Task<Guid> GetPrimaryWorkspaceIdAsync(
        HttpClient client,
        string accessToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("workspaces")[0]
            .GetProperty("workspaceId")
            .GetGuid();
    }

    internal static async Task EnsureWbTokenConfiguredAsync(
        HttpClient client,
        string token = ValidMockToken)
    {
        using var response = await client.PutAsJsonAsync(
            "/api/v1/settings/wb/token",
            new { token });
        response.EnsureSuccessStatusCode();
    }

    internal static async Task RemoveWbTokenAsync(HttpClient client)
    {
        using var response = await client.DeleteAsync("/api/v1/settings/wb/token");
        response.EnsureSuccessStatusCode();
    }

    internal static async Task WaitForIdleAsync(
        HttpClient client,
        TimeSpan? timeout = null)
    {
        var deadline = DateTimeOffset.UtcNow + (timeout ?? TimeSpan.FromSeconds(30));
        while (DateTimeOffset.UtcNow < deadline)
        {
            using var response = await client.GetAsync("/api/v1/sync/status");
            response.EnsureSuccessStatusCode();
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            if (!document.RootElement.TryGetProperty("activeRun", out var active)
                || active.ValueKind == JsonValueKind.Null)
            {
                return;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException("Sync did not become idle in time.");
    }

    internal static async Task<JsonElement> RunFullSyncAsync(HttpClient client)
    {
        await EnsureWbTokenConfiguredAsync(client);
        await WaitForIdleAsync(client);
        using var startResponse = await client.PostAsJsonAsync(
            "/api/v1/sync",
            new { type = "full" });
        Assert.Equal(System.Net.HttpStatusCode.Accepted, startResponse.StatusCode);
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
            using var response = await client.GetAsync("/api/v1/sync/status");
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

        throw new TimeoutException($"Sync run {runId} did not finish in time.");
    }
}
