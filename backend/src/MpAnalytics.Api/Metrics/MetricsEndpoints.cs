using MpAnalytics.Contracts.Metrics;
using MpAnalytics.Core.Metrics;

namespace MpAnalytics.Api.Metrics;

public static class MetricsEndpoints
{
    public static RouteGroupBuilder MapMetricsEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet("/metrics", GetMetrics)
            .RequireAuthorization()
            .WithName("GetMetrics")
            .WithTags("Metrics");

        return group;
    }

    private static IResult GetMetrics()
        => Results.Ok(MetricRegistry.All
            .Select(metric => new MetricDefinitionResponse(
                metric.Code,
                metric.Title,
                metric.Formula,
                metric.Source,
                metric.Granularity,
                metric.Available,
                metric.Note))
            .ToList());
}
