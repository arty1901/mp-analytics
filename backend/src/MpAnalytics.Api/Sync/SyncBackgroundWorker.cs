using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Sync;

namespace MpAnalytics.Api.Sync;

public sealed partial class SyncBackgroundWorker(
    IServiceScopeFactory scopeFactory,
    SyncRunDispatcher queue,
    ILogger<SyncBackgroundWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var item in queue.ReadAllAsync(stoppingToken))
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                try
                {
                    var runner = scope.ServiceProvider
                        .GetServices<ISyncRunner>()
                        .First(candidate => candidate.Marketplace == item.Marketplace);
                    await runner.ExecuteAsync(item.RunId, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception exception)
                {
                    LogUnhandledSyncError(logger, exception, item.Marketplace, item.RunId);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Host is shutting down.
        }
    }

    [LoggerMessage(EventId = 2020, Level = LogLevel.Error,
        Message = "Background {Marketplace} sync run {RunId} failed unexpectedly")]
    private static partial void LogUnhandledSyncError(
        ILogger logger,
        Exception exception,
        Marketplace marketplace,
        Guid runId);
}
