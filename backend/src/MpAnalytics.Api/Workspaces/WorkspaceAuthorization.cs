using MpAnalytics.Core.Workspaces;

namespace MpAnalytics.Api.Workspaces;

public sealed record WorkspaceRoleRequirement(WorkspaceRole Role);

public static class WorkspaceEndpointConventions
{
    public static TBuilder RequireWorkspaceRole<TBuilder>(this TBuilder builder, WorkspaceRole role)
        where TBuilder : IEndpointConventionBuilder
    {
        builder.WithMetadata(new WorkspaceRoleRequirement(role));
        return builder;
    }
}

public static class WorkspaceProblems
{
    public static Task WriteRequiredAsync(HttpContext context)
        => WriteAsync(
            context,
            StatusCodes.Status400BadRequest,
            "Не указано рабочее пространство",
            "workspace_required");

    public static Task WriteNotFoundAsync(HttpContext context)
        => WriteAsync(
            context,
            StatusCodes.Status404NotFound,
            "Рабочее пространство не найдено",
            "workspace_not_found");

    public static Task WriteForbiddenAsync(HttpContext context)
        => WriteAsync(
            context,
            StatusCodes.Status403Forbidden,
            "Недостаточно прав",
            "workspace_forbidden");

    private static Task WriteAsync(
        HttpContext context,
        int statusCode,
        string title,
        string code)
        => Results.Problem(
                statusCode: statusCode,
                title: title,
                extensions: new Dictionary<string, object?>
                {
                    ["code"] = code,
                })
            .ExecuteAsync(context);
}
