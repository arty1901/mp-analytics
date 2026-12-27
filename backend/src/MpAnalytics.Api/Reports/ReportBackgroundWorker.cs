using MpAnalytics.Core.Bot;
using MpAnalytics.Core.Reports;

namespace MpAnalytics.Api.Reports;

public sealed partial class ReportBackgroundWorker(
    ReportJobDispatcher dispatcher,
    IServiceScopeFactory scopeFactory,
    ILogger<ReportBackgroundWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var reportId in dispatcher.ReadAllAsync(stoppingToken))
            {
                await ProcessAsync(reportId, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private async Task ProcessAsync(Guid reportId, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var services = scope.ServiceProvider;
            var processor = services.GetRequiredService<ReportProcessor>();
            var timeProvider = services.GetRequiredService<TimeProvider>();
            var startedAt = timeProvider.GetUtcNow();
            var result = await processor.ProcessAsync(reportId, cancellationToken);
            var durationMs = (long)(timeProvider.GetUtcNow() - startedAt).TotalMilliseconds;
            switch (result.Status)
            {
                case ReportExecutionStatus.Succeeded:
                    LogSucceeded(logger, reportId, result.Job?.SizeBytes ?? 0, durationMs);
                    if (result.Job is { NotifyChatId: not null } job && result.Content is { } content)
                    {
                        var delivery = services.GetRequiredService<ReportDeliveryService>();
                        var outcome = await delivery.DeliverAsync(job, content, cancellationToken);
                        LogDelivery(outcome, logger, reportId, job.DeliveryError);
                    }
                    break;
                case ReportExecutionStatus.Failed:
                    var exceptionType = result.Failure?.GetType().Name ?? "none";
                    LogFailed(
                        logger,
                        reportId,
                        result.Job?.Error ?? ReportJob.DefaultFailureMessage,
                        exceptionType);
                    break;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            LogUnexpectedFailure(logger, reportId, exception.GetType().Name);
        }
    }

    [LoggerMessage(EventId = 2091, Level = LogLevel.Information,
        Message = "Report {ReportId} succeeded: sizeBytes={SizeBytes}, durationMs={DurationMs}")]
    private static partial void LogSucceeded(
        ILogger logger,
        Guid reportId,
        long sizeBytes,
        long durationMs);

    [LoggerMessage(EventId = 2092, Level = LogLevel.Warning,
        Message = "Report {ReportId} failed: {Error}, exception={ExceptionType}")]
    private static partial void LogFailed(
        ILogger logger,
        Guid reportId,
        string error,
        string exceptionType);

    [LoggerMessage(EventId = 2093, Level = LogLevel.Error,
        Message = "Background report job {ReportId} failed unexpectedly: {ExceptionType}")]
    private static partial void LogUnexpectedFailure(
        ILogger logger,
        Guid reportId,
        string exceptionType);

    private static void LogDelivery(
        ReportDeliveryOutcome outcome,
        ILogger targetLogger,
        Guid reportId,
        string? deliveryError)
    {
        switch (outcome)
        {
            case ReportDeliveryOutcome.DeliveredFile:
                LogDeliveredFile(targetLogger, reportId);
                break;
            case ReportDeliveryOutcome.DeliveredLink:
                LogDeliveredLink(targetLogger, reportId);
                break;
            case ReportDeliveryOutcome.Failed:
                LogDeliveryFailed(targetLogger, reportId, deliveryError ?? ReportDeliveryService.DeliveryFailureMessage);
                break;
        }
    }

    [LoggerMessage(EventId = 2096, Level = LogLevel.Information,
        Message = "Report {ReportId} delivered to chat as file")]
    private static partial void LogDeliveredFile(ILogger logger, Guid reportId);

    [LoggerMessage(EventId = 2097, Level = LogLevel.Information,
        Message = "Report {ReportId} delivered to chat as link")]
    private static partial void LogDeliveredLink(ILogger logger, Guid reportId);

    [LoggerMessage(EventId = 2098, Level = LogLevel.Warning,
        Message = "Report {ReportId} delivery failed: {Error}")]
    private static partial void LogDeliveryFailed(
        ILogger logger,
        Guid reportId,
        string error);
}
