using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MpAnalytics.Core.Sync;
using Quartz;

namespace MpAnalytics.Jobs.Sync;

[DisallowConcurrentExecution]
public sealed partial class WbOrdersStocksSyncJob(
    IServiceScopeFactory scopeFactory,
    ILogger<WbOrdersStocksSyncJob> logger) : IJob
{
    public Task Execute(IJobExecutionContext context)
        => WorkspaceJobScope.ForEachActiveWorkspaceAsync(
            scopeFactory,
            async (services, _, cancellationToken) =>
            {
                var runner = services.GetRequiredService<IWbSyncRunner>();
                var result = await runner.RunNowAsync(
                    SyncRunType.OrdersStocks,
                    SyncTrigger.Scheduled,
                    cancellationToken);

                if (result.Status == SyncStartStatus.Started)
                {
                    LogCompleted(logger, result.Run?.Id);
                }
                else
                {
                    LogSkipped(logger, result.Status);
                }
            },
            context.CancellationToken);

    [LoggerMessage(EventId = 2042, Level = LogLevel.Information,
        Message = "Scheduled WB orders/stocks sync finished for run {RunId}")]
    private static partial void LogCompleted(ILogger logger, Guid? runId);

    [LoggerMessage(EventId = 2043, Level = LogLevel.Warning,
        Message = "Scheduled WB orders/stocks sync skipped: {Status}")]
    private static partial void LogSkipped(ILogger logger, SyncStartStatus status);
}
