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
            await foreach (var runId in queue.ReadAllAsync(stoppingToken))
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                try
                {
                    var runner = scope.ServiceProvider.GetRequiredService<IWbSyncRunner>();
                    await runner.ExecuteAsync(runId, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception exception)
                {
                    LogUnhandledSyncError(logger, exception, runId);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Host is shutting down.
        }
    }

    [LoggerMessage(EventId = 2020, Level = LogLevel.Error,
        Message = "Background WB sync run {RunId} failed unexpectedly")]
    private static partial void LogUnhandledSyncError(
        ILogger logger,
        Exception exception,
        Guid runId);
}
