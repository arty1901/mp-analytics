using MpAnalytics.Api.Sync;
using MpAnalytics.Contracts.Dashboard;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Metrics;

namespace MpAnalytics.Api.Dashboard;

public static partial class DashboardEndpoints
{
    public static RouteGroupBuilder MapDashboardEndpoints(this RouteGroupBuilder group)
    {
        var dashboard = group.MapGroup("/dashboard").RequireAuthorization();

        dashboard.MapGet("/summary", GetSummaryAsync)
            .WithName("GetDashboardSummary")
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
        Marketplace? marketplaceFilter = null;
        if (!string.IsNullOrWhiteSpace(marketplace))
        {
            if (!SyncResponseMapper.TryParseMarketplace(marketplace, out var parsedMarketplace))
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Неизвестный маркетплейс");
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
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Некорректная дата");
        }

        DateOnly fromDate;
        if (string.IsNullOrWhiteSpace(from))
        {
            fromDate = toDate.AddDays(-(MetricsLimits.DefaultPeriodDays - 1));
        }
        else if (!MetricsValidation.TryParseDate(from, out fromDate))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Некорректная дата");
        }

        var periodError = MetricsValidation.ValidatePeriod(fromDate, toDate);
        if (periodError is not null)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: periodError);
        }

        var result = await metricsService.GetSummaryAsync(
            new MetricsQuery(fromDate, toDate, marketplaceFilter),
            cancellationToken);
        var marketplaceValue = marketplaceFilter is { } filter
            ? SyncResponseMapper.ToApiValue(filter)
            : "all";
        LogSummaryCalculated(logger, fromDate, toDate, marketplaceValue);
        return Results.Ok(DashboardResponseMapper.ToResponse(result));
    }

    [LoggerMessage(EventId = 2080, Level = LogLevel.Information,
        Message = "Summary calculated: from={From}, to={To}, marketplace={Marketplace}")]
    private static partial void LogSummaryCalculated(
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
