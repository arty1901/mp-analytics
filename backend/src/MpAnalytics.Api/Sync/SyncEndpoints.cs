using MpAnalytics.Contracts.Sync;
using MpAnalytics.Core.Sync;

namespace MpAnalytics.Api.Sync;

public static partial class SyncEndpoints
{
    public static RouteGroupBuilder MapSyncEndpoints(this RouteGroupBuilder group)
    {
        var sync = group.MapGroup("/sync").RequireAuthorization();

        sync.MapPost("/", StartSyncAsync)
            .WithName("StartSync")
            .WithTags("Sync");
        sync.MapGet("/status", GetStatusAsync)
            .WithName("GetSyncStatus")
            .WithTags("Sync");

        return group;
    }

    private static async Task<IResult> StartSyncAsync(
        SyncRequest? request,
        IWbSyncRunner syncRunner,
        SyncRunDispatcher queue,
        ILogger<SyncLogCategory> logger,
        CancellationToken cancellationToken)
    {
        if (!SyncResponseMapper.TryParseType(request?.Type, out var type))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Неизвестный тип синхронизации");
        }

        var startResult = await syncRunner.StartAsync(type, SyncTrigger.Manual, cancellationToken);
        switch (startResult.Status)
        {
            case SyncStartStatus.NotConfigured:
                return Results.Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    title: "Wildberries не настроен");
            case SyncStartStatus.AlreadyRunning:
                var extensions = new Dictionary<string, object?>(StringComparer.Ordinal);
                if (startResult.ActiveRun is not null)
                {
                    extensions["runId"] = startResult.ActiveRun.Id;
                }

                return Results.Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    title: "Синхронизация уже выполняется",
                    extensions: extensions);
            default:
                var run = startResult.Run!;
                if (!queue.TryEnqueue(run.Id))
                {
                    LogQueueUnavailable(logger, run.Id);
                    return Results.Problem(
                        statusCode: StatusCodes.Status503ServiceUnavailable,
                        title: "Очередь синхронизации недоступна");
                }

                LogSyncQueued(logger, run.Id, run.Type);
                return Results.Accepted(
                    "/api/v1/sync/status",
                    new SyncStartResponse(
                        run.Id,
                        SyncResponseMapper.ToApiValue(run.Type),
                        SyncResponseMapper.ToApiValue(run.Status),
                        run.StartedAt));
        }
    }

    private static async Task<IResult> GetStatusAsync(
        ISyncStatusService statusService,
        CancellationToken cancellationToken)
    {
        var status = await statusService.GetAsync(cancellationToken);
        var response = new SyncStatusResponse(
            status.Account is null
                ? null
                : new SyncAccountResponse(
                    status.Account.Id,
                    SyncResponseMapper.ToApiValue(status.Account.Marketplace),
                    status.Account.IsActive,
                    status.Account.HasCredentials),
            status.ActiveRun is null ? null : SyncResponseMapper.ToResponse(status.ActiveRun),
            status.LatestRun is null ? null : SyncResponseMapper.ToResponse(status.LatestRun),
            status.LastSuccessfulFull is null ? null : SyncResponseMapper.ToResponse(status.LastSuccessfulFull),
            status.LastSuccessfulOrdersStocks is null
                ? null
                : SyncResponseMapper.ToResponse(status.LastSuccessfulOrdersStocks),
            status.RecentRuns.Select(SyncResponseMapper.ToResponse).ToList(),
            new SyncFreshnessResponse(
                status.Freshness.ProductsUpdatedAt,
                status.Freshness.PricesCapturedAt,
                status.Freshness.StocksCapturedAt,
                status.Freshness.OrdersSyncedAt,
                status.Freshness.SalesSyncedAt));

        return Results.Ok(response);
    }

    [LoggerMessage(EventId = 2021, Level = LogLevel.Information,
        Message = "WB sync run {RunId} queued: type={SyncType}")]
    private static partial void LogSyncQueued(ILogger logger, Guid runId, SyncRunType syncType);

    [LoggerMessage(EventId = 2022, Level = LogLevel.Error,
        Message = "Failed to queue WB sync run {RunId}")]
    private static partial void LogQueueUnavailable(ILogger logger, Guid runId);
}

internal sealed class SyncLogCategory;
