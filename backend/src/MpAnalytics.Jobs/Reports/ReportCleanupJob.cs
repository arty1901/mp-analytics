using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MpAnalytics.Core.Reports;
using Quartz;

namespace MpAnalytics.Jobs.Reports;

[DisallowConcurrentExecution]
public sealed partial class ReportCleanupJob(
    IServiceScopeFactory scopeFactory,
    ILogger<ReportCleanupJob> logger) : IJob
{
    public async Task Execute(IJobExecutionContext context)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var cleanupService = scope.ServiceProvider.GetRequiredService<ReportCleanupService>();
        var result = await cleanupService.CleanupAsync(context.CancellationToken);
        LogFinished(logger, result.Expired, result.Failed);
    }

    [LoggerMessage(EventId = 2122, Level = LogLevel.Information,
        Message = "Report cleanup finished: expired={Expired}, failed={Failed}")]
    private static partial void LogFinished(ILogger logger, int expired, int failed);
}
