namespace MpAnalytics.Core.Metrics;

public sealed class AdsMetricsService(
    IAdsRepository adsRepository,
    IMetricsRepository metricsRepository)
{
    public async Task<AdsMetricsResult> GetAsync(
        AdsQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        AssortmentMetricsService.ValidatePeriod(query.From, query.To);
        var days = query.To.DayNumber - query.From.DayNumber + 1;
        var previousTo = query.From.AddDays(-1);
        var previousFrom = previousTo.AddDays(-(days - 1));
        var adsFacts = await adsRepository.GetFactsAsync(
            previousFrom,
            query.To,
            query.Marketplace,
            cancellationToken);
        var metricsFacts = await metricsRepository.GetFactsAsync(
            previousFrom,
            query.To,
            query.Marketplace,
            cancellationToken);
        return AdsMetricsCalculator.Calculate(
            adsFacts,
            metricsFacts.SaleLines,
            metricsFacts.Products,
            query.From,
            query.To,
            previousFrom,
            previousTo,
            query.Marketplace,
            query.Category,
            query.Sku,
            query.Campaign);
    }
}
