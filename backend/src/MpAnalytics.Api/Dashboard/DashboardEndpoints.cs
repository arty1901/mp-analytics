using MpAnalytics.Api.Sync;
using MpAnalytics.Contracts.Dashboard;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Analytics;
using MpAnalytics.Core.Metrics;

namespace MpAnalytics.Api.Dashboard;

public static partial class DashboardEndpoints
{
    private const int CategoryMaxLength = 256;
    private const int SkuMaxLength = 128;
    private const int WarehouseMaxLength = 256;
    private const int CampaignMaxLength = 128;

    public static RouteGroupBuilder MapDashboardEndpoints(this RouteGroupBuilder group)
    {
        var dashboard = group.MapGroup("/dashboard").RequireAuthorization();

        dashboard.MapGet("/summary", GetSummaryAsync)
            .WithName("GetDashboardSummary")
            .WithTags("Dashboard");
        dashboard.MapGet("/assortment", GetAssortmentAsync)
            .WithName("GetDashboardAssortment")
            .WithTags("Dashboard");
        dashboard.MapGet("/stocks", GetStocksAsync)
            .WithName("GetDashboardStocks")
            .WithTags("Dashboard");
        dashboard.MapGet("/ads", GetAdsAsync)
            .WithName("GetDashboardAds")
            .WithTags("Dashboard");
        dashboard.MapGet("/funnel", GetFunnelAsync)
            .WithName("GetDashboardFunnel")
            .WithTags("Dashboard");
        dashboard.MapGet("/reviews", GetReviewsAsync)
            .WithName("GetDashboardReviews")
            .WithTags("Dashboard");
        dashboard.MapGet("/search", GetSearchAsync)
            .WithName("GetDashboardSearch")
            .WithTags("Dashboard");
        dashboard.MapGet("/finance", GetFinanceAsync)
            .WithName("GetDashboardFinance")
            .WithTags("Dashboard");
        dashboard.MapGet("/supplies", GetSuppliesAsync)
            .WithName("GetDashboardSupplies")
            .WithTags("Dashboard");
        dashboard.MapGet("/prices", GetPricesAsync)
            .WithName("GetDashboardPrices")
            .WithTags("Dashboard");

        return group;
    }

    private static async Task<IResult> GetSummaryAsync(
        string? from,
        string? to,
        string? marketplace,
        SummaryMetricsService metricsService,
        TimeProvider timeProvider,
        ILogger<DashboardLogCategory> logger,
        CancellationToken cancellationToken)
    {
        var filters = ParseCommonFilters(from, to, marketplace, timeProvider);
        if (filters.Error is not null)
        {
            return filters.Error;
        }

        var result = await metricsService.GetSummaryAsync(
            new MetricsQuery(filters.From, filters.To, filters.Marketplace),
            cancellationToken);
        var marketplaceValue = MarketplaceLogValue(filters.Marketplace);
        LogSummaryCalculated(logger, filters.From, filters.To, marketplaceValue);
        return Results.Ok(DashboardResponseMapper.ToResponse(result));
    }

    private static async Task<IResult> GetAssortmentAsync(
        string? from,
        string? to,
        string? marketplace,
        string? category,
        string? sku,
        AssortmentMetricsService metricsService,
        TimeProvider timeProvider,
        ILogger<DashboardLogCategory> logger,
        CancellationToken cancellationToken)
    {
        var filters = ParseCommonFilters(from, to, marketplace, timeProvider);
        if (filters.Error is not null)
        {
            return filters.Error;
        }

        if (!TryNormalizeFilter(category, CategoryMaxLength, out var categoryFilter, out var filterError)
            || !TryNormalizeFilter(sku, SkuMaxLength, out var skuFilter, out filterError))
        {
            return filterError!;
        }

        var result = await metricsService.GetAsync(
            new AssortmentQuery(
                filters.From,
                filters.To,
                filters.Marketplace,
                categoryFilter,
                skuFilter),
            cancellationToken);
        var marketplaceValue = MarketplaceLogValue(filters.Marketplace);
        LogAssortmentCalculated(logger, filters.From, filters.To, marketplaceValue);
        return Results.Ok(DashboardAnalyticsResponseMapper.ToResponse(result));
    }

