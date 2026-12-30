using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Catalog;
using MpAnalytics.Core.Reports;
using MpAnalytics.Core.Sync;

namespace MpAnalytics.Infrastructure.Persistence.Configurations;

internal static class MarketplaceConverters
{
    public static string ToDb(Marketplace marketplace)
        => marketplace switch
        {
            Marketplace.Wb => "wb",
            Marketplace.Ozon => "ozon",
            _ => throw new InvalidOperationException($"Unknown marketplace '{marketplace}'."),
        };

    public static Marketplace FromDb(string value)
        => value switch
        {
            "wb" => Marketplace.Wb,
            "ozon" => Marketplace.Ozon,
            _ => throw new InvalidOperationException($"Unknown marketplace '{value}'."),
        };
}

internal static class SyncRunConverters
{
    public static string ToDb(SyncRunStatus status)
        => status switch
        {
            SyncRunStatus.Running => "running",
            SyncRunStatus.Succeeded => "succeeded",
            SyncRunStatus.Failed => "failed",
            _ => throw new InvalidOperationException($"Unknown sync run status '{status}'."),
        };

    public static SyncRunStatus StatusFromDb(string value)
        => value switch
        {
            "running" => SyncRunStatus.Running,
            "succeeded" => SyncRunStatus.Succeeded,
            "failed" => SyncRunStatus.Failed,
            _ => throw new InvalidOperationException($"Unknown sync run status '{value}'."),
        };

    public static string ToDb(SyncRunType type)
        => type switch
        {
            SyncRunType.Full => "full",
            SyncRunType.OrdersStocks => "orders_stocks",
            SyncRunType.Selected => "selected",
            _ => throw new InvalidOperationException($"Unknown sync run type '{type}'."),
        };

    public static SyncRunType TypeFromDb(string value)
        => value switch
        {
            "full" => SyncRunType.Full,
            "orders_stocks" => SyncRunType.OrdersStocks,
            "selected" => SyncRunType.Selected,
            _ => throw new InvalidOperationException($"Unknown sync run type '{value}'."),
        };

    public static string ToDb(SyncTrigger trigger)
        => trigger switch
        {
            SyncTrigger.Manual => "manual",
            SyncTrigger.Scheduled => "scheduled",
            _ => throw new InvalidOperationException($"Unknown sync trigger '{trigger}'."),
        };

    public static SyncTrigger TriggerFromDb(string value)
        => value switch
        {
            "manual" => SyncTrigger.Manual,
            "scheduled" => SyncTrigger.Scheduled,
            _ => throw new InvalidOperationException($"Unknown sync trigger '{value}'."),
        };
}

internal static class ReportConverters
{
    public static string? MarketplaceToDb(Marketplace? marketplace)
        => marketplace is { } value ? MarketplaceConverters.ToDb(value) : null;

    public static Marketplace? MarketplaceFromDb(string? value)
        => value is null ? null : MarketplaceConverters.FromDb(value);

    public static string StatusToDb(ReportStatus status)
        => status switch
        {
            ReportStatus.Queued => "queued",
            ReportStatus.Running => "running",
            ReportStatus.Succeeded => "succeeded",
            ReportStatus.Failed => "failed",
            ReportStatus.Expired => "expired",
            _ => throw new InvalidOperationException($"Unknown report status '{status}'."),
        };

    public static ReportStatus StatusFromDb(string value)
        => value switch
        {
            "queued" => ReportStatus.Queued,
            "running" => ReportStatus.Running,
            "succeeded" => ReportStatus.Succeeded,
            "failed" => ReportStatus.Failed,
            "expired" => ReportStatus.Expired,
            _ => throw new InvalidOperationException($"Unknown report status '{value}'."),
        };
}

internal static class CatalogConverters
{
    public static string ToDb(ProductLinkStatus status)
        => status switch
        {
            ProductLinkStatus.Suggested => "suggested",
            ProductLinkStatus.Confirmed => "confirmed",
            ProductLinkStatus.Unlinked => "unlinked",
            _ => throw new InvalidOperationException($"Unknown product link status '{status}'."),
        };

    public static ProductLinkStatus StatusFromDb(string value)
        => value switch
        {
            "suggested" => ProductLinkStatus.Suggested,
            "confirmed" => ProductLinkStatus.Confirmed,
            "unlinked" => ProductLinkStatus.Unlinked,
            _ => throw new InvalidOperationException($"Unknown product link status '{value}'."),
        };

    public static string ToDb(ProductLinkMatchRule rule)
        => rule switch
        {
            ProductLinkMatchRule.VendorCode => "vendor_code",
            ProductLinkMatchRule.Barcode => "barcode",
            ProductLinkMatchRule.Manual => "manual",
            _ => throw new InvalidOperationException($"Unknown product link match rule '{rule}'."),
        };

    public static ProductLinkMatchRule RuleFromDb(string value)
        => value switch
        {
            "vendor_code" => ProductLinkMatchRule.VendorCode,
            "barcode" => ProductLinkMatchRule.Barcode,
            "manual" => ProductLinkMatchRule.Manual,
            _ => throw new InvalidOperationException($"Unknown product link match rule '{value}'."),
        };

    public static string ToDb(ProductLinkHistoryAction action)
        => action switch
        {
            ProductLinkHistoryAction.Suggested => "suggested",
            ProductLinkHistoryAction.Confirmed => "confirmed",
            ProductLinkHistoryAction.Unlinked => "unlinked",
            ProductLinkHistoryAction.ManualLinked => "manual_linked",
            _ => throw new InvalidOperationException($"Unknown product link history action '{action}'."),
        };

    public static ProductLinkHistoryAction ActionFromDb(string value)
        => value switch
        {
            "suggested" => ProductLinkHistoryAction.Suggested,
            "confirmed" => ProductLinkHistoryAction.Confirmed,
            "unlinked" => ProductLinkHistoryAction.Unlinked,
            "manual_linked" => ProductLinkHistoryAction.ManualLinked,
            _ => throw new InvalidOperationException($"Unknown product link history action '{value}'."),
        };
}
