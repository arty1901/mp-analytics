using MpAnalytics.Core.Auth;
using MpAnalytics.Core.Workspaces;

namespace MpAnalytics.Api.Workspaces;

public sealed class WorkspaceContextMiddleware(RequestDelegate next)
{
    private const string ApiPrefix = "/api/v1";
    private const string AuthPrefix = "/api/v1/auth";
    private const string MePrefix = "/api/v1/me";
    private const string WorkspacesPrefix = "/api/v1/workspaces";

    public async Task InvokeAsync(
        HttpContext context,
        IWorkspaceRepository repository,
        IWorkspaceContext workspaceContext)
    {
        if (!ShouldResolveWorkspace(context.Request.Path))
        {
            await next(context);
            return;
        }

        if (context.User.Identity?.IsAuthenticated != true)
        {
            await next(context);
            return;
        }

        var subject = context.User.FindFirst(JwtClaimNames.Subject)?.Value;
        if (!Guid.TryParse(subject, out var userId) || userId == Guid.Empty)
        {
            await Results.Problem(
                    statusCode: StatusCodes.Status401Unauthorized,
                    title: "Некорректный токен")
                .ExecuteAsync(context);
            return;
        }

        var rawWorkspaceId = context.Request.Headers[WorkspaceHeaders.WorkspaceId].ToString();
        if (!Guid.TryParse(rawWorkspaceId, out var workspaceId) || workspaceId == Guid.Empty)
        {
            await WorkspaceProblems.WriteRequiredAsync(context);
            return;
        }

        var membership = await repository.FindMembershipAsync(
            workspaceId,
            userId,
            context.RequestAborted);
        if (membership is null)
        {
            await WorkspaceProblems.WriteNotFoundAsync(context);
            return;
        }

        var requirement = context.GetEndpoint()?.Metadata.GetMetadata<WorkspaceRoleRequirement>();
        if (requirement is not null && membership.Role < requirement.Role)
        {
            await WorkspaceProblems.WriteForbiddenAsync(context);
            return;
        }

        workspaceContext.Enter(workspaceId, membership.Role);
        await next(context);
    }

    private static bool ShouldResolveWorkspace(PathString path)
    {
        if (!path.StartsWithSegments(ApiPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return !path.StartsWithSegments(AuthPrefix, StringComparison.OrdinalIgnoreCase)
            && !path.StartsWithSegments(MePrefix, StringComparison.OrdinalIgnoreCase)
            && !path.StartsWithSegments(WorkspacesPrefix, StringComparison.OrdinalIgnoreCase);
    }
}
