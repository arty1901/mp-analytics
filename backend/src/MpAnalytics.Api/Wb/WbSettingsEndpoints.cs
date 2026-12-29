using System.Security.Claims;
using MpAnalytics.Api.Audit;
using MpAnalytics.Api.Workspaces;
using MpAnalytics.Contracts.Wb;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Audit;
using MpAnalytics.Core.Auth;
using MpAnalytics.Core.Wb;
using MpAnalytics.Core.Workspaces;

namespace MpAnalytics.Api.Wb;

public static partial class WbSettingsEndpoints
{
    public static RouteGroupBuilder MapWbSettingsEndpoints(this RouteGroupBuilder group)
    {
        var wb = group.MapGroup("/settings/wb").RequireAuthorization();

        wb.MapGet("/token", GetTokenStatusAsync)
            .WithName("GetWbTokenStatus")
            .WithTags("Settings");
        wb.MapPut("/token", UpdateTokenAsync)
            .RequireWorkspaceRole(WorkspaceRole.Admin)
            .WithName("UpdateWbToken")
            .WithTags("Settings");
        wb.MapDelete("/token", DeleteTokenAsync)
            .RequireWorkspaceRole(WorkspaceRole.Admin)
            .WithName("DeleteWbToken")
            .WithTags("Settings");

        return group;
    }

    private static async Task<IResult> GetTokenStatusAsync(
        WbTokenService tokenService,
        CancellationToken cancellationToken)
    {
        var status = await tokenService.GetStatusAsync(cancellationToken);
        return Results.Ok(new WbTokenStatusResponse(
            status.Configured,
            status.IsActive,
            status.UpdatedAt));
    }

    private static async Task<IResult> UpdateTokenAsync(
        WbTokenRequest? request,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        WbTokenService tokenService,
        AuditLogger auditLogger,
        ILogger<WbSettingsLogCategory> logger,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await tokenService.SetTokenAsync(
                request?.Token,
                GetActorUserId(principal),
                cancellationToken);
            switch (result.Status)
            {
                case WbTokenUpdateStatus.Updated:
                    LogTokenUpdated(logger);
                    await auditLogger.RecordAsync(
                        GetActorUserId(principal),
                        AuditActions.WbTokenUpdated,
                        httpContext,
                        entityType: "marketplace",
                        entityId: "wb",
                        cancellationToken: cancellationToken);
                    return Results.Ok(new WbTokenStatusResponse(
                        Configured: true,
                        result.IsActive,
                        result.UpdatedAt));
                case WbTokenUpdateStatus.EmptyToken:
                    return Results.Problem(
                        statusCode: StatusCodes.Status400BadRequest,
                        title: "Не указан токен");
                default:
                    LogTokenRejected(logger);
                    return Results.Problem(
                        statusCode: StatusCodes.Status400BadRequest,
                        title: "Токен Wildberries отклонён");
            }
        }
        catch (WbApiException exception)
        {
            LogTokenValidationUnavailable(logger, exception.StatusCode);
            return Results.Problem(
                statusCode: StatusCodes.Status502BadGateway,
                title: "Wildberries API недоступен");
        }
    }

    private static async Task<IResult> DeleteTokenAsync(
        ClaimsPrincipal principal,
        HttpContext httpContext,
        WbTokenService tokenService,
        AuditLogger auditLogger,
        ILogger<WbSettingsLogCategory> logger,
        CancellationToken cancellationToken)
    {
        await tokenService.RemoveTokenAsync(cancellationToken);
        LogTokenRemoved(logger);
        await auditLogger.RecordAsync(
            GetActorUserId(principal),
            AuditActions.WbTokenRemoved,
            httpContext,
            entityType: "marketplace",
            entityId: "wb",
            cancellationToken: cancellationToken);
        return Results.NoContent();
    }

    private static Guid? GetActorUserId(ClaimsPrincipal principal)
    {
        var subject = principal.FindFirst(JwtClaimNames.Subject)?.Value;
        return Guid.TryParse(subject, out var userId) && userId != Guid.Empty ? userId : null;
    }

    [LoggerMessage(EventId = 2001, Level = LogLevel.Information,
        Message = "WB token updated")]
    private static partial void LogTokenUpdated(ILogger logger);

    [LoggerMessage(EventId = 2002, Level = LogLevel.Warning,
        Message = "WB token rejected by validation")]
    private static partial void LogTokenRejected(ILogger logger);

    [LoggerMessage(EventId = 2003, Level = LogLevel.Information,
        Message = "WB token removed")]
    private static partial void LogTokenRemoved(ILogger logger);

    [LoggerMessage(EventId = 2004, Level = LogLevel.Warning,
        Message = "WB token validation unavailable, status code: {StatusCode}")]
    private static partial void LogTokenValidationUnavailable(ILogger logger, int? statusCode);
}

internal sealed class WbSettingsLogCategory;
