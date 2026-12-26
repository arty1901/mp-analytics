using System.Globalization;
using System.Security.Claims;
using MpAnalytics.Contracts.Auth;
using MpAnalytics.Core.Auth;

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

    private static IResult GetMe(ClaimsPrincipal principal)
    {
        var subject = principal.FindFirst(JwtClaimNames.Subject)?.Value;
        if (!Guid.TryParse(subject, out var userId))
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

        return Results.Ok(new UserResponse(userId, username, telegramUserId));
    }
}
