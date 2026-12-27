using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Ai;
using MpAnalytics.Core.Metrics;

namespace MpAnalytics.Core.Analytics;

public sealed record ReviewsQuery(
    DateOnly From,
    DateOnly To,
    Marketplace? Marketplace,
    string? Category,
    string? Sku);

public sealed record ReviewFact(
    Guid? ProductId,
    Marketplace Marketplace,
    string ExternalId,
    string? ProductExternalId,
    string? VendorCode,
    string? Title,
    string? Category,
    int Rating,
    string? Text,
    DateTimeOffset CreatedAt,
    DateTimeOffset? RespondedAt);

public sealed record QuestionFact(
    Guid? ProductId,
    Marketplace Marketplace,
    string ExternalId,
    string? ProductExternalId,
    string? VendorCode,
    string? Title,
    string? Category,
    string? Text,
    DateTimeOffset CreatedAt,
    DateTimeOffset? AnsweredAt);

public sealed record ReviewsFacts(
    IReadOnlyList<ReviewFact> Reviews,
    IReadOnlyList<QuestionFact> Questions);

public interface IReviewsRepository
{
    Task<ReviewsFacts> GetFactsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        Marketplace? marketplace,
        CancellationToken cancellationToken);
}

public sealed record RatingDistribution(int Five, int Four, int Three, int Two, int One);

public sealed record ReviewsTotals(
    int ReviewCount,
    decimal? AverageRating,
    int PositiveCount,
    int NegativeCount,
    int NeutralCount,
    decimal? PositivePercent,
    decimal? NegativePercent,
    decimal? ResponseRatePercent,
    decimal? AverageResponseHours,
    int QuestionCount,
    int AnsweredQuestionCount,
    decimal? QuestionAnswerRatePercent);

public sealed record ReviewThemeMetric(
    string Theme,
    string Label,
    string Kind,
    int Count,
    decimal? SharePercent);

public sealed record ReviewDailyPoint(
    DateOnly Date,
    int ReviewCount,
    decimal? AverageRating,
    int NegativeCount,
    int QuestionCount);

public sealed record ReviewSample(
    Marketplace Marketplace,
    string? VendorCode,
    string? ProductTitle,
    int Rating,
    string Snippet,
    DateTimeOffset CreatedAt,
    bool Responded);

public sealed record ReviewsSkuRow(
    Guid? ProductId,
    Marketplace Marketplace,
    string? VendorCode,
    string? Title,
    string? Category,
    int ReviewCount,
    decimal? AverageRating,
    int PositiveCount,
    int NegativeCount,
    decimal? ResponseRatePercent,
    int QuestionCount,
    int AnsweredQuestionCount);

public sealed record ReviewsMetricsResult(
    DateOnly From,
    DateOnly To,
    DateOnly PreviousFrom,
    DateOnly PreviousTo,
    Marketplace? Marketplace,
    string? Category,
    string? Sku,
    ReviewsTotals Current,
    ReviewsTotals Previous,
    RatingDistribution Distribution,
    IReadOnlyList<string> Categories,
    IReadOnlyList<ReviewThemeMetric> Themes,
    IReadOnlyList<ReviewDailyPoint> Series,
    IReadOnlyList<ReviewSample> RecentSamples,
    IReadOnlyList<ReviewsSkuRow> BySku);

public sealed class ReviewsMetricsService(IReviewsRepository repository)
{
    public const int MaxSamples = 10;

    private sealed record ThemeRule(string Key, string Label, string Kind, string[] Keywords);