    private static async Task<IResult> GetStocksAsync(
        string? from,
        string? to,
        string? marketplace,
        string? category,
        string? sku,
        string? warehouse,
        StocksMetricsService metricsService,
        TimeProvider timeProvider,
        ILogger<DashboardLogCategory> logger,
        CancellationToken cancellationToken)
    {
        var filters = ParseCommonFilters(from, to, marketplace, timeProvider);
        if (filters.Error is not null)
        {
            return filters.Error;
        }

        if (!TryNormalizeFilter(category, CategoryMaxLength, out var categoryFilter, out var filterError)
            || !TryNormalizeFilter(sku, SkuMaxLength, out var skuFilter, out filterError)
            || !TryNormalizeFilter(warehouse, WarehouseMaxLength, out var warehouseFilter, out filterError))
        {
            return filterError!;
        }

        var result = await metricsService.GetAsync(
            new StocksQuery(
                filters.From,
                filters.To,
                filters.Marketplace,
                categoryFilter,
                skuFilter,
                warehouseFilter),
            cancellationToken);
        var marketplaceValue = MarketplaceLogValue(filters.Marketplace);
        LogStocksCalculated(logger, filters.From, filters.To, marketplaceValue);
        return Results.Ok(DashboardAnalyticsResponseMapper.ToResponse(result));
    }

    private static async Task<IResult> GetAdsAsync(
        string? from,
        string? to,
        string? marketplace,
        string? category,
        string? sku,
        string? campaign,
        AdsMetricsService metricsService,
        TimeProvider timeProvider,
        ILogger<DashboardLogCategory> logger,
        CancellationToken cancellationToken)
    {
        var filters = ParseCommonFilters(from, to, marketplace, timeProvider);
        if (filters.Error is not null)
        {
            return filters.Error;
        }

        if (!TryNormalizeFilter(category, CategoryMaxLength, out var categoryFilter, out var filterError)
            || !TryNormalizeFilter(sku, SkuMaxLength, out var skuFilter, out filterError)
            || !TryNormalizeFilter(campaign, CampaignMaxLength, out var campaignFilter, out filterError))
        {
            return filterError!;
        }

        var result = await metricsService.GetAsync(
            new AdsQuery(
                filters.From,
                filters.To,
                filters.Marketplace,
                categoryFilter,
                skuFilter,
                campaignFilter),
            cancellationToken);
        var marketplaceValue = MarketplaceLogValue(filters.Marketplace);
        LogAdsCalculated(logger, filters.From, filters.To, marketplaceValue);
        return Results.Ok(DashboardAnalyticsResponseMapper.ToResponse(result));
    }

    private static async Task<IResult> GetFunnelAsync(
        string? from,
        string? to,
        string? marketplace,
        string? category,
        string? sku,
        FunnelMetricsService metricsService,
        TimeProvider timeProvider,
        ILogger<DashboardLogCategory> logger,
        CancellationToken cancellationToken)
    {
        var filters = ParseCommonFilters(from, to, marketplace, timeProvider);
        if (filters.Error is not null)
        {
            return filters.Error;
        }

        if (!TryNormalizeFilter(category, CategoryMaxLength, out var categoryFilter, out var filterError)
            || !TryNormalizeFilter(sku, SkuMaxLength, out var skuFilter, out filterError))
        {
            return filterError!;
        }

        var result = await metricsService.GetAsync(
            new FunnelQuery(filters.From, filters.To, filters.Marketplace, categoryFilter, skuFilter),
            cancellationToken);
        var marketplaceValue = MarketplaceLogValue(filters.Marketplace);
        LogFunnelCalculated(logger, filters.From, filters.To, marketplaceValue);
        return Results.Ok(AdvancedDashboardResponseMapper.ToResponse(result));
    }

    private static async Task<IResult> GetReviewsAsync(
        string? from,
        string? to,
        string? marketplace,
        string? category,
        string? sku,
        ReviewsMetricsService metricsService,
        TimeProvider timeProvider,
        ILogger<DashboardLogCategory> logger,
        CancellationToken cancellationToken)
    {
        var filters = ParseCommonFilters(from, to, marketplace, timeProvider);
        if (filters.Error is not null)
        {
            return filters.Error;
        }

        if (!TryNormalizeFilter(category, CategoryMaxLength, out var categoryFilter, out var filterError)
            || !TryNormalizeFilter(sku, SkuMaxLength, out var skuFilter, out filterError))
        {
            return filterError!;
        }

        var result = await metricsService.GetAsync(
            new ReviewsQuery(filters.From, filters.To, filters.Marketplace, categoryFilter, skuFilter),
            cancellationToken);
        var marketplaceValue = MarketplaceLogValue(filters.Marketplace);
        LogReviewsCalculated(logger, filters.From, filters.To, marketplaceValue);
        return Results.Ok(AdvancedDashboardResponseMapper.ToResponse(result));
    }

