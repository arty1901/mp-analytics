using MpAnalytics.Core.Accounts;

namespace MpAnalytics.Core.Ads;

public sealed class AdStatDaily
{
    public const int MaxCampaignIdLength = 128;
    public const int MaxCampaignNameLength = 256;
    public const int MaxProductExternalIdLength = 64;

    private AdStatDaily()
    {
        CampaignExternalId = string.Empty;
        ProductExternalId = string.Empty;
    }

    private AdStatDaily(
        Guid id,
        Guid accountId,
        Marketplace marketplace,
        DateOnly statDate,
        string campaignExternalId,
        string? campaignName,
        Guid? productId,
        string productExternalId,
        int impressions,
        int clicks,
        decimal spend,
        decimal attributedRevenue,
        int orders,
        DateTimeOffset now)
    {
        Id = id;
        AccountId = accountId;
        Marketplace = marketplace;
        StatDate = statDate;
        CampaignExternalId = campaignExternalId;
        CampaignName = campaignName;
        ProductId = productId;
        ProductExternalId = productExternalId;
        Impressions = impressions;
        Clicks = clicks;
        Spend = spend;
        AttributedRevenue = attributedRevenue;
        Orders = orders;
        UpdatedAt = now;
    }

    public Guid Id { get; private set; }

    public Guid AccountId { get; private set; }

    public Marketplace Marketplace { get; private set; }

    public DateOnly StatDate { get; private set; }

    public string CampaignExternalId { get; private set; }

    public string? CampaignName { get; private set; }

    public Guid? ProductId { get; private set; }

    public string ProductExternalId { get; private set; }

    public int Impressions { get; private set; }

    public int Clicks { get; private set; }

    public decimal Spend { get; private set; }

    public decimal AttributedRevenue { get; private set; }

    public int Orders { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static AdStatDaily Create(
        Guid accountId,
        Marketplace marketplace,
        DateOnly statDate,
        string campaignExternalId,
        string? campaignName,
        Guid? productId,
        string? productExternalId,
        int impressions,
        int clicks,
        decimal spend,
        decimal attributedRevenue,
        int orders,
        DateTimeOffset now)
    {
        var normalizedCampaignId = NormalizeRequired(campaignExternalId, MaxCampaignIdLength);
        var normalizedProductExternalId = NormalizeOptional(productExternalId) ?? string.Empty;
        if (normalizedProductExternalId.Length > MaxProductExternalIdLength)
        {
            throw new ArgumentException(
                $"Product external id must be at most {MaxProductExternalIdLength} characters long.",
                nameof(productExternalId));
        }

        ValidateMetrics(impressions, clicks, spend, attributedRevenue, orders);
        return new AdStatDaily(
            Guid.CreateVersion7(),
            accountId,
            marketplace,
            statDate,
            normalizedCampaignId,
            NormalizeName(campaignName),
            productId,
            normalizedProductExternalId,
            impressions,
            clicks,
            spend,
            attributedRevenue,
            orders,
            now);
    }

    public void Update(
        string? campaignName,
        Guid? productId,
        int impressions,
        int clicks,
        decimal spend,
        decimal attributedRevenue,
        int orders,
        DateTimeOffset now)
    {
        ValidateMetrics(impressions, clicks, spend, attributedRevenue, orders);
        CampaignName = NormalizeName(campaignName);
        ProductId = productId;
        Impressions = impressions;
        Clicks = clicks;
        Spend = spend;
        AttributedRevenue = attributedRevenue;
        Orders = orders;
        UpdatedAt = now;
    }

    private static void ValidateMetrics(
        int impressions,
        int clicks,
        decimal spend,
        decimal attributedRevenue,
        int orders)
    {
        if (impressions < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(impressions), impressions, "Impressions must not be negative.");
        }

        if (clicks < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(clicks), clicks, "Clicks must not be negative.");
        }

        if (spend < 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(spend), spend, "Spend must not be negative.");
        }

        if (attributedRevenue < 0m)
        {
            throw new ArgumentOutOfRangeException(
                nameof(attributedRevenue),
                attributedRevenue,
                "Attributed revenue must not be negative.");
        }

        if (orders < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(orders), orders, "Orders must not be negative.");
        }
    }

    private static string NormalizeRequired(string value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("Value must not be empty.", nameof(value));
        }

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw new ArgumentException(
                $"Value must be at most {maxLength} characters long.",
                nameof(value));
        }

        return trimmed;
    }

    private static string? NormalizeOptional(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? NormalizeName(string? value)
    {
        var normalized = NormalizeOptional(value);
        if (normalized is null)
        {
            return null;
        }

        return normalized.Length <= MaxCampaignNameLength
            ? normalized
            : normalized[..MaxCampaignNameLength];
    }
}
