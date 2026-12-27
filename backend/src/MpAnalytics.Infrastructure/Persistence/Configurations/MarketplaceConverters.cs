using MpAnalytics.Core.Accounts;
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
            _ => throw new InvalidOperationException($"Unknown sync run type '{type}'."),
        };

    public static SyncRunType TypeFromDb(string value)
        => value switch
        {
            "full" => SyncRunType.Full,
            "orders_stocks" => SyncRunType.OrdersStocks,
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
