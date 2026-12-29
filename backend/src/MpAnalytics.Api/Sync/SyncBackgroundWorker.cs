using Microsoft.EntityFrameworkCore;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Sync;
using MpAnalytics.Core.Workspaces;
using MpAnalytics.Infrastructure.Persistence;

namespace MpAnalytics.Api.Sync;

public sealed partial class SyncBackgroundWorker(
    IServiceScopeFactory scopeFactory,
    SyncRunDispatcher queue,
    ILogger<SyncBackgroundWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.WhenAll(
            ConsumeAsync(Marketplace.Wb, stoppingToken),
            ConsumeAsync(Marketplace.Ozon, stoppingToken));
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        await Task.WhenAll(
            FailPendingAsync(Marketplace.Wb),
            FailPendingAsync(Marketplace.Ozon));
    }

    private async Task ConsumeAsync(Marketplace marketplace, CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var item in queue.ReadAllAsync(marketplace, stoppingToken))
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                try
                {
                    var workspaceId = item.WorkspaceId == Guid.Empty
                        ? await ResolveWorkspaceIdAsync(scope.ServiceProvider, item.RunId, stoppingToken)
                        : item.WorkspaceId;
                    if (workspaceId != Guid.Empty)
                    {
                        scope.ServiceProvider.GetRequiredService<IWorkspaceContext>()
                            .EnterSystem(workspaceId);
                    }

                    var runner = scope.ServiceProvider
                        .GetServices<ISyncRunner>()
                        .First(candidate => candidate.Marketplace == item.Marketplace);
                    await runner.ExecuteAsync(item.RunId, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    await FailRunsAsync(item.Marketplace, item.WorkspaceId, [item.RunId]);
                    break;
                }
                catch (Exception exception)
                {
                    LogUnhandledSyncError(logger, exception, item.Marketplace, item.RunId);
                    await FailRunsAsync(item.Marketplace, item.WorkspaceId, [item.RunId]);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Host is shutting down.
        }
        finally
        {
            await FailPendingAsync(marketplace);
        }
    }

    private async Task FailPendingAsync(Marketplace marketplace)
    {
        var pending = new List<SyncQueueItem>();
        while (queue.TryDequeue(marketplace, out var item))
        {
            pending.Add(item);
        }

        if (pending.Count > 0)
        {
            foreach (var group in pending.GroupBy(item => item.WorkspaceId))
            {
                await FailRunsAsync(
                    marketplace,
                    group.Key,
                    group.Select(item => item.RunId).ToList());
            }
        }
    }

    private async Task FailRunsAsync(
        Marketplace marketplace,
        Guid workspaceId,
        IReadOnlyCollection<Guid> runIds)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            if (workspaceId != Guid.Empty)
            {
                scope.ServiceProvider.GetRequiredService<IWorkspaceContext>()
                    .EnterSystem(workspaceId);
            }

            var repository = scope.ServiceProvider.GetRequiredService<ISyncRunRepository>();
            var timeProvider = scope.ServiceProvider.GetRequiredService<TimeProvider>();
            var now = timeProvider.GetUtcNow();
            var failed = 0;
            foreach (var runId in runIds)
            {
                var run = await repository.GetAsync(runId, CancellationToken.None);
                if (run is { Status: SyncRunStatus.Running })
                {
                    run.FailAbandoned(now);
                    await repository.SaveAsync(run, CancellationToken.None);
                    failed++;
                }
            }

            if (failed > 0)
            {
                LogPendingRunsFailed(logger, marketplace, failed);
            }
        }
        catch (Exception exception)
        {
            LogPendingRunsFailureUpdateFailed(logger, exception, marketplace);
        }
    }

    private static async Task<Guid> ResolveWorkspaceIdAsync(
        IServiceProvider services,
        Guid runId,
        CancellationToken cancellationToken)
    {
        var dbContext = services.GetRequiredService<AppDbContext>();
        return await (
                from run in dbContext.SyncRuns.AsNoTracking()
                join account in dbContext.Accounts.AsNoTracking()
                    on run.AccountId equals account.Id
                where run.Id == runId
                select account.WorkspaceId)
            .FirstOrDefaultAsync(cancellationToken);
    }

    [LoggerMessage(EventId = 2020, Level = LogLevel.Error,
        Message = "Background {Marketplace} sync run {RunId} failed unexpectedly")]
    private static partial void LogUnhandledSyncError(
        ILogger logger,
        Exception exception,
        Marketplace marketplace,
        Guid runId);

    [LoggerMessage(EventId = 2024, Level = LogLevel.Warning,
        Message = "Marked {Count} pending {Marketplace} sync runs as failed on shutdown")]
    private static partial void LogPendingRunsFailed(
        ILogger logger,
        Marketplace marketplace,
        int count);

    [LoggerMessage(EventId = 2025, Level = LogLevel.Error,
        Message = "Failed to mark pending {Marketplace} sync runs as failed on shutdown")]
    private static partial void LogPendingRunsFailureUpdateFailed(
        ILogger logger,
        Exception exception,
        Marketplace marketplace);
}
