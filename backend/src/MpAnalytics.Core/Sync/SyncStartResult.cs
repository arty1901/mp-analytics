namespace MpAnalytics.Core.Sync;

public enum SyncStartStatus
{
    Started,
    NotConfigured,
    AlreadyRunning,
}

public sealed record SyncStartResult(
    SyncStartStatus Status,
    SyncRun? Run,
    SyncRun? ActiveRun);
