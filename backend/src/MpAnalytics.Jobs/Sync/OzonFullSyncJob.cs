using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MpAnalytics.Core.Sync;
using Quartz;

namespace MpAnalytics.Jobs.Sync;

[DisallowConcurrentExecution]
public sealed partial class OzonFullSyncJob(
    IServiceScopeFactory scopeFactory,
    ILogger<OzonFullSyncJob> logger) : IJob
{
    public Task Execute(IJobExecutionContext context)
        => WorkspaceJobScope.ForEachActiveWorkspaceAsync(
            scopeFactory,
            async (services, _, cancellationToken) =>
            {
                var runner = services.GetRequiredService<IOzonSyncRunner>();
                var result = await runner.RunNowAsync(
                    SyncRunType.Full,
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

    [LoggerMessage(EventId = 2046, Level = LogLevel.Information,
        Message = "Scheduled Ozon full sync finished for run {RunId}")]
    private static partial void LogCompleted(ILogger logger, Guid? runId);

    [LoggerMessage(EventId = 2047, Level = LogLevel.Warning,
        Message = "Scheduled Ozon full sync skipped: {Status}")]
    private static partial void LogSkipped(ILogger logger, SyncStartStatus status);
}
