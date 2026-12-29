using System.Security.Claims;
using MpAnalytics.Api.Startup;
using MpAnalytics.Contracts.Auth;

namespace MpAnalytics.Api.Auth;

public static class AuthEndpoints
{
    public static RouteGroupBuilder MapAuthEndpoints(
        this RouteGroupBuilder group,
        bool includeDevEndpoint)
    {
        group.MapPost("/auth/telegram", SignInWithTelegramAsync)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitingPolicies.Auth)
            .WithName("TelegramAuth")
            .WithTags("Auth");

        group.MapPost("/auth/logout-all", SignOutAllAsync)
            .RequireAuthorization()
            .WithName("LogoutAll")
            .WithTags("Auth");

        if (includeDevEndpoint)
        {
            group.MapPost("/auth/dev", SignInAsDevAsync)
                .AllowAnonymous()
                .WithName("DevAuth")
                .WithTags("Auth");
        }

        return group;
    }

    private static Task<IResult> SignInWithTelegramAsync(
        TelegramAuthRequest? request,
        HttpContext httpContext,
        AuthService authService,
        CancellationToken cancellationToken)
        => authService.SignInWithTelegramAsync(request, httpContext, cancellationToken);

    private static Task<IResult> SignInAsDevAsync(
        HttpContext httpContext,
        AuthService authService,
        CancellationToken cancellationToken)
        => authService.SignInAsDevAsync(httpContext, cancellationToken);

    private static Task<IResult> SignOutAllAsync(
        ClaimsPrincipal principal,
        HttpContext httpContext,
        AuthService authService,
        CancellationToken cancellationToken)
        => authService.SignOutAllAsync(principal, httpContext, cancellationToken);
}
