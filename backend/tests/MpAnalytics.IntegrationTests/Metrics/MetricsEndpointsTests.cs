using System.Net;
using System.Text.Json;
using MpAnalytics.IntegrationTests.Ozon;

namespace MpAnalytics.IntegrationTests.Metrics;

[Collection(ApiTestGroup.Name)]
public sealed class MetricsEndpointsTests(ApiFactory factory)
{
    [Fact]
    public async Task GetMetrics_WithoutToken_ReturnsUnauthorized()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/api/v1/metrics");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task GetMetrics_ReturnsRegistryWithAllMetricsAvailable()
    {
        using var client = await OzonTestApi.CreateAuthorizedClientAsync(factory);

        using var response = await client.GetAsync("/api/v1/metrics");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var metrics = document.RootElement.EnumerateArray().ToList();
        var byCode = metrics.ToDictionary(
            metric => metric.GetProperty("code").GetString()!,
            metric => metric.Clone(),
            StringComparer.Ordinal);

        var gmvBought = byCode["gmv_bought"];
        Assert.True(gmvBought.GetProperty("available").GetBoolean());
        Assert.False(string.IsNullOrWhiteSpace(gmvBought.GetProperty("formula").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(gmvBought.GetProperty("source").GetString()));

        var commission = byCode["commission"];
        Assert.True(commission.GetProperty("available").GetBoolean());
        Assert.Equal("finance_operations", commission.GetProperty("source").GetString());
        Assert.Contains(
            "Финансы",
            commission.GetProperty("note").GetString(),
            StringComparison.Ordinal);
        Assert.All(metrics, metric => Assert.True(metric.GetProperty("available").GetBoolean()));
        Assert.Equal(metrics.Count, byCode.Count);
    }
}
