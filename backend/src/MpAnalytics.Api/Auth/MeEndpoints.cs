using System.Globalization;
using System.Security.Claims;
using MpAnalytics.Contracts.Workspaces;
using MpAnalytics.Core.Auth;
using MpAnalytics.Core.Workspaces;

namespace MpAnalytics.Api.Auth;

public static class MeEndpoints
{
    public static RouteGroupBuilder MapMeEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet("/me", GetMe)
            .RequireAuthorization()
            .WithName("GetMe")
            .WithTags("Auth");

        return group;
    }

    private static async Task<IResult> GetMe(
        ClaimsPrincipal principal,
        WorkspaceService workspaceService,
        CancellationToken cancellationToken)
    {
        var subject = principal.FindFirst(JwtClaimNames.Subject)?.Value;
        if (!Guid.TryParse(subject, out var userId) || userId == Guid.Empty)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Некорректный токен");
        }

        var username = principal.FindFirst(JwtClaimNames.Name)?.Value ?? string.Empty;
        long? telegramUserId = null;
        var telegramUserIdValue = principal.FindFirst(JwtClaimNames.TelegramUserId)?.Value;
        if (long.TryParse(
                telegramUserIdValue,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var parsedTelegramUserId))
        {
            telegramUserId = parsedTelegramUserId;
        }

        await workspaceService.EnsurePersonalWorkspaceAsync(userId, cancellationToken);
        var memberships = await workspaceService.ListMembershipsAsync(userId, cancellationToken);
        return Results.Ok(new MeResponse(
            userId,
            username,
            telegramUserId,
            memberships
                .Select(membership => new WorkspaceMembershipResponse(
                    membership.WorkspaceId,
                    membership.WorkspaceName,
                    WorkspaceRoles.ToDbString(membership.Role)))
                .ToList()));
    }
}
