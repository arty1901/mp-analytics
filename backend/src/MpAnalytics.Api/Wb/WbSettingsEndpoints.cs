using MpAnalytics.Contracts.Wb;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Wb;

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
            .WithName("UpdateWbToken")
            .WithTags("Settings");
        wb.MapDelete("/token", DeleteTokenAsync)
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
        WbTokenService tokenService,
        ILogger<WbSettingsLogCategory> logger,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await tokenService.SetTokenAsync(request?.Token, cancellationToken);
            switch (result.Status)
            {
                case WbTokenUpdateStatus.Updated:
                    LogTokenUpdated(logger);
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
        WbTokenService tokenService,
        ILogger<WbSettingsLogCategory> logger,
        CancellationToken cancellationToken)
    {
        await tokenService.RemoveTokenAsync(cancellationToken);
        LogTokenRemoved(logger);
        return Results.NoContent();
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
