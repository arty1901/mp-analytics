namespace MpAnalytics.Contracts.Audit;

public sealed record AuditLogEntryResponse(
    Guid Id,
    Guid? ActorUserId,
    string Action,
    string? EntityType,
    string? EntityId,
    string? Details,
    string? CorrelationId,
    DateTimeOffset OccurredAt);
