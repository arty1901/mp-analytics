namespace MpAnalytics.Core.Sync;

public enum SyncStartStatus
{
    Started,
    NotConfigured,
    AlreadyRunning,
    InvalidBlocks,
}

public sealed record SyncStartResult(
    SyncStartStatus Status,
    SyncRun? Run,
    SyncRun? ActiveRun,
    string? ErrorMessage = null);
