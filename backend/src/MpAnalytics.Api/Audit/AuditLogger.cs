using MpAnalytics.Core.Audit;

namespace MpAnalytics.Api.Audit;

public sealed class AuditLogger(IAuditLogRepository repository, TimeProvider timeProvider)
{
    public Task RecordAsync(
        Guid? actorUserId,
        string action,
        HttpContext httpContext,
        string? entityType = null,
        string? entityId = null,
        string? details = null,
        CancellationToken cancellationToken = default)
    {
        var entry = AuditLogEntry.Create(
            actorUserId,
            action,
            timeProvider.GetUtcNow(),
            entityType,
            entityId,
            details,
            httpContext.TraceIdentifier);
        return repository.AddAsync(entry, cancellationToken);
    }
}