    private static async Task<IResult> GetSearchAsync(
        string? from,
        string? to,
        string? marketplace,
        string? category,
        string? sku,
        SearchMetricsService metricsService,
        TimeProvider timeProvider,
        ILogger<DashboardLogCategory> logger,
        CancellationToken cancellationToken)
    {
        var filters = ParseCommonFilters(from, to, marketplace, timeProvider);
        if (filters.Error is not null)
        {
            return filters.Error;
        }

        if (!TryNormalizeFilter(category, CategoryMaxLength, out var categoryFilter, out var filterError)
            || !TryNormalizeFilter(sku, SkuMaxLength, out var skuFilter, out filterError))
        {
            return filterError!;
        }

        var result = await metricsService.GetAsync(
            new SearchQuery(filters.From, filters.To, filters.Marketplace, categoryFilter, skuFilter),
            cancellationToken);
        var marketplaceValue = MarketplaceLogValue(filters.Marketplace);
        LogSearchCalculated(logger, filters.From, filters.To, marketplaceValue);
        return Results.Ok(AdvancedDashboardResponseMapper.ToResponse(result));
    }

    private static async Task<IResult> GetFinanceAsync(
        string? from,
        string? to,
        string? marketplace,
        string? category,
        string? sku,
        FinanceMetricsService metricsService,
        TimeProvider timeProvider,
        ILogger<DashboardLogCategory> logger,
        CancellationToken cancellationToken)
    {
        var filters = ParseCommonFilters(from, to, marketplace, timeProvider);
        if (filters.Error is not null)
        {
            return filters.Error;
        }

        if (!TryNormalizeFilter(category, CategoryMaxLength, out var categoryFilter, out var filterError)
            || !TryNormalizeFilter(sku, SkuMaxLength, out var skuFilter, out filterError))
        {
            return filterError!;
        }

        var result = await metricsService.GetAsync(
            new FinanceQuery(filters.From, filters.To, filters.Marketplace, categoryFilter, skuFilter),
            cancellationToken);
        var marketplaceValue = MarketplaceLogValue(filters.Marketplace);
        LogFinanceCalculated(logger, filters.From, filters.To, marketplaceValue);
        return Results.Ok(AdvancedDashboardResponseMapper.ToResponse(result));
    }

    private static async Task<IResult> GetSuppliesAsync(
        string? from,
        string? to,
        string? marketplace,
        string? warehouse,
        SuppliesMetricsService metricsService,
        TimeProvider timeProvider,
        ILogger<DashboardLogCategory> logger,
        CancellationToken cancellationToken)
    {
        var filters = ParseCommonFilters(from, to, marketplace, timeProvider);
        if (filters.Error is not null)
        {
            return filters.Error;
        }

        if (!TryNormalizeFilter(
                warehouse,
                WarehouseMaxLength,
                out var warehouseFilter,
                out var filterError))
        {
            return filterError!;
        }

        var result = await metricsService.GetAsync(
            new SuppliesQuery(filters.From, filters.To, filters.Marketplace, warehouseFilter),
            cancellationToken);
        var marketplaceValue = MarketplaceLogValue(filters.Marketplace);
        LogSuppliesCalculated(logger, filters.From, filters.To, marketplaceValue);
        return Results.Ok(AdvancedDashboardResponseMapper.ToResponse(result));
    }

