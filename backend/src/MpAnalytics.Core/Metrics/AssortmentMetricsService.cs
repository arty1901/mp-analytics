namespace MpAnalytics.Core.Metrics;

public sealed class AssortmentMetricsService(
    IAssortmentRepository repository,
    AssortmentOptions options)
{
    public async Task<AssortmentMetricsResult> GetAsync(
        AssortmentQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        ValidatePeriod(query.From, query.To);
        var facts = await repository.GetFactsAsync(
            query.From,
            query.To,
            query.Marketplace,
            cancellationToken);
        return AssortmentMetricsCalculator.Calculate(
            facts,
            query.From,
            query.To,
            query.Marketplace,
            query.Category,
            query.Sku,
            options);
    }

    internal static void ValidatePeriod(DateOnly from, DateOnly to)
    {
        if (from > to)
        {
            throw new ArgumentOutOfRangeException(
                nameof(from),
                from,
                "Period start must not be after period end.");
        }

        var days = to.DayNumber - from.DayNumber + 1;
        if (days > MetricsLimits.MaxPeriodDays)
        {
            throw new ArgumentOutOfRangeException(
                nameof(to),
                to,
                $"Period must not exceed {MetricsLimits.MaxPeriodDays} days.");
        }
    }
}
