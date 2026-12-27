namespace MpAnalytics.Core.Metrics;

public sealed class StocksMetricsService(IStocksRepository repository)
{
    public async Task<StocksMetricsResult> GetAsync(
        StocksQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        AssortmentMetricsService.ValidatePeriod(query.From, query.To);
        var facts = await repository.GetFactsAsync(
            query.From,
            query.To,
            query.Marketplace,
            cancellationToken);
        return StocksMetricsCalculator.Calculate(
            facts,
            query.From,
            query.To,
            query.Marketplace,
            query.Category,
            query.Sku,
            query.Warehouse);
    }
}
