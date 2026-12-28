using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace MpAnalytics.Api.Startup;

public sealed record HealthCheckItem(string Name, HealthStatus Status);

public sealed record HealthCheckSnapshot(
    HealthStatus Status,
    IReadOnlyList<HealthCheckItem> Checks);

public sealed class HealthCheckCache(
    HealthCheckService healthCheckService,
    TimeProvider timeProvider) : IDisposable
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(5);

    private readonly SemaphoreSlim gate = new(1, 1);
    private HealthCheckSnapshot? cached;
    private DateTimeOffset expiresAt;

    public async Task<HealthCheckSnapshot> GetAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        if (cached is { } snapshot && now < expiresAt)
        {
            return snapshot;
        }

        await gate.WaitAsync(cancellationToken);
        try
        {
            now = timeProvider.GetUtcNow();
            if (cached is { } current && now < expiresAt)
            {
                return current;
            }

            var report = await healthCheckService.CheckHealthAsync(cancellationToken);
            var result = new HealthCheckSnapshot(
                report.Status,
                report.Entries
                    .Select(entry => new HealthCheckItem(entry.Key, entry.Value.Status))
                    .ToList());
            cached = result;
            expiresAt = now.Add(CacheTtl);
            return result;
        }
        finally
        {
            gate.Release();
        }
    }

    public void Dispose() => gate.Dispose();
}
