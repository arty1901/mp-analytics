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
        return document.RootElement.GetProperty("accessToken").GetString()!;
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
}
