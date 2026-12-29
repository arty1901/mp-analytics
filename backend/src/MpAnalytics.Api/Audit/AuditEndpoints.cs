using MpAnalytics.Api.Workspaces;
using MpAnalytics.Contracts.Audit;
using MpAnalytics.Core.Audit;
using MpAnalytics.Core.Workspaces;

namespace MpAnalytics.Api.Audit;

public static class AuditEndpoints
{
    private const int DefaultLimit = 50;
    private const int MaxLimit = 200;

    public static RouteGroupBuilder MapAuditEndpoints(this RouteGroupBuilder group)
    {
        var audit = group.MapGroup("/audit").RequireAuthorization();

        audit.MapGet("/", ListAuditAsync)
            .RequireWorkspaceRole(WorkspaceRole.Admin)
            .WithName("ListAuditLog")
            .WithTags("Audit");

        return group;
    }

    private static async Task<IResult> ListAuditAsync(
        int? limit,
        IAuditLogRepository repository,
        CancellationToken cancellationToken)
    {
        var resolvedLimit = limit ?? DefaultLimit;
        if (resolvedLimit is < 1 or > MaxLimit)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Некорректный лимит",
                detail: $"Лимит должен быть от 1 до {MaxLimit}.");
        }

        var entries = await repository.ListRecentAsync(resolvedLimit, cancellationToken);
        return Results.Ok(entries.Select(ToResponse).ToList());
    }

    private static AuditLogEntryResponse ToResponse(AuditLogEntry entry)
        => new(
            entry.Id,
            entry.ActorUserId,
            entry.Action,
            entry.EntityType,
            entry.EntityId,
            entry.Details,
            entry.CorrelationId,
            entry.OccurredAt);
}
