using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;

namespace MpAnalytics.IntegrationTests;

[Collection(ApiTestGroup.Name)]
public sealed class ProductionAuthTests(ApiFactory factory)
{
    [Fact]
    public async Task DevAuth_IsNotMappedInProduction()
    {
        using var productionFactory = factory.WithWebHostBuilder(builder =>
            builder.UseEnvironment("Production").ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(ProductionTestConfiguration.Overrides)));
        using var client = productionFactory.CreateClient();
        using var response = await client.PostAsync("/api/v1/auth/dev", content: null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task OpenApi_IsNotMappedInProduction()
    {
        using var productionFactory = factory.WithWebHostBuilder(builder =>
            builder.UseEnvironment("Production").ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(ProductionTestConfiguration.Overrides)));
        using var client = productionFactory.CreateClient();
        using var response = await client.GetAsync("/openapi/v1.json");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
