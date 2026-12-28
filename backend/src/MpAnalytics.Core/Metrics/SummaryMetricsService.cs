namespace MpAnalytics.Core.Metrics;

public sealed class SummaryMetricsService(IMetricsRepository repository)
{
    public async Task<SummaryMetricsResult> GetSummaryAsync(
        MetricsQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (query.From > query.To)
        {
            throw new ArgumentOutOfRangeException(nameof(query), query, "Period start must not be after period end.");
        }

        var days = query.To.DayNumber - query.From.DayNumber + 1;
        if (days > MetricsLimits.MaxPeriodDays)
        {
            throw new ArgumentOutOfRangeException(
                nameof(query),
                query,
                $"Period must not exceed {MetricsLimits.MaxPeriodDays} days.");
        }

        var previousTo = query.From.AddDays(-1);
        var previousFrom = previousTo.AddDays(-(days - 1));
        var facts = await repository.GetFactsAsync(previousFrom, query.To, query.Marketplace, cancellationToken);
        return SummaryMetricsCalculator.Calculate(
            facts,
            query.From,
            query.To,
            previousFrom,
            previousTo,
            query.Marketplace,
            query.Category,
            query.Sku);
    }
}
