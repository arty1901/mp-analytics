using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MpAnalytics.Core.Bot;
using Quartz;

namespace MpAnalytics.Jobs.Reports;

[DisallowConcurrentExecution]
public sealed partial class WeeklyReportJob(
    IServiceScopeFactory scopeFactory,
    ILogger<WeeklyReportJob> logger) : IJob
{
    public async Task Execute(IJobExecutionContext context)
    {
        var count = 0;
        await WorkspaceJobScope.ForEachActiveWorkspaceAsync(
            scopeFactory,
            async (services, _, cancellationToken) =>
            {
                var digestService = services.GetRequiredService<TelegramDigestService>();
                count += await digestService.ScheduleWeeklyReportsAsync(cancellationToken);
            },
            context.CancellationToken);
        LogQueued(logger, count);
    }

    [LoggerMessage(EventId = 2121, Level = LogLevel.Information,
        Message = "Weekly reports queued: count={Count}")]
    private static partial void LogQueued(ILogger logger, int count);
}
