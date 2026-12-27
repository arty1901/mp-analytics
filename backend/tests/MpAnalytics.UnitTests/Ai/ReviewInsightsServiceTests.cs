using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Ai;

namespace MpAnalytics.UnitTests.Ai;

public sealed class ReviewInsightsServiceTests
{
    private static readonly DateOnly From = new(2026, 12, 1);
    private static readonly DateOnly To = new(2026, 12, 7);

    [Fact]
    public async Task GetAsync_FiltersByMoscowPeriodAndMarketplaceAndComputesStats()
    {
        var repository = new FakeReviewInsightsRepository();
        repository.Items.AddRange([
            Review(1, Marketplace.Wb, 5, "2026-12-01T10:00:00Z", "Отличное качество"),
            Review(2, Marketplace.Wb, 4, "2026-12-02T10:00:00Z", "Хорошо, пишите user@example.com"),
            Review(3, Marketplace.Wb, 3, "2026-12-03T10:00:00Z", "Нормально"),
            Review(4, Marketplace.Wb, 2, "2026-12-04T10:00:00Z", "Мало, звоните +7 999 123-45-67"),
            Review(5, Marketplace.Wb, 1, "2026-12-05T10:00:00Z", "Брак"),
            Review(6, Marketplace.Ozon, 5, "2026-12-06T10:00:00Z", "Другой МП"),
            Review(7, Marketplace.Wb, 1, "2026-11-30T10:00:00Z", "Вне периода"),
            Review(8, Marketplace.Wb, 1, "2026-12-01T22:30:00Z", "Уже 2 декабря по МСК"),
        ]);
        var service = new ReviewInsightsService(repository);

        var result = await service.GetAsync(
            new ReviewInsightsQuery(From, To, Marketplace.Wb),
            CancellationToken.None);

        Assert.Equal(new ReviewInsightsQuery(From, To, Marketplace.Wb), repository.LastQuery);
        Assert.True(result.Available);
        Assert.Equal(6, result.TotalCount);
        Assert.Equal(2.67m, result.AverageRating);
        Assert.Equal(new ReviewRatingDistribution(1, 1, 1, 1, 2), result.Distribution);
        Assert.Equal(2, result.PositiveCount);
        Assert.Equal(3, result.NegativeCount);
        Assert.Equal(1, result.NeutralCount);
        Assert.Equal(6, result.Samples.Count);
        Assert.Equal(Id(5), result.Samples[0].ReviewId);
        Assert.Equal(Id(4), result.Samples[1].ReviewId);
        Assert.Equal(Id(3), result.Samples[2].ReviewId);
        Assert.Equal(Id(2), result.Samples[3].ReviewId);
        Assert.Equal(Id(8), result.Samples[4].ReviewId);
        Assert.Equal(Id(1), result.Samples[5].ReviewId);
        Assert.DoesNotContain(
            result.Samples,
            sample => sample.Snippet.Contains('@') || sample.Snippet.Contains("999", StringComparison.Ordinal));
        Assert.Equal("Хорошо, пишите", result.Samples[3].Snippet);
    }

    [Fact]
    public async Task GetAsync_NoReviews_ReturnsUnavailableZeroStats()
    {
        var service = new ReviewInsightsService(new FakeReviewInsightsRepository());

        var result = await service.GetAsync(
            new ReviewInsightsQuery(From, To, Marketplace: null),
            CancellationToken.None);

        Assert.False(result.Available);
        Assert.Equal(0, result.TotalCount);
        Assert.Null(result.AverageRating);
        Assert.Equal(new ReviewRatingDistribution(0, 0, 0, 0, 0), result.Distribution);
        Assert.Empty(result.Samples);
    }

    [Fact]
    public async Task GetAsync_CapsSamplesAtHundredNewest()
    {
        var repository = new FakeReviewInsightsRepository();
        for (var i = 0; i < 120; i++)
        {
            repository.Items.Add(Review(
                i + 1,
                Marketplace.Wb,
                5,
                new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero).AddMinutes(i).ToString("O"),
                $"Отзыв {i}"));
        }

        var result = await new ReviewInsightsService(repository).GetAsync(
            new ReviewInsightsQuery(From, To, Marketplace.Wb),
            CancellationToken.None);

        Assert.Equal(120, result.TotalCount);
        Assert.Equal(100, result.Samples.Count);
        Assert.Equal(Id(120), result.Samples[0].ReviewId);
        Assert.Equal(Id(21), result.Samples[^1].ReviewId);
    }

    private static Guid Id(int value)
        => new($"00000000-0000-0000-0000-{value:D12}");

    private static ReviewInsightItem Review(
        int id,
        Marketplace marketplace,
        int rating,
        string createdAt,
        string text)
        => new(
            Id(id),
            DateTimeOffset.Parse(createdAt, System.Globalization.CultureInfo.InvariantCulture),
            marketplace,
            $"SKU-{id}",
            $"Товар {id}",
            rating,
            text);

    private sealed class FakeReviewInsightsRepository : IReviewInsightsRepository
    {
        public List<ReviewInsightItem> Items { get; } = [];

        public ReviewInsightsQuery? LastQuery { get; private set; }

        public Task<IReadOnlyList<ReviewInsightItem>> GetAsync(
            ReviewInsightsQuery query,
            CancellationToken cancellationToken)
        {
            LastQuery = query;
            IReadOnlyList<ReviewInsightItem> items = Items;
            return Task.FromResult(items);
        }
    }
}
