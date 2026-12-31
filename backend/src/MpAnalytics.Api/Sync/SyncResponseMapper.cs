using MpAnalytics.Contracts.Sync;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Sync;

namespace MpAnalytics.Api.Sync;

internal static class SyncResponseMapper
{
    public static bool TryParseType(string? value, out SyncRunType type)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case null or "" or "full":
                type = SyncRunType.Full;
                return true;
            case "orders_stocks" or "orders-stocks" or "ordersstocks":
                type = SyncRunType.OrdersStocks;
                return true;
            case "selected":
                type = SyncRunType.Selected;
                return true;
            default:
                type = default;
                return false;
        }
    }

    public static bool TryParseMarketplace(string? value, out Marketplace marketplace)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case null or "" or "wb":
                marketplace = Marketplace.Wb;
                return true;
            case "ozon":
                marketplace = Marketplace.Ozon;
                return true;
            default:
                marketplace = default;
                return false;
        }
    }

    public static string ToApiValue(SyncRunType type)
        => type switch
        {
            SyncRunType.Full => "full",
            SyncRunType.OrdersStocks => "orders_stocks",
            SyncRunType.Selected => "selected",
            _ => throw new InvalidOperationException($"Unknown sync run type '{type}'."),
        };

    public static string ToApiValue(SyncTrigger trigger)
        => trigger switch
        {
            SyncTrigger.Manual => "manual",
            SyncTrigger.Scheduled => "scheduled",
            _ => throw new InvalidOperationException($"Unknown sync trigger '{trigger}'."),
        };

    public static string ToApiValue(SyncRunStatus status)
        => status switch
        {
            SyncRunStatus.Running => "running",
            SyncRunStatus.Succeeded => "succeeded",
            SyncRunStatus.Failed => "failed",
            _ => throw new InvalidOperationException($"Unknown sync run status '{status}'."),
        };

    public static string ToApiValue(Marketplace marketplace)
        => marketplace switch
        {
            Marketplace.Wb => "wb",
            Marketplace.Ozon => "ozon",
            _ => throw new InvalidOperationException($"Unknown marketplace '{marketplace}'."),
        };

    public static SyncRunResponse ToResponse(SyncRun run)
        => new(
            run.Id,
            ToApiValue(run.Type),
            ToApiValue(run.Trigger),
            ToApiValue(run.Status),
            run.StartedAt,
            run.FinishedAt,
            run.FinishedAt is { } finishedAt
                ? (long)(finishedAt - run.StartedAt).TotalMilliseconds
                : null,
            run.ErrorMessage,
            new SyncCountsResponse(
                run.ProductsSynced,
                run.PricesSynced,
                run.StocksSynced,
                run.OrdersSynced,
                run.SalesSynced,
                run.AdsSynced,
                run.FunnelSynced,
                run.ReviewsSynced,
                run.QuestionsSynced,
                run.SearchQueriesSynced,
                run.FinanceOperationsSynced,
                run.SuppliesSynced,
                run.CompetitorPricesSynced),
            run.Blocks.Length > 0 ? run.Blocks : null,
            run.Issues
                .Select(issue => new SyncIssueResponse(
                    issue.BlockKey,
                    issue.BlockTitle,
                    issue.Severity,
                    issue.Message))
                .ToList());

    public static SyncBlockResponse ToResponse(SyncBlockStatus status)
        => new(
            status.Definition.Key,
            status.Definition.Section,
            status.Definition.Title,
            status.Available,
            status.UnavailableReason,
            status.Definition.Requirements
                .Select(requirement => new SyncRequirementResponse(
                    requirement.Kind,
                    requirement.Title,
                    requirement.Description))
                .ToList(),
            status.Definition.Restrictions
                .Select(restriction => new SyncRestrictionResponse(
                    restriction.Kind,
                    restriction.Title,
                    restriction.Description))
                .ToList(),
            status.FreshnessAt);
}
