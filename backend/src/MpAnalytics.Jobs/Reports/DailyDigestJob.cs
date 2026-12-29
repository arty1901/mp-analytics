using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MpAnalytics.Core.Bot;
using Quartz;

namespace MpAnalytics.Jobs.Reports;

[DisallowConcurrentExecution]
public sealed partial class DailyDigestJob(
    IServiceScopeFactory scopeFactory,
    ILogger<DailyDigestJob> logger) : IJob
{
    public async Task Execute(IJobExecutionContext context)
    {
        var sent = 0;
        await WorkspaceJobScope.ForEachActiveWorkspaceAsync(
            scopeFactory,
            async (services, _, cancellationToken) =>
            {
                var digestService = services.GetRequiredService<TelegramDigestService>();
                sent += await digestService.SendDailyDigestAsync(cancellationToken);
            },
            context.CancellationToken);
        LogFinished(logger, sent);
    }

    [LoggerMessage(EventId = 2120, Level = LogLevel.Information,
        Message = "Daily digest finished: sent={Sent}")]
    private static partial void LogFinished(ILogger logger, int sent);
}
