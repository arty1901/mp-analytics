using System.Text.RegularExpressions;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Metrics;

namespace MpAnalytics.Core.Ai;

public sealed record ReviewInsightsQuery(DateOnly From, DateOnly To, Marketplace? Marketplace);

public sealed record ReviewInsightItem(
    Guid Id,
    DateTimeOffset CreatedAt,
    Marketplace Marketplace,
    string? VendorCode,
    string? ProductTitle,
    int Rating,
    string? Text);

public sealed record ReviewRatingDistribution(int Five, int Four, int Three, int Two, int One);

public sealed record ReviewInsightSample(
    Guid ReviewId,
    Marketplace Marketplace,
    string? VendorCode,
    int Rating,
    string Snippet);

public sealed record ReviewInsightsResult(
    bool Available,
    DateOnly From,
    DateOnly To,
    Marketplace? Marketplace,
    int TotalCount,
    decimal? AverageRating,
    ReviewRatingDistribution Distribution,
    int PositiveCount,
    int NegativeCount,
    int NeutralCount,
    IReadOnlyList<ReviewInsightSample> Samples);

public interface IReviewInsightsRepository
{
    Task<IReadOnlyList<ReviewInsightItem>> GetAsync(
        ReviewInsightsQuery query,
        CancellationToken cancellationToken);
}

public sealed class ReviewInsightsService(IReviewInsightsRepository repository)
{
    public const int MaxSamples = 100;

    public async Task<ReviewInsightsResult> GetAsync(
        ReviewInsightsQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        AssortmentMetricsService.ValidatePeriod(query.From, query.To);

        var items = await repository.GetAsync(query, cancellationToken);
        var selected = items
            .Where(item => MoscowTime.ToDate(item.CreatedAt) is var day
                && day >= query.From
                && day <= query.To
                && (query.Marketplace is null || item.Marketplace == query.Marketplace))
            .OrderByDescending(item => item.CreatedAt)
            .ThenByDescending(item => item.Id)
            .ToList();
        var count = selected.Count;
        var distribution = new ReviewRatingDistribution(
            selected.Count(item => item.Rating == 5),
            selected.Count(item => item.Rating == 4),
            selected.Count(item => item.Rating == 3),
            selected.Count(item => item.Rating == 2),
            selected.Count(item => item.Rating == 1));
        var positive = distribution.Five + distribution.Four;
        var negative = distribution.One + distribution.Two;
        var neutral = distribution.Three;
        var average = count > 0
            ? MetricMath.Round(selected.Sum(item => (decimal)Math.Clamp(item.Rating, 1, 5)) / count)
            : (decimal?)null;
        var samples = selected
            .Select(item => new ReviewInsightSample(
                item.Id,
                item.Marketplace,
                item.VendorCode,
                item.Rating,
                ReviewTextSanitizer.Sanitize(item.Text)))
            .Where(sample => sample.Snippet.Length > 0)
            .Take(MaxSamples)
            .ToList();

        return new ReviewInsightsResult(
            count > 0,
            query.From,
            query.To,
            query.Marketplace,
            count,
            average,
            distribution,
            positive,
            negative,
            neutral,
            samples);
    }
}

public static partial class ReviewTextSanitizer
{
    public const int MaxLength = 300;

    public static string Sanitize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var cleaned = UrlPattern().Replace(text, " ");
        cleaned = EmailPattern().Replace(cleaned, " ");
        cleaned = PhonePattern().Replace(cleaned, " ");
        cleaned = CardNumberPattern().Replace(cleaned, " ");
        cleaned = LongNumberPattern().Replace(cleaned, " ");
        cleaned = HandlePattern().Replace(cleaned, " ");
        cleaned = WhitespacePattern().Replace(cleaned, " ").Trim();
        if (cleaned.Length > MaxLength)
        {
            cleaned = string.Concat(cleaned.AsSpan(0, MaxLength - 1).TrimEnd(), "…");
        }

        return cleaned;
    }

    [GeneratedRegex(@"(?:https?://|www\.)\S+", RegexOptions.IgnoreCase)]
    private static partial Regex UrlPattern();

    [GeneratedRegex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}", RegexOptions.IgnoreCase)]
    private static partial Regex EmailPattern();

    [GeneratedRegex(@"(?<!\d)(?:\+?7|8)[\s\-()]*\d{3}[\s\-()]*\d{3}[\s\-]*\d{2}[\s\-]*\d{2}(?!\d)")]
    private static partial Regex PhonePattern();

    [GeneratedRegex(@"(?<!\d)(?:\d[\s\-]?){12,}\d(?!\d)")]
    private static partial Regex CardNumberPattern();

    [GeneratedRegex(@"(?<!\d)\d{6,}(?!\d)")]
    private static partial Regex LongNumberPattern();

    [GeneratedRegex(@"(?<![\w@])@[A-Za-z0-9_]{2,}")]
    private static partial Regex HandlePattern();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespacePattern();
}
