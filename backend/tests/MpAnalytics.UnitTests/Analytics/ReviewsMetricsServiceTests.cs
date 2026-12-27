using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Analytics;
using MpAnalytics.Core.Metrics;

namespace MpAnalytics.UnitTests.Analytics;

public sealed class ReviewsMetricsServiceTests
{
    private static readonly DateOnly From = new(2026, 12, 10);
    private static readonly DateOnly To = new(2026, 12, 11);
    private static readonly DateTimeOffset PreviousDay = AtMoscow(new DateOnly(2026, 12, 9), 10);
    private static readonly Guid ProductA = Guid.CreateVersion7();
    private static readonly Guid ProductB = Guid.CreateVersion7();

    [Fact]
    public async Task GetAsync_CalculatesRatingsResponsesQuestionsThemesAndSanitizesSamples()
    {
        var fiveAt = AtMoscow(From, 10);
        var facts = new ReviewsFacts(
        [
            new(ProductA, Marketplace.Wb, "r1", "wb-1", "WB-A", "Куртка", "Одежда", 5,
                "Отличное качество, быстрая доставка. Тел. +7 (999) 123-45-67", fiveAt, fiveAt.AddHours(2)),
            new(ProductA, Marketplace.Wb, "r2", "wb-1", "WB-A", "Куртка", "Одежда", 1,
                "Брак и доставка опоздала", AtMoscow(To, 11), AtMoscow(To, 17)),
            new(ProductB, Marketplace.Ozon, "r3", "oz-2", "OZ-B", "Кружка", "Посуда", 2,
                "Не соответствует описанию, пишите @demo_user", AtMoscow(To, 12), null),
            new(ProductB, Marketplace.Ozon, "r4", "oz-2", "OZ-B", "Кружка", "Посуда", 4,
                null, AtMoscow(To, 13), null),
            new(ProductA, Marketplace.Wb, "r-prev", "wb-1", "WB-A", "Куртка", "Одежда", 4,
                "Хорошо", PreviousDay, null),
        ],
        [
            new(ProductA, Marketplace.Wb, "q1", "wb-1", "WB-A", "Куртка", "Одежда",
                "Когда будет размер L?", AtMoscow(From, 12), AtMoscow(From, 14)),
            new(ProductB, Marketplace.Ozon, "q2", "oz-2", "OZ-B", "Кружка", "Посуда",
                "Какая крышка в комплекте?", AtMoscow(To, 12), null),
        ]);
        var service = new ReviewsMetricsService(new FakeReviewsRepository(facts));

        var result = await service.GetAsync(
            new ReviewsQuery(From, To, null, null, null),
            CancellationToken.None);

        Assert.Equal(4, result.Current.ReviewCount);
        Assert.Equal(3.00m, result.Current.AverageRating);
        Assert.Equal(2, result.Current.PositiveCount);
        Assert.Equal(2, result.Current.NegativeCount);
        Assert.Equal(0, result.Current.NeutralCount);
        Assert.Equal(50m, result.Current.PositivePercent);
        Assert.Equal(50m, result.Current.NegativePercent);
        Assert.Equal(50m, result.Current.ResponseRatePercent);
        Assert.Equal(4m, result.Current.AverageResponseHours);
        Assert.Equal(2, result.Current.QuestionCount);
        Assert.Equal(1, result.Current.AnsweredQuestionCount);
        Assert.Equal(50m, result.Current.QuestionAnswerRatePercent);
        Assert.Equal(new RatingDistribution(1, 1, 0, 1, 1), result.Distribution);
        Assert.Equal(4.00m, result.Previous.AverageRating);
        Assert.Equal(1, result.Previous.ReviewCount);

        Assert.Contains(result.Themes, theme =>
            theme.Theme == "negative_delivery" && theme.Count == 1 && theme.SharePercent == 50m);
        Assert.Contains(result.Themes, theme =>
            theme.Theme == "negative_quality" && theme.Count == 1);
        Assert.Contains(result.Themes, theme =>
            theme.Theme == "negative_description" && theme.Count == 1);
        Assert.Contains(result.Themes, theme =>
            theme.Theme == "positive_quality" && theme.Count == 1);
        Assert.Contains(result.Themes, theme =>
            theme.Theme == "positive_delivery" && theme.Count == 1);

        var samples = result.RecentSamples;
        Assert.Equal(3, samples.Count);
        Assert.DoesNotContain(samples, sample => sample.Snippet.Contains("+7", StringComparison.Ordinal));
        Assert.DoesNotContain(samples, sample => sample.Snippet.Contains("@demo_user", StringComparison.Ordinal));
        Assert.Equal(2, result.Series.Count);
        Assert.Equal(1, result.Series[0].ReviewCount);
        Assert.Equal(1, result.Series[0].QuestionCount);
        Assert.Equal(3, result.Series[1].ReviewCount);
        Assert.Equal(2, result.BySku.Count);
        Assert.Equal("OZ-B", result.BySku[0].VendorCode);
        Assert.Equal(2, result.BySku[0].ReviewCount);
        Assert.Equal(1, result.BySku[0].QuestionCount);
        Assert.Equal("WB-A", result.BySku[1].VendorCode);
        Assert.Contains("Одежда", result.Categories);
        Assert.Contains("Посуда", result.Categories);
    }

    [Fact]
    public async Task GetAsync_AppliesFiltersAndHandlesEmptyData()
    {
        var facts = new ReviewsFacts(
        [
            new(ProductA, Marketplace.Wb, "r1", "wb-1", "WB-A", "Куртка", "Одежда", 5, "Хорошо",
                AtMoscow(From, 10), null),
            new(ProductB, Marketplace.Ozon, "r2", "oz-2", "OZ-B", "Кружка", "Посуда", 1, "Плохо",
                AtMoscow(From, 10), null),
        ], []);
        var service = new ReviewsMetricsService(new FakeReviewsRepository(facts));

        var filtered = await service.GetAsync(
            new ReviewsQuery(From, To, Marketplace.Ozon, Category: null, Sku: "oz-2"),
            CancellationToken.None);
        var empty = await new ReviewsMetricsService(new FakeReviewsRepository(new ReviewsFacts([], [])))
            .GetAsync(new ReviewsQuery(From, To, null, null, null), CancellationToken.None);

        Assert.Equal(1, filtered.Current.ReviewCount);
        Assert.Equal(1m, filtered.Current.AverageRating);
        Assert.Equal(1, filtered.Current.NegativeCount);
        Assert.Equal(0, empty.Current.ReviewCount);
        Assert.Null(empty.Current.AverageRating);
        Assert.Null(empty.Current.ResponseRatePercent);
        Assert.Empty(empty.RecentSamples);
        Assert.Empty(empty.Themes);
        Assert.Empty(empty.BySku);
    }

    private static DateTimeOffset AtMoscow(DateOnly day, int hour)
        => MoscowTime.DayStartUtc(day).AddHours(hour - 3);

    private sealed class FakeReviewsRepository(ReviewsFacts facts) : IReviewsRepository
    {
        public Task<ReviewsFacts> GetFactsAsync(
            DateOnly fromDate,
            DateOnly toDate,
            Marketplace? marketplace,
            CancellationToken cancellationToken)
            => Task.FromResult(facts);
    }
}
