namespace MpAnalytics.Core.Accounts;

public enum WbTokenUpdateStatus
{
    Updated,
    EmptyToken,
    Rejected,
}

public sealed record WbTokenUpdateResult(
    WbTokenUpdateStatus Status,
    DateTimeOffset? UpdatedAt,
    bool IsActive);

public sealed record WbAccountStatus(
    bool Configured,
    bool IsActive,
    DateTimeOffset? UpdatedAt);
