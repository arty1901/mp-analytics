namespace MpAnalytics.Core.Sync;

public enum SyncRunStatus
{
    Running,
    Succeeded,
    Failed,
}

public enum SyncRunType
{
    Full,
    OrdersStocks,
}

public enum SyncTrigger
{
    Manual,
    Scheduled,
}
