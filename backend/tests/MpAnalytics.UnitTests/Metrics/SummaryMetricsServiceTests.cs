using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Metrics;

namespace MpAnalytics.UnitTests.Metrics;

public sealed class SummaryMetricsServiceTests
{
    [Fact]
    public async Task GetSummaryAsync_LoadsCombinedWindowAndComputesPreviousPeriod()
    {
        var repository = new RecordingMetricsRepository();
        var service = new SummaryMetricsService(repository);
        var query = new MetricsQuery(
            new DateOnly(2026, 12, 10),
            new DateOnly(2026, 12, 16),
            Marketplace.Ozon);

        var result = await service.GetSummaryAsync(query, CancellationToken.None);

        Assert.Equal(new DateOnly(2026, 12, 3), repository.RequestedFrom);
        Assert.Equal(new DateOnly(2026, 12, 16), repository.RequestedTo);
        Assert.Equal(Marketplace.Ozon, repository.RequestedMarketplace);
        Assert.Equal(1, repository.Calls);
        Assert.Equal(new DateOnly(2026, 12, 10), result.From);
        Assert.Equal(new DateOnly(2026, 12, 16), result.To);
        Assert.Equal(new DateOnly(2026, 12, 3), result.PreviousFrom);
        Assert.Equal(new DateOnly(2026, 12, 9), result.PreviousTo);
        Assert.Equal(Marketplace.Ozon, result.Marketplace);
        Assert.Equal(7, result.Series.Count);
    }

    [Fact]
    public async Task GetSummaryAsync_RejectsInvertedPeriod()
    {
        var service = new SummaryMetricsService(new RecordingMetricsRepository());
        var query = new MetricsQuery(
            new DateOnly(2026, 12, 16),
            new DateOnly(2026, 12, 10),
            Marketplace: null);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => service.GetSummaryAsync(query, CancellationToken.None));
    }

    [Fact]
    public async Task GetSummaryAsync_RejectsPeriodLongerThanMax()
    {
        var service = new SummaryMetricsService(new RecordingMetricsRepository());
        var from = new DateOnly(2025, 1, 1);
        var to = from.AddDays(MetricsLimits.MaxPeriodDays);
        var query = new MetricsQuery(from, to, Marketplace: null);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => service.GetSummaryAsync(query, CancellationToken.None));
    }

    private sealed class RecordingMetricsRepository : IMetricsRepository
    {
        public DateOnly RequestedFrom { get; private set; }

        public DateOnly RequestedTo { get; private set; }

        public Marketplace? RequestedMarketplace { get; private set; }

        public int Calls { get; private set; }

        public Task<MetricsFacts> GetFactsAsync(
            DateOnly fromDate,
            DateOnly toDate,
            Marketplace? marketplace,
            CancellationToken cancellationToken)
        {
            Calls++;
            RequestedFrom = fromDate;
            RequestedTo = toDate;
            RequestedMarketplace = marketplace;
            return Task.FromResult(new MetricsFacts([], [], [], []));
        }
    }
}
