using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MpAnalytics.Core.Alerts;
using Quartz;

namespace MpAnalytics.Jobs.Alerts;

[DisallowConcurrentExecution]
public sealed partial class AlertCheckJob(
    IServiceScopeFactory scopeFactory,
    ILogger<AlertCheckJob> logger) : IJob
{
    public Task Execute(IJobExecutionContext context)
        => ExecuteAsync(context.CancellationToken);

    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var runner = scope.ServiceProvider.GetRequiredService<AlertCheckRunner>();
        var outcome = await runner.TryCheckAsync(cancellationToken);
        if (!outcome.Started || outcome.Summary is null)
        {
            LogSkipped(logger);
            return;
        }

        var summary = outcome.Summary;
        LogFinished(
            logger,
            summary.RulesChecked,
            summary.Triggered,
            summary.Delivered,
            summary.Skipped,
            summary.Errors);
    }

    [LoggerMessage(EventId = 2160, Level = LogLevel.Information,
        Message = "Alert check skipped: another check is already running")]
    private static partial void LogSkipped(ILogger logger);

    [LoggerMessage(EventId = 2161, Level = LogLevel.Information,
        Message = "Alert check finished: rules={Rules}, triggered={Triggered}, delivered={Delivered}, skipped={Skipped}, errors={Errors}")]
    private static partial void LogFinished(
        ILogger logger,
        int rules,
        int triggered,
        int delivered,
        int skipped,
        int errors);
}
