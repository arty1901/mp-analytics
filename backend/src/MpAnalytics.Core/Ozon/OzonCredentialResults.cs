namespace MpAnalytics.Core.Ozon;

public enum OzonCredentialsUpdateStatus
{
    Updated,
    EmptyCredentials,
    Rejected,
}

public sealed record OzonCredentialsUpdateResult(
    OzonCredentialsUpdateStatus Status,
    DateTimeOffset? UpdatedAt,
    bool IsActive,
    bool HasPerformanceKey);

public sealed record OzonAccountStatus(
    bool Configured,
    bool IsActive,
    bool HasPerformanceKey,
    DateTimeOffset? UpdatedAt);
