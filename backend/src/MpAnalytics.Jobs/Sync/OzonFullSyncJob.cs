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
    public async Task Execute(IJobExecutionContext context)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var runner = scope.ServiceProvider.GetRequiredService<IOzonSyncRunner>();
        var result = await runner.RunNowAsync(
            SyncRunType.Full,
            SyncTrigger.Scheduled,
            context.CancellationToken);

        if (result.Status == SyncStartStatus.Started)
        {
            LogCompleted(logger, result.Run?.Id);
        }
        else
        {
            LogSkipped(logger, result.Status);
        }
    }

    [LoggerMessage(EventId = 2046, Level = LogLevel.Information,
        Message = "Scheduled Ozon full sync finished for run {RunId}")]
    private static partial void LogCompleted(ILogger logger, Guid? runId);

    [LoggerMessage(EventId = 2047, Level = LogLevel.Warning,
        Message = "Scheduled Ozon full sync skipped: {Status}")]
    private static partial void LogSkipped(ILogger logger, SyncStartStatus status);
}