    private static async Task<IResult> GetPricesAsync(
        string? from,
        string? to,
        string? marketplace,
        string? category,
        string? sku,
        PricesMetricsService metricsService,
        TimeProvider timeProvider,
        ILogger<DashboardLogCategory> logger,
        CancellationToken cancellationToken)
    {
        var filters = ParseCommonFilters(from, to, marketplace, timeProvider);
        if (filters.Error is not null)
        {
            return filters.Error;
        }

        if (!TryNormalizeFilter(category, CategoryMaxLength, out var categoryFilter, out var filterError)
            || !TryNormalizeFilter(sku, SkuMaxLength, out var skuFilter, out filterError))
        {
            return filterError!;
        }

        var result = await metricsService.GetAsync(
            new PricesQuery(filters.From, filters.To, filters.Marketplace, categoryFilter, skuFilter),
            cancellationToken);
        var marketplaceValue = MarketplaceLogValue(filters.Marketplace);
        LogPricesCalculated(logger, filters.From, filters.To, marketplaceValue);
        return Results.Ok(AdvancedDashboardResponseMapper.ToResponse(result));
    }

    private static CommonFilters ParseCommonFilters(
        string? from,
        string? to,
        string? marketplace,
        TimeProvider timeProvider)
    {
        Marketplace? marketplaceFilter = null;
        if (!string.IsNullOrWhiteSpace(marketplace))
        {
            if (!SyncResponseMapper.TryParseMarketplace(marketplace, out var parsedMarketplace))
            {
                return CommonFilters.Failed(BadRequest("Неизвестный маркетплейс"));
            }

            marketplaceFilter = parsedMarketplace;
        }

        var today = MoscowTime.Today(timeProvider.GetUtcNow());
        DateOnly toDate;
        if (string.IsNullOrWhiteSpace(to))
        {
            toDate = today;
        }
        else if (!MetricsValidation.TryParseDate(to, out toDate))
        {
            return CommonFilters.Failed(BadRequest("Некорректная дата"));
        }

        if (toDate < MetricsValidation.MinSupportedDate
            || toDate > MetricsValidation.MaxSupportedDate)
        {
            return CommonFilters.Failed(BadRequest("Некорректный период"));
        }

        DateOnly fromDate;
        if (string.IsNullOrWhiteSpace(from))
        {
            fromDate = toDate.AddDays(-(MetricsLimits.DefaultPeriodDays - 1));
        }
        else if (!MetricsValidation.TryParseDate(from, out fromDate))
        {
            return CommonFilters.Failed(BadRequest("Некорректная дата"));
        }

        var periodError = MetricsValidation.ValidatePeriod(fromDate, toDate);
        if (periodError is not null)
        {
            return CommonFilters.Failed(BadRequest(periodError));
        }

        return new CommonFilters(fromDate, toDate, marketplaceFilter, null);
    }

    private static bool TryNormalizeFilter(
        string? value,
        int maxLength,
        out string? normalized,
        out IResult? error)
    {
        normalized = null;
        error = null;
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            error = BadRequest("Слишком длинное значение фильтра");
            return false;
        }

