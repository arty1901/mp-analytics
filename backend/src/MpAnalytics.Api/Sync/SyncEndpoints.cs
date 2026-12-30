using MpAnalytics.Api.Workspaces;
using MpAnalytics.Contracts.Sync;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Sync;
using MpAnalytics.Core.Workspaces;

namespace MpAnalytics.Api.Sync;

public static partial class SyncEndpoints
{
    public static RouteGroupBuilder MapSyncEndpoints(this RouteGroupBuilder group)
    {
        var sync = group.MapGroup("/sync").RequireAuthorization();

        sync.MapPost("/", StartSyncAsync)
            .RequireWorkspaceRole(WorkspaceRole.Editor)
            .WithName("StartSync")
            .WithTags("Sync");
        sync.MapGet("/status", GetStatusAsync)
            .WithName("GetSyncStatus")
            .WithTags("Sync");

        return group;
    }

    private static async Task<IResult> StartSyncAsync(
        SyncRequest? request,
        IEnumerable<ISyncRunner> runners,
        SyncRunDispatcher queue,
        IWorkspaceContext workspaceContext,
        ISyncRunRepository syncRunRepository,
        TimeProvider timeProvider,
        ILogger<SyncLogCategory> logger,
        CancellationToken cancellationToken)
    {
        if (!workspaceContext.IsScoped || workspaceContext.WorkspaceId is not { } workspaceId)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Не указано рабочее пространство",
                extensions: new Dictionary<string, object?> { ["code"] = "workspace_required" });
        }

        if (!SyncResponseMapper.TryParseMarketplace(request?.Marketplace, out var marketplace))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Неизвестный маркетплейс");
        }

        var syncRunner = runners.First(runner => runner.Marketplace == marketplace);
        var requestedBlocks = request?.Blocks;
        SyncStartResult startResult;
        if (requestedBlocks is not null)
        {
            if (!string.IsNullOrWhiteSpace(request?.Type)
                && !string.Equals(request.Type.Trim(), "selected", StringComparison.OrdinalIgnoreCase))
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Блоки можно указывать только для выборочной синхронизации",
                    extensions: new Dictionary<string, object?> { ["code"] = "invalid_blocks" });
            }

            if (requestedBlocks.Count == 0)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Не выбран ни один блок синхронизации",
                    extensions: new Dictionary<string, object?> { ["code"] = "invalid_blocks" });
            }

            if (!SyncBlockCatalog.TryNormalize(
                    marketplace,
                    requestedBlocks,
                    out var normalizedBlocks,
                    out var invalidBlocks))
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Неизвестный блок синхронизации",
                    extensions: new Dictionary<string, object?>
                    {
                        ["code"] = "invalid_blocks",
                        ["invalidBlocks"] = invalidBlocks,
                    });
            }

            if (normalizedBlocks.Count == 0)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Не выбран ни один блок синхронизации",
                    extensions: new Dictionary<string, object?> { ["code"] = "invalid_blocks" });
            }

            startResult = await syncRunner.StartAsync(
                normalizedBlocks,
                SyncTrigger.Manual,
                cancellationToken);
        }
        else
        {
            if (!SyncResponseMapper.TryParseType(request?.Type, out var type))
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Неизвестный тип синхронизации");
            }

            if (type == SyncRunType.Selected)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Не выбран ни один блок синхронизации",
                    extensions: new Dictionary<string, object?> { ["code"] = "invalid_blocks" });
            }

            startResult = await syncRunner.StartAsync(type, SyncTrigger.Manual, cancellationToken);
        }

        switch (startResult.Status)
        {
            case SyncStartStatus.NotConfigured:
                return Results.Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    title: marketplace == Marketplace.Ozon
                        ? "Ozon не настроен"
                        : "Wildberries не настроен");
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
            case SyncStartStatus.InvalidBlocks:
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: startResult.ErrorMessage ?? "Некорректный выбор блоков синхронизации",
                    extensions: new Dictionary<string, object?> { ["code"] = "invalid_blocks" });
            default:
                var run = startResult.Run!;
                if (!queue.TryEnqueue(run.Id, marketplace, workspaceId))
                {
                    LogQueueUnavailable(logger, run.Id);
                    await TryFailQueuedRunAsync(
                        syncRunRepository,
                        timeProvider,
                        logger,
                        run.Id);
                    return Results.Problem(
                        statusCode: StatusCodes.Status503ServiceUnavailable,
                        title: "Очередь синхронизации недоступна");
                }

                var marketplaceValue = SyncResponseMapper.ToApiValue(marketplace);
                LogSyncQueued(logger, marketplaceValue, run.Id, run.Type);
                var location = marketplace == Marketplace.Ozon
                    ? "/api/v1/sync/status?marketplace=ozon"
                    : "/api/v1/sync/status";
                return Results.Accepted(
                    location,
                    new SyncStartResponse(
                        run.Id,
                        SyncResponseMapper.ToApiValue(run.Type),
                        SyncResponseMapper.ToApiValue(run.Status),
                        run.StartedAt,
                        run.Blocks.Length > 0 ? run.Blocks : null));
        }
    }

    private static async Task<IResult> GetStatusAsync(
        string? marketplace,
        ISyncStatusService statusService,
        CancellationToken cancellationToken)
    {
        if (!SyncResponseMapper.TryParseMarketplace(marketplace, out var parsedMarketplace))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Неизвестный маркетплейс");
        }

        var status = await statusService.GetAsync(parsedMarketplace, cancellationToken);
        var response = new SyncStatusResponse(
            status.Account is null
                ? null
                : new SyncAccountResponse(
                    status.Account.Id,
                    SyncResponseMapper.ToApiValue(status.Account.Marketplace),
                    status.Account.IsActive,
                    status.Account.HasCredentials,
                    status.Account.HasPerformanceKey),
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
                status.Freshness.SalesSyncedAt,
                status.Freshness.AdsSyncedAt,
                status.Freshness.FunnelSyncedAt,
                status.Freshness.ReviewsSyncedAt,
                status.Freshness.QuestionsSyncedAt,
                status.Freshness.SearchQueriesSyncedAt,
                status.Freshness.FinanceSyncedAt,
                status.Freshness.SuppliesSyncedAt,
                status.Freshness.CompetitorPricesSyncedAt),
            (status.Blocks ?? []).Select(SyncResponseMapper.ToResponse).ToList());

        return Results.Ok(response);
    }

    private static async Task TryFailQueuedRunAsync(
        ISyncRunRepository syncRunRepository,
        TimeProvider timeProvider,
        ILogger logger,
        Guid runId)
    {
        try
        {
            var run = await syncRunRepository.GetAsync(runId, CancellationToken.None);
            if (run is { Status: SyncRunStatus.Running })
            {
                run.Fail(
                    SyncRun.QueueUnavailableFailureMessage,
                    SyncCounts.Zero,
                    timeProvider.GetUtcNow());
                await syncRunRepository.SaveAsync(run, CancellationToken.None);
            }
        }
        catch (Exception exception)
        {
            LogQueueCleanupFailed(logger, exception, runId);
        }
    }

    [LoggerMessage(EventId = 2021, Level = LogLevel.Information,
        Message = "{Marketplace} sync run {RunId} queued: type={SyncType}")]
    private static partial void LogSyncQueued(
        ILogger logger,
        string marketplace,
        Guid runId,
        SyncRunType syncType);

    [LoggerMessage(EventId = 2022, Level = LogLevel.Error,
        Message = "Failed to queue sync run {RunId}")]
    private static partial void LogQueueUnavailable(ILogger logger, Guid runId);

    [LoggerMessage(EventId = 2023, Level = LogLevel.Error,
        Message = "Failed to mark unqueued sync run {RunId} as failed")]
    private static partial void LogQueueCleanupFailed(
        ILogger logger,
        Exception exception,
        Guid runId);
}

internal sealed class SyncLogCategory;
