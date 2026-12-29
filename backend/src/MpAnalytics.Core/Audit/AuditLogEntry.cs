namespace MpAnalytics.Core.Audit;

public sealed class AuditLogEntry
{
    public const int ActionMaxLength = 64;
    public const int EntityTypeMaxLength = 64;
    public const int EntityIdMaxLength = 128;
    public const int DetailsMaxLength = 512;
    public const int CorrelationIdMaxLength = 64;
    public const int WorkspaceNameMaxLength = 128;

    private AuditLogEntry()
    {
        Action = string.Empty;
    }

    private AuditLogEntry(
        Guid id,
        Guid? actorUserId,
        string action,
        string? entityType,
        string? entityId,
        string? details,
        string? correlationId,
        DateTimeOffset occurredAt,
        Guid? workspaceId,
        string? workspaceName)
    {
        Id = id;
        ActorUserId = actorUserId;
        Action = action;
        EntityType = entityType;
        EntityId = entityId;
        Details = details;
        CorrelationId = correlationId;
        OccurredAt = occurredAt;
        WorkspaceId = workspaceId;
        WorkspaceName = workspaceName;
    }

    public Guid Id { get; private set; }

    public Guid? WorkspaceId { get; private set; }

    public string? WorkspaceName { get; private set; }

    public Guid? ActorUserId { get; private set; }

    public string Action { get; private set; }

    public string? EntityType { get; private set; }

    public string? EntityId { get; private set; }

    public string? Details { get; private set; }

    public string? CorrelationId { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    public static AuditLogEntry Create(
        Guid? actorUserId,
        string action,
        DateTimeOffset occurredAt,
        string? entityType = null,
        string? entityId = null,
        string? details = null,
        string? correlationId = null,
        Guid? workspaceId = null,
        string? workspaceName = null)
    {
        var normalizedAction = NormalizeRequired(action, ActionMaxLength, nameof(action));
        return new AuditLogEntry(
            Guid.CreateVersion7(),
            actorUserId == Guid.Empty ? null : actorUserId,
            normalizedAction,
            NormalizeOptional(entityType, EntityTypeMaxLength, nameof(entityType)),
            NormalizeOptional(entityId, EntityIdMaxLength, nameof(entityId)),
            NormalizeOptional(details, DetailsMaxLength, nameof(details)),
            NormalizeOptional(correlationId, CorrelationIdMaxLength, nameof(correlationId)),
            occurredAt.ToUniversalTime(),
            workspaceId == Guid.Empty ? null : workspaceId,
            NormalizeOptional(workspaceName, WorkspaceNameMaxLength, nameof(workspaceName)));
    }

    private static string NormalizeRequired(string? value, int maxLength, string parameterName)
    {
        var normalized = value?.Trim();
        if (string.IsNullOrEmpty(normalized))
        {
            throw new ArgumentException("Value must not be empty.", parameterName);
        }

        if (normalized.Length > maxLength)
        {
            throw new ArgumentException(
                $"Value must not exceed {maxLength} characters.",
                parameterName);
        }

        return normalized;
    }

    private static string? NormalizeOptional(string? value, int maxLength, string parameterName)
    {
        var normalized = value?.Trim();
        if (string.IsNullOrEmpty(normalized))
        {
            return null;
        }

        if (normalized.Length > maxLength)
        {
            throw new ArgumentException(
                $"Value must not exceed {maxLength} characters.",
                parameterName);
        }

        return normalized;
    }
}