        normalized = trimmed;
        return true;
    }

    private static IResult BadRequest(string title)
        => Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: title);

    private static string MarketplaceLogValue(Marketplace? marketplace)
        => marketplace is { } value ? SyncResponseMapper.ToApiValue(value) : "all";

    private sealed record CommonFilters(
        DateOnly From,
        DateOnly To,
        Marketplace? Marketplace,
        IResult? Error)
    {
        public static CommonFilters Failed(IResult error)
            => new(default, default, null, error);
    }

    [LoggerMessage(EventId = 2080, Level = LogLevel.Information,
        Message = "Summary calculated: from={From}, to={To}, marketplace={Marketplace}")]
    private static partial void LogSummaryCalculated(
        ILogger logger,
        DateOnly from,
        DateOnly to,
        string marketplace);

    [LoggerMessage(EventId = 2081, Level = LogLevel.Information,
        Message = "Assortment dashboard calculated: from={From}, to={To}, marketplace={Marketplace}")]
    private static partial void LogAssortmentCalculated(
        ILogger logger,
        DateOnly from,
        DateOnly to,
        string marketplace);

    [LoggerMessage(EventId = 2082, Level = LogLevel.Information,
        Message = "Stocks dashboard calculated: from={From}, to={To}, marketplace={Marketplace}")]
    private static partial void LogStocksCalculated(
        ILogger logger,
        DateOnly from,
        DateOnly to,
        string marketplace);

    [LoggerMessage(EventId = 2083, Level = LogLevel.Information,
        Message = "Ads dashboard calculated: from={From}, to={To}, marketplace={Marketplace}")]
    private static partial void LogAdsCalculated(
        ILogger logger,
        DateOnly from,
        DateOnly to,
        string marketplace);

    [LoggerMessage(EventId = 2084, Level = LogLevel.Information,
        Message = "Funnel dashboard calculated: from={From}, to={To}, marketplace={Marketplace}")]
    private static partial void LogFunnelCalculated(
        ILogger logger,
        DateOnly from,
        DateOnly to,
        string marketplace);

    [LoggerMessage(EventId = 2085, Level = LogLevel.Information,
        Message = "Reviews dashboard calculated: from={From}, to={To}, marketplace={Marketplace}")]
    private static partial void LogReviewsCalculated(
        ILogger logger,
        DateOnly from,
        DateOnly to,
        string marketplace);

    [LoggerMessage(EventId = 2086, Level = LogLevel.Information,
        Message = "Search dashboard calculated: from={From}, to={To}, marketplace={Marketplace}")]
    private static partial void LogSearchCalculated(
        ILogger logger,
        DateOnly from,
        DateOnly to,
        string marketplace);

    [LoggerMessage(EventId = 2087, Level = LogLevel.Information,
        Message = "Finance dashboard calculated: from={From}, to={To}, marketplace={Marketplace}")]
    private static partial void LogFinanceCalculated(
        ILogger logger,
        DateOnly from,
        DateOnly to,
        string marketplace);

    [LoggerMessage(EventId = 2088, Level = LogLevel.Information,
        Message = "Supplies dashboard calculated: from={From}, to={To}, marketplace={Marketplace}")]
    private static partial void LogSuppliesCalculated(
        ILogger logger,
        DateOnly from,
        DateOnly to,
        string marketplace);

    [LoggerMessage(EventId = 2089, Level = LogLevel.Information,
        Message = "Prices dashboard calculated: from={From}, to={To}, marketplace={Marketplace}")]
    private static partial void LogPricesCalculated(
        ILogger logger,
        DateOnly from,
        DateOnly to,
        string marketplace);
}

internal sealed class DashboardLogCategory;

internal static class DashboardResponseMapper
{
    public static SummaryResponse ToResponse(SummaryMetricsResult result)
        => new(
            result.From,
            result.To,
            result.PreviousFrom,
            result.PreviousTo,
            result.Marketplace is { } marketplace
                ? SyncResponseMapper.ToApiValue(marketplace)
                : null,
            ToResponse(result.Current),
            ToResponse(result.Previous),
            result.ByMarketplace
                .Select(row => new MarketplaceMetricsResponse(
                    SyncResponseMapper.ToApiValue(row.Marketplace),
                    ToResponse(row.Metrics)))
                .ToList(),
            result.Series
                .Select(point => new DailyMetricsResponse(
                    point.Date,
                    point.GmvOrdered,
                    point.GmvBought,
                    point.Orders,
                    point.Buyouts,
                    point.Cancellations,
                    point.Returns,
                    point.UnitsOrdered,
                    point.UnitsBought,
                    point.Cogs,
                    point.GrossProfit,
                    point.GrossMarginPercent,
                    point.UnitsWithoutCost))
                .ToList(),
            result.BySku
                .Select(row => new SkuMetricsResponse(
                    row.ProductId,
                    SyncResponseMapper.ToApiValue(row.Marketplace),
                    row.VendorCode,
                    row.Title,
                    row.Category,
                    ToResponse(row.Metrics)))
                .ToList(),
            result.ByCategory
                .Select(row => new CategoryMetricsResponse(row.Category, ToResponse(row.Metrics)))
                .ToList(),
            MetricRegistry.Unavailable
                .Select(metric => new UnavailableMetricResponse(metric.Code, metric.Title, metric.Note))
                .ToList());

    public static PnlMetricsResponse ToResponse(PnlMetrics metrics)
        => new(
            metrics.GmvOrdered,
            metrics.GmvBought,
            metrics.Orders,
            metrics.Buyouts,
            metrics.Cancellations,
            metrics.Returns,
            metrics.UnitsOrdered,
            metrics.UnitsBought,
            metrics.AverageCheck,
            metrics.Cogs,
            metrics.GrossProfit,
            metrics.GrossMarginPercent,
            metrics.UnitsWithoutCost,
            metrics.CogsComplete);
}