    private static readonly ThemeRule[] ThemeRules =
    [
        new(
            "negative_delivery",
            "Доставка",
            "negative",
            ["доставк", "курьер", "пункт выдачи", "опозда", "задерж", "долго шл", "не привез"]),
        new(
            "negative_quality",
            "Качество и брак",
            "negative",
            ["качеств", "брак", "сломан", "треснул", "дефект", "развалил", "плохо пошит", "тонк", "порвал"]),
        new(
            "negative_size",
            "Размер",
            "negative",
            ["размер", "маломер", "большемер", "велик", "маловат", "большеват"]),
        new(
            "negative_packaging",
            "Упаковка",
            "negative",
            ["упаков", "помят", "коробк", "плёнк", "пленк", "царапин", "скол"]),
        new(
            "negative_description",
            "Не соответствует описанию",
            "negative",
            ["не соответств", "другой цвет", "отличается от", "не как на фото", "темнее"]),
        new(
            "negative_price",
            "Цена",
            "negative",
            ["дорог", "переплат", "цена высок"]),
        new(
            "negative_service",
            "Поддержка и возврат",
            "negative",
            ["поддержк", "возврат", "вернул", "деньг", "не отвеча"]),
        new(
            "positive_quality",
            "Качество и материал",
            "positive",
            ["качеств", "материал", "плотн", "мягк", "удобн", "красив", "отличн", "хорош"]),
        new(
            "positive_delivery",
            "Быстрая доставка",
            "positive",
            ["быстр", "доставк", "в срок", "вовремя", "раньше"]),
        new(
            "positive_price",
            "Цена и ожидания",
            "positive",
            ["цена", "недорог", "соответств", "ожидан", "за свои деньги"]),
        new(
            "positive_packaging",
            "Упаковка",
            "positive",
            ["упаков", "подар", "аккурат"]),
    ];

    public async Task<ReviewsMetricsResult> GetAsync(
        ReviewsQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        AssortmentMetricsService.ValidatePeriod(query.From, query.To);
        var (previousFrom, previousTo) = AnalyticsPeriod.Previous(query.From, query.To);
        var facts = await repository.GetFactsAsync(
            previousFrom,
            query.To,
            query.Marketplace,
            cancellationToken);
        return Calculate(
            facts,
            query.From,
            query.To,
            previousFrom,
            previousTo,
            query.Marketplace,
            query.Category,
            query.Sku);
    }

    internal static ReviewsMetricsResult Calculate(
        ReviewsFacts facts,
        DateOnly from,
        DateOnly to,
        DateOnly previousFrom,
        DateOnly previousTo,
        Marketplace? marketplace,
        string? category,
        string? sku)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var allReviews = facts.Reviews
            .Where(item => marketplace is null || item.Marketplace == marketplace)
            .ToList();
        var allQuestions = facts.Questions
            .Where(item => marketplace is null || item.Marketplace == marketplace)
            .ToList();
        var filteredReviews = allReviews
            .Where(item => AnalyticsFilters.MatchesCategory(item.Category, category))
            .Where(item => AnalyticsFilters.MatchesSku(item.VendorCode, item.ProductExternalId, sku))
            .ToList();
        var filteredQuestions = allQuestions
            .Where(item => AnalyticsFilters.MatchesCategory(item.Category, category))
            .Where(item => AnalyticsFilters.MatchesSku(item.VendorCode, item.ProductExternalId, sku))
            .ToList();

        var currentReviews = filteredReviews
            .Where(item => InPeriod(MoscowTime.ToDate(item.CreatedAt), from, to))
            .ToList();
        var currentQuestions = filteredQuestions
            .Where(item => InPeriod(MoscowTime.ToDate(item.CreatedAt), from, to))
            .ToList();
        var previousReviews = filteredReviews
            .Where(item => InPeriod(MoscowTime.ToDate(item.CreatedAt), previousFrom, previousTo))
            .ToList();
        var previousQuestions = filteredQuestions
            .Where(item => InPeriod(MoscowTime.ToDate(item.CreatedAt), previousFrom, previousTo))
            .ToList();

        var categories = AnalyticsFilters.Categories(
            allReviews.Where(item => InPeriod(MoscowTime.ToDate(item.CreatedAt), from, to))
                .Select(item => item.Category)
                .Concat(allQuestions.Where(item => InPeriod(MoscowTime.ToDate(item.CreatedAt), from, to))
                    .Select(item => item.Category)));

