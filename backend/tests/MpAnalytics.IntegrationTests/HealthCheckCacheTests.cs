using System.Net;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace MpAnalytics.IntegrationTests;

[Collection(ApiTestGroup.Name)]
public sealed class HealthCheckCacheTests(ApiFactory factory)
{
    [Fact]
    public async Task GetHealth_WithinCacheTtl_RunsHealthChecksOnce()
    {
        var check = new CountingHealthCheck();
        using var countingFactory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.Configure<HealthCheckServiceOptions>(options =>
                    options.Registrations.Add(new HealthCheckRegistration(
                        "counting",
                        check,
                        HealthStatus.Unhealthy,
                        tags: null)))));
        using var client = countingFactory.CreateClient();

        using var first = await client.GetAsync("/health");
        using var second = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(1, check.Calls);
    }

    private sealed class CountingHealthCheck : IHealthCheck
    {
        private int calls;

        public int Calls => Volatile.Read(ref calls);

        public Task<HealthCheckResult> CheckHealthAsync(
            HealthCheckContext context,
            CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref calls);
            return Task.FromResult(HealthCheckResult.Healthy());
        }
    }
}
