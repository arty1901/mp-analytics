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
        await using var scope = scopeFactory.CreateAsyncScope();
        var digestService = scope.ServiceProvider.GetRequiredService<TelegramDigestService>();
        var sent = await digestService.SendDailyDigestAsync(context.CancellationToken);
        LogFinished(logger, sent);
    }

    [LoggerMessage(EventId = 2120, Level = LogLevel.Information,
        Message = "Daily digest finished: sent={Sent}")]
    private static partial void LogFinished(ILogger logger, int sent);
}
