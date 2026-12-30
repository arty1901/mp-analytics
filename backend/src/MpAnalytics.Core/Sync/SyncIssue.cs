namespace MpAnalytics.Core.Sync;

public sealed record SyncIssue(
    string BlockKey,
    string BlockTitle,
    string Severity,
    string Message);
