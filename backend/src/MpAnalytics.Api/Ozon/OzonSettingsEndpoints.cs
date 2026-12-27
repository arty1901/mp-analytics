using MpAnalytics.Contracts.Ozon;
using MpAnalytics.Core.Ozon;

namespace MpAnalytics.Api.Ozon;

public static partial class OzonSettingsEndpoints
{
    public static RouteGroupBuilder MapOzonSettingsEndpoints(this RouteGroupBuilder group)
    {
        var ozon = group.MapGroup("/settings/ozon").RequireAuthorization();

        ozon.MapGet("/credentials", GetCredentialsStatusAsync)
            .WithName("GetOzonCredentialsStatus")
            .WithTags("Settings");
        ozon.MapPut("/credentials", UpdateCredentialsAsync)
            .WithName("UpdateOzonCredentials")
            .WithTags("Settings");
        ozon.MapDelete("/credentials", DeleteCredentialsAsync)
            .WithName("DeleteOzonCredentials")
            .WithTags("Settings");

        return group;
    }

    private static async Task<IResult> GetCredentialsStatusAsync(
        OzonCredentialsService credentialsService,
        CancellationToken cancellationToken)
    {
        var status = await credentialsService.GetStatusAsync(cancellationToken);
        return Results.Ok(new OzonCredentialsStatusResponse(
            status.Configured,
            status.IsActive,
            status.HasPerformanceKey,
            status.UpdatedAt));
    }

    private static async Task<IResult> UpdateCredentialsAsync(
        OzonCredentialsRequest? request,
        OzonCredentialsService credentialsService,
        ILogger<OzonSettingsLogCategory> logger,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await credentialsService.SetCredentialsAsync(
                request?.ClientId,
                request?.ApiKey,
                request?.PerformanceApiKey,
                cancellationToken);
            switch (result.Status)
            {
                case OzonCredentialsUpdateStatus.Updated:
                    LogCredentialsUpdated(logger);
                    return Results.Ok(new OzonCredentialsStatusResponse(
                        Configured: true,
                        result.IsActive,
                        result.HasPerformanceKey,
                        result.UpdatedAt));
                case OzonCredentialsUpdateStatus.EmptyCredentials:
                    return Results.Problem(
                        statusCode: StatusCodes.Status400BadRequest,
                        title: "Не указаны Client-Id и Api-Key");
                default:
                    LogCredentialsRejected(logger);
                    return Results.Problem(
                        statusCode: StatusCodes.Status400BadRequest,
                        title: "Ключи Ozon отклонены");
            }
        }
        catch (OzonApiException exception)
        {
            LogValidationUnavailable(logger, exception.StatusCode);
            return Results.Problem(
                statusCode: StatusCodes.Status502BadGateway,
                title: "Ozon API недоступен");
        }
    }

    private static async Task<IResult> DeleteCredentialsAsync(
        OzonCredentialsService credentialsService,
        ILogger<OzonSettingsLogCategory> logger,
        CancellationToken cancellationToken)
    {
        await credentialsService.RemoveCredentialsAsync(cancellationToken);
        LogCredentialsRemoved(logger);
        return Results.NoContent();
    }

    [LoggerMessage(EventId = 2050, Level = LogLevel.Information,
        Message = "Ozon credentials updated")]
    private static partial void LogCredentialsUpdated(ILogger logger);

    [LoggerMessage(EventId = 2051, Level = LogLevel.Warning,
        Message = "Ozon credentials rejected by validation")]
    private static partial void LogCredentialsRejected(ILogger logger);

    [LoggerMessage(EventId = 2052, Level = LogLevel.Information,
        Message = "Ozon credentials removed")]
    private static partial void LogCredentialsRemoved(ILogger logger);

    [LoggerMessage(EventId = 2053, Level = LogLevel.Warning,
        Message = "Ozon credentials validation unavailable, status code: {StatusCode}")]
    private static partial void LogValidationUnavailable(ILogger logger, int? statusCode);
}

internal sealed class OzonSettingsLogCategory;