        var distribution = BuildDistribution(currentReviews);
        var negativeReviews = currentReviews.Where(item => RatingOf(item) <= 2).ToList();
        var positiveReviews = currentReviews.Where(item => RatingOf(item) >= 4).ToList();
        var themes = BuildThemes(currentReviews, negativeReviews, positiveReviews);
        var series = AnalyticsPeriod.EnumerateDays(from, to)
            .Select(day =>
            {
                var reviews = currentReviews.Where(item => MoscowTime.ToDate(item.CreatedAt) == day).ToList();
                return new ReviewDailyPoint(
                    day,
                    reviews.Count,
                    AverageRating(reviews),
                    reviews.Count(item => RatingOf(item) <= 2),
                    currentQuestions.Count(item => MoscowTime.ToDate(item.CreatedAt) == day));
            })
            .ToList();
        var samples = currentReviews
            .Select(item => new ReviewSample(
                item.Marketplace,
                item.VendorCode,
                item.Title,
                RatingOf(item),
                ReviewTextSanitizer.Sanitize(item.Text),
                item.CreatedAt,
                item.RespondedAt is not null))
            .Where(sample => sample.Snippet.Length > 0)
            .OrderByDescending(sample => sample.CreatedAt)
            .Take(MaxSamples)
            .ToList();

