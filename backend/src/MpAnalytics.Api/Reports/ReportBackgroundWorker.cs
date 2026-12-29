using Microsoft.EntityFrameworkCore;
using MpAnalytics.Core.Bot;
using MpAnalytics.Core.Reports;
using MpAnalytics.Core.Storage;
using MpAnalytics.Core.Workspaces;
using MpAnalytics.Infrastructure.Persistence;

namespace MpAnalytics.Api.Reports;

public sealed partial class ReportBackgroundWorker(
    ReportJobDispatcher dispatcher,
    IServiceScopeFactory scopeFactory,
    ILogger<ReportBackgroundWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await RetryPendingDeliveriesAsync(stoppingToken);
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
        finally
        {
            await FailPendingAsync();
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        await FailPendingAsync();
    }

    private async Task FailPendingAsync()
    {
        var pending = new List<Guid>();
        while (dispatcher.TryDequeue(out var reportId))
        {
            pending.Add(reportId);
        }

        if (pending.Count > 0)
        {
            await FailReportsAsync(pending);
        }
    }

    private async Task FailReportsAsync(IReadOnlyCollection<Guid> reportIds)
    {
        var failed = 0;
        foreach (var reportId in reportIds)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var services = scope.ServiceProvider;
                var repository = services.GetRequiredService<IReportJobRepository>();
                var job = await repository.FindByIdAsync(reportId, CancellationToken.None);
                if (job is null
                    || job.Status is not (ReportStatus.Queued or ReportStatus.Running))
                {
                    continue;
                }

                if (job.WorkspaceId != Guid.Empty)
                {
                    services.GetRequiredService<IWorkspaceContext>().EnterSystem(job.WorkspaceId);
                }

                var timeProvider = services.GetRequiredService<TimeProvider>();
                job.FailAbandoned(ReportJob.ShutdownFailureMessage, timeProvider.GetUtcNow());
                await repository.SaveChangesAsync(CancellationToken.None);
                failed++;
            }
            catch (Exception exception)
            {
                LogPendingFailureError(logger, exception.GetType().Name);
            }
        }

        if (failed > 0)
        {
            LogPendingFailed(logger, failed);
        }
    }

    private async Task RetryPendingDeliveriesAsync(CancellationToken cancellationToken)
    {
        try
        {
            IReadOnlyList<Guid> workspaceIds;
            await using (var discoveryScope = scopeFactory.CreateAsyncScope())
            {
                var workspaceRepository = discoveryScope.ServiceProvider
                    .GetRequiredService<IWorkspaceRepository>();
                workspaceIds = await workspaceRepository.ListActiveWorkspaceIdsAsync(cancellationToken);
            }

            foreach (var workspaceId in workspaceIds)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    break;
                }

                List<Guid> pendingIds;
                await using (var scope = scopeFactory.CreateAsyncScope())
                {
                    scope.ServiceProvider.GetRequiredService<IWorkspaceContext>()
                        .EnterSystem(workspaceId);
                    var repository = scope.ServiceProvider.GetRequiredService<IReportJobRepository>();
                    var pending = await repository.ListPendingDeliveriesAsync(200, cancellationToken);
                    pendingIds = pending.Select(job => job.Id).ToList();
                }

                foreach (var reportId in pendingIds)
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        break;
                    }

                    await ProcessAsync(reportId, cancellationToken);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            LogPendingFailureError(logger, exception.GetType().Name);
        }
    }

    private async Task ProcessAsync(Guid reportId, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var services = scope.ServiceProvider;
            var dbContext = services.GetRequiredService<AppDbContext>();
            var workspaceId = await dbContext.ReportJobs
                .AsNoTracking()
                .Where(job => job.Id == reportId)
                .Select(job => (Guid?)job.WorkspaceId)
                .FirstOrDefaultAsync(cancellationToken);
            if (workspaceId is null)
            {
                LogUnexpectedFailure(logger, reportId, "NotFound");
                return;
            }

            if (workspaceId != Guid.Empty)
            {
                services.GetRequiredService<IWorkspaceContext>().EnterSystem(workspaceId.Value);
            }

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
                        await DeliverContentAsync(services, job, content, reportId, cancellationToken);
                    }
                    break;
                case ReportExecutionStatus.Skipped:
                    if (result.Job is
                        {
                            Status: ReportStatus.Succeeded,
                            NotifyChatId: not null,
                            DeliveredAt: null,
                        } pending)
                    {
                        await DeliverStoredAsync(services, pending, reportId, cancellationToken);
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
            await FailReportsAsync([reportId]);
        }
        catch (Exception exception)
        {
            LogUnexpectedFailure(logger, reportId, exception.GetType().Name);
            await TryFailReportAsync(reportId);
        }
    }

    private async Task TryFailReportAsync(Guid reportId)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var services = scope.ServiceProvider;
            var repository = services.GetRequiredService<IReportJobRepository>();
            var job = await repository.FindByIdAsync(reportId, CancellationToken.None);
            if (job is not null && job.WorkspaceId != Guid.Empty)
            {
                services.GetRequiredService<IWorkspaceContext>().EnterSystem(job.WorkspaceId);
            }

            var timeProvider = services.GetRequiredService<TimeProvider>();
            await repository.TryFailAsync(
                reportId,
                ReportJob.DefaultFailureMessage,
                timeProvider.GetUtcNow(),
                CancellationToken.None);
        }
        catch (Exception exception)
        {
            LogPendingFailureError(logger, exception.GetType().Name);
        }
    }

    private async Task DeliverStoredAsync(
        IServiceProvider services,
        ReportJob job,
        Guid reportId,
        CancellationToken cancellationToken)
    {
        var storage = services.GetRequiredService<IFileStorage>();
        var repository = services.GetRequiredService<IReportJobRepository>();
        var content = job.ObjectKey is null
            ? null
            : await storage.GetAsync(job.ObjectKey, cancellationToken);
        if (content is null)
        {
            job.RecordDeliveryError(ReportDeliveryService.DeliveryFailureMessage);
            await repository.SaveChangesAsync(CancellationToken.None);
            LogDeliveryFailed(
                logger,
                reportId,
                job.DeliveryError ?? ReportDeliveryService.DeliveryFailureMessage);
            return;
        }

        await DeliverContentAsync(services, job, content, reportId, cancellationToken);
    }

    private async Task DeliverContentAsync(
        IServiceProvider services,
        ReportJob job,
        byte[] content,
        Guid reportId,
        CancellationToken cancellationToken)
    {
        var delivery = services.GetRequiredService<ReportDeliveryService>();
        var outcome = await delivery.DeliverAsync(job, content, cancellationToken);
        LogDelivery(outcome, logger, reportId, job.DeliveryError);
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

    [LoggerMessage(EventId = 2099, Level = LogLevel.Warning,
        Message = "Marked {Count} pending report jobs as failed on shutdown")]
    private static partial void LogPendingFailed(ILogger logger, int count);

    [LoggerMessage(EventId = 2094, Level = LogLevel.Error,
        Message = "Failed to mark pending report jobs as failed on shutdown: exception={ExceptionType}")]
    private static partial void LogPendingFailureError(ILogger logger, string exceptionType);
}
