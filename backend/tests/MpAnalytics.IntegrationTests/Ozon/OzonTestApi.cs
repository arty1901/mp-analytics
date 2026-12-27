using System.Net.Http.Headers;
using System.Net.Http.Json;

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
}
