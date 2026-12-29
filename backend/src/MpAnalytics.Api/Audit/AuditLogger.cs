using MpAnalytics.Core.Audit;
using MpAnalytics.Core.Workspaces;

namespace MpAnalytics.Api.Audit;

public sealed class AuditLogger(
    IAuditLogRepository repository,
    IWorkspaceContext workspaceContext,
    IWorkspaceRepository workspaceRepository,
    TimeProvider timeProvider)
{
    public async Task RecordAsync(
        Guid? actorUserId,
        string action,
        HttpContext httpContext,
        string? entityType = null,
        string? entityId = null,
        string? details = null,
        Guid? workspaceId = null,
        string? workspaceName = null,
        CancellationToken cancellationToken = default)
    {
        var effectiveWorkspaceId = workspaceId
            ?? (workspaceContext.IsScoped ? workspaceContext.WorkspaceId : null);
        var effectiveWorkspaceName = workspaceName;
        if (effectiveWorkspaceId is { } id && string.IsNullOrWhiteSpace(effectiveWorkspaceName))
        {
            var workspace = await workspaceRepository.FindActiveByIdAsync(id, cancellationToken);
            effectiveWorkspaceName = workspace?.Name;
        }

        var entry = AuditLogEntry.Create(
            actorUserId,
            action,
            timeProvider.GetUtcNow(),
            entityType,
            entityId,
            details,
            httpContext.TraceIdentifier,
            effectiveWorkspaceId,
            effectiveWorkspaceName);
        await repository.AddAsync(entry, cancellationToken);
    }
}
