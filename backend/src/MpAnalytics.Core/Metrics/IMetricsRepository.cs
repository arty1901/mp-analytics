using MpAnalytics.Core.Accounts;

namespace MpAnalytics.Core.Metrics;

public interface IMetricsRepository
{
    Task<MetricsFacts> GetFactsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        Marketplace? marketplace,
        CancellationToken cancellationToken);
}