        return new ReviewsMetricsResult(
            from,
            to,
            previousFrom,
            previousTo,
            marketplace,
            category,
            sku,
            BuildTotals(currentReviews, currentQuestions),
            BuildTotals(previousReviews, previousQuestions),
            distribution,
            categories,
            themes,
            series,
            samples,
            BuildSkuRows(currentReviews, currentQuestions));
    }

    private static RatingDistribution BuildDistribution(List<ReviewFact> reviews)
        => new(
            reviews.Count(item => RatingOf(item) == 5),
            reviews.Count(item => RatingOf(item) == 4),
            reviews.Count(item => RatingOf(item) == 3),
            reviews.Count(item => RatingOf(item) == 2),
            reviews.Count(item => RatingOf(item) == 1));

    private static List<ReviewThemeMetric> BuildThemes(
        List<ReviewFact> reviews,
        List<ReviewFact> negativeReviews,
        List<ReviewFact> positiveReviews)
    {
        var result = new List<ReviewThemeMetric>();
        foreach (var rule in ThemeRules)
        {
            var source = rule.Kind == "negative" ? negativeReviews : positiveReviews;
            if (source.Count == 0)
            {
                continue;
            }

            var count = source.Count(review => MatchesTheme(review.Text, rule.Keywords));
            if (count == 0)
            {
                continue;
            }

            result.Add(new ReviewThemeMetric(
                rule.Key,
                rule.Label,
                rule.Kind,
                count,
                MetricMath.Percent(count, source.Count)));
        }

        return result
            .OrderByDescending(theme => theme.Count)
            .ThenBy(theme => theme.Kind, StringComparer.Ordinal)
            .ThenBy(theme => theme.Label, StringComparer.Ordinal)
            .Take(reviews.Count > 0 ? 8 : 0)
            .ToList();
    }

    private static bool MatchesTheme(string? text, string[] keywords)
    {
        var sanitized = ReviewTextSanitizer.Sanitize(text).ToLowerInvariant();
        if (sanitized.Length == 0)
        {
            return false;
        }

        return keywords.Any(keyword => sanitized.Contains(keyword, StringComparison.Ordinal));
    }

    private static ReviewsTotals BuildTotals(
        List<ReviewFact> reviews,
        List<QuestionFact> questions)
    {
        var count = reviews.Count;
        var positive = reviews.Count(item => RatingOf(item) >= 4);
        var negative = reviews.Count(item => RatingOf(item) <= 2);
        var neutral = count - positive - negative;
        var responded = reviews.Where(item => item.RespondedAt is not null).ToList();
        var responseHours = responded
            .Select(item => Math.Max(0d, (item.RespondedAt!.Value - item.CreatedAt).TotalHours))
            .ToList();
        var answeredQuestions = questions.Count(item => item.AnsweredAt is not null);
        return new ReviewsTotals(
            count,
            AverageRating(reviews),
            positive,
            negative,
            neutral,
            MetricMath.Percent(positive, count),
            MetricMath.Percent(negative, count),
            MetricMath.Percent(responded.Count, count),
            responseHours.Count > 0
                ? MetricMath.Round((decimal)responseHours.Average())
                : null,
            questions.Count,
            answeredQuestions,
            MetricMath.Percent(answeredQuestions, questions.Count));
    }

    private static decimal? AverageRating(List<ReviewFact> reviews)
    {
        if (reviews.Count == 0)
        {
            return null;
        }

        return MetricMath.Round(reviews.Average(item => (decimal)RatingOf(item)));
    }

    private static int RatingOf(ReviewFact review)
        => Math.Clamp(review.Rating, 1, 5);

    private static List<ReviewsSkuRow> BuildSkuRows(
        List<ReviewFact> reviews,
        List<QuestionFact> questions)
    {
        var rows = new Dictionary<string, SkuAccumulator>(StringComparer.Ordinal);
        foreach (var review in reviews)
        {
            var accumulator = GetSku(rows, review.ProductId, review.Marketplace, review.ProductExternalId);
            accumulator.VendorCode ??= review.VendorCode;
            accumulator.Title ??= review.Title;
            accumulator.Category ??= review.Category;
            accumulator.Reviews.Add(review);
        }

        foreach (var question in questions)
        {
            var accumulator = GetSku(rows, question.ProductId, question.Marketplace, question.ProductExternalId);
            accumulator.VendorCode ??= question.VendorCode;
            accumulator.Title ??= question.Title;
            accumulator.Category ??= question.Category;
            accumulator.Questions.Add(question);
        }

        return rows.Values
            .Select(accumulator =>
            {
                var answered = accumulator.Questions.Count(question => question.AnsweredAt is not null);
                var responded = accumulator.Reviews.Count(review => review.RespondedAt is not null);
                return new ReviewsSkuRow(
                    accumulator.ProductId,
                    accumulator.Marketplace,
                    accumulator.VendorCode,
                    accumulator.Title,
                    accumulator.Category,
                    accumulator.Reviews.Count,
                    AverageRating(accumulator.Reviews),
                    accumulator.Reviews.Count(review => RatingOf(review) >= 4),
                    accumulator.Reviews.Count(review => RatingOf(review) <= 2),
                    MetricMath.Percent(responded, accumulator.Reviews.Count),
                    accumulator.Questions.Count,
                    answered);
            })
            .OrderByDescending(row => row.ReviewCount)
            .ThenByDescending(row => row.QuestionCount)
            .ThenBy(row => row.VendorCode ?? string.Empty, StringComparer.Ordinal)
            .ToList();
    }

    private static SkuAccumulator GetSku(
        Dictionary<string, SkuAccumulator> rows,
        Guid? productId,
        Marketplace marketplace,
        string? externalId)
    {
        var key = productId is { } id
            ? $"id:{id}"
            : $"ext:{marketplace}:{externalId ?? string.Empty}";
        if (!rows.TryGetValue(key, out var accumulator))
        {
            accumulator = new SkuAccumulator(productId, marketplace);
            rows[key] = accumulator;
        }

        return accumulator;
    }

    private static bool InPeriod(DateOnly day, DateOnly from, DateOnly to)
        => day >= from && day <= to;

    private sealed class SkuAccumulator(Guid? productId, Marketplace marketplace)
    {
        public Guid? ProductId { get; } = productId;

        public Marketplace Marketplace { get; } = marketplace;

        public string? VendorCode { get; set; }

        public string? Title { get; set; }

        public string? Category { get; set; }

        public List<ReviewFact> Reviews { get; } = [];

        public List<QuestionFact> Questions { get; } = [];
    }
}
