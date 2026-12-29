using System.Security.Claims;
using Microsoft.Extensions.Options;
using MpAnalytics.Api.Audit;
using MpAnalytics.Contracts.Auth;
using MpAnalytics.Core.Audit;
using MpAnalytics.Core.Auth;
using MpAnalytics.Core.Workspaces;

namespace MpAnalytics.Api.Auth;

public sealed partial class AuthService(
    IOptions<TelegramOptions> telegramOptions,
    IOptions<DevOptions> devOptions,
    AllowlistService allowlistService,
    IAllowlistRepository allowlistRepository,
    JwtTokenService tokenService,
    WorkspaceService workspaceService,
    AuditLogger auditLogger,
    TimeProvider timeProvider,
    ILogger<AuthService> logger)
{
    public async Task<IResult> SignInWithTelegramAsync(
        TelegramAuthRequest? request,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.InitData))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Не указан initData");
        }

        var options = telegramOptions.Value;
        var validation = TelegramInitDataValidator.Validate(
            request.InitData,
            options.BotToken,
            options.InitDataMaxAge,
            timeProvider.GetUtcNow());

        if (!validation.IsValid || validation.User is null)
        {
            LogTelegramAuthRejected(logger, validation.Error);
            await auditLogger.RecordAsync(
                actorUserId: null,
                AuditActions.AuthTelegramRejected,
                httpContext,
                details: $"error={validation.Error}",
                cancellationToken: cancellationToken);
            return Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Не удалось проверить данные Telegram");
        }

        var decision = await allowlistService.AuthorizeAsync(validation.User, cancellationToken);
        if (!decision.IsAllowed || decision.User is null)
        {
            LogTelegramAuthDenied(logger, decision.DenyReason);
            await auditLogger.RecordAsync(
                actorUserId: null,
                AuditActions.AuthTelegramDenied,
                httpContext,
                details: $"reason={decision.DenyReason}",
                cancellationToken: cancellationToken);
            return Results.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "Доступ запрещён");
        }

        var issuedToken = tokenService.CreateToken(decision.User);
        await workspaceService.EnsurePersonalWorkspaceAsync(
            decision.User.Id,
            cancellationToken);
        LogTelegramAuthAllowed(logger, decision.User.Id);
        await auditLogger.RecordAsync(
            decision.User.Id,
            AuditActions.AuthTelegramSucceeded,
            httpContext,
            entityType: "allowed_user",
            entityId: decision.User.Id.ToString(),
            cancellationToken: cancellationToken);

        return Results.Ok(ToResponse(issuedToken, decision.User));
    }

    public async Task<IResult> SignInAsDevAsync(
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var username = TelegramUsername.Normalize(devOptions.Value.AllowlistUsername);
        if (username is null)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status500InternalServerError,
                title: "Dev-auth не настроен");
        }

        var allowedUser = await allowlistRepository.GetOrCreateAsync(
            username,
            timeProvider.GetUtcNow(),
            cancellationToken);
        var issuedToken = tokenService.CreateToken(allowedUser);
        await workspaceService.EnsurePersonalWorkspaceAsync(
            allowedUser.Id,
            cancellationToken);
        LogDevAuthIssued(logger, allowedUser.Id);
        await auditLogger.RecordAsync(
            allowedUser.Id,
            AuditActions.AuthDevSucceeded,
            httpContext,
            entityType: "allowed_user",
            entityId: allowedUser.Id.ToString(),
            cancellationToken: cancellationToken);

        return Results.Ok(ToResponse(issuedToken, allowedUser));
    }

    public async Task<IResult> SignOutAllAsync(
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var subject = principal.FindFirst(JwtClaimNames.Subject)?.Value;
        if (!Guid.TryParse(subject, out var userId) || userId == Guid.Empty)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Некорректный токен");
        }

        var revoked = await allowlistRepository.RevokeTokensAsync(
            userId,
            timeProvider.GetUtcNow(),
            cancellationToken);
        if (!revoked)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Некорректный токен");
        }

        LogTokensRevoked(logger, userId);
        await auditLogger.RecordAsync(
            userId,
            AuditActions.AuthTokensRevoked,
            httpContext,
            entityType: "allowed_user",
            entityId: userId.ToString(),
            cancellationToken: cancellationToken);
        return Results.NoContent();
    }

    private static AuthTokenResponse ToResponse(IssuedToken issuedToken, AllowedUser user)
        => new(
            issuedToken.AccessToken,
            issuedToken.ExpiresAt,
            new UserResponse(user.Id, user.Username, user.TelegramUserId));

    [LoggerMessage(EventId = 1001, Level = LogLevel.Warning,
        Message = "Telegram auth rejected: {validationError}")]
    private static partial void LogTelegramAuthRejected(
        ILogger logger,
        InitDataValidationError validationError);

    [LoggerMessage(EventId = 1002, Level = LogLevel.Warning,
        Message = "Telegram auth denied by allowlist: {denyReason}")]
    private static partial void LogTelegramAuthDenied(
        ILogger logger,
        AllowlistDenyReason? denyReason);

    [LoggerMessage(EventId = 1003, Level = LogLevel.Information,
        Message = "Telegram auth allowed for allowlist user {allowedUserId}")]
    private static partial void LogTelegramAuthAllowed(
        ILogger logger,
        Guid allowedUserId);

    [LoggerMessage(EventId = 1004, Level = LogLevel.Information,
        Message = "Dev auth issued a token for allowlist user {allowedUserId}")]
    private static partial void LogDevAuthIssued(
        ILogger logger,
        Guid allowedUserId);

    [LoggerMessage(EventId = 1005, Level = LogLevel.Information,
        Message = "All tokens revoked for allowlist user {allowedUserId}")]
    private static partial void LogTokensRevoked(
        ILogger logger,
        Guid allowedUserId);
}
