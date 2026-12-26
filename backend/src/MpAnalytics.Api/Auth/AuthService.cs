using Microsoft.Extensions.Options;
using MpAnalytics.Contracts.Auth;
using MpAnalytics.Core.Auth;

namespace MpAnalytics.Api.Auth;

public sealed partial class AuthService(
    IOptions<TelegramOptions> telegramOptions,
    IOptions<DevOptions> devOptions,
    AllowlistService allowlistService,
    IAllowlistRepository allowlistRepository,
    JwtTokenService tokenService,
    TimeProvider timeProvider,
    ILogger<AuthService> logger)
{
    public async Task<IResult> SignInWithTelegramAsync(
        TelegramAuthRequest? request,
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
            return Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Не удалось проверить данные Telegram");
        }

        var decision = await allowlistService.AuthorizeAsync(validation.User, cancellationToken);
        if (!decision.IsAllowed || decision.User is null)
        {
            LogTelegramAuthDenied(logger, decision.DenyReason);
            return Results.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "Доступ запрещён");
        }

        var issuedToken = tokenService.CreateToken(decision.User);
        LogTelegramAuthAllowed(logger, decision.User.Id);

        return Results.Ok(ToResponse(issuedToken, decision.User));
    }

    public async Task<IResult> SignInAsDevAsync(CancellationToken cancellationToken)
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
        LogDevAuthIssued(logger, allowedUser.Id);

        return Results.Ok(ToResponse(issuedToken, allowedUser));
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
}
