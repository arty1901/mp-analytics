using System.Net;
using System.Text.Json;

namespace MpAnalytics.IntegrationTests;

[Collection(ApiTestGroup.Name)]
public sealed class HealthTests(ApiFactory factory)
{
    [Fact]
    public async Task GetHealth_ReturnsHealthyPostgresCheck()
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Healthy", document.RootElement.GetProperty("status").GetString());

        var checks = document.RootElement.GetProperty("checks").EnumerateArray().ToArray();
        Assert.Contains(
            checks,
            check => check.GetProperty("name").GetString() == "postgres"
                && check.GetProperty("status").GetString() == "Healthy");
    }

    [Fact]
    public async Task GetOpenApi_ReturnsDocumentWithHealthEndpoint()
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/openapi/v1.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(document.RootElement.TryGetProperty("openapi", out _));
        Assert.True(document.RootElement.GetProperty("paths").TryGetProperty("/health", out _));
    }
}
