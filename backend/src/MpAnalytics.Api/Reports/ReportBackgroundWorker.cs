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
}
