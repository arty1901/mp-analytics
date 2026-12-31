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
    Selected,
}

public enum SyncTrigger
{
    Manual,
    Scheduled,
}
