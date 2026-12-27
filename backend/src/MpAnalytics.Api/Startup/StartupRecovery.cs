using MpAnalytics.Core.Reports;
using MpAnalytics.Core.Sync;

namespace MpAnalytics.Api.Startup;

public static partial class StartupRecovery
{
    public static async Task RecoverAbandonedWorkAsync(this WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var timeProvider = services.GetRequiredService<TimeProvider>();
        var logger = services
            .GetRequiredService<ILoggerFactory>()
            .CreateLogger(nameof(StartupRecovery));
        var now = timeProvider.GetUtcNow();

        var syncRunRepository = services.GetRequiredService<ISyncRunRepository>();
        var abandonedRuns = await syncRunRepository.FailAbandonedAsync(now, CancellationToken.None);
        if (abandonedRuns > 0)
        {
            StartupRecoveryLog.AbandonedSyncRuns(logger, abandonedRuns);
        }

        var reportJobs = services.GetRequiredService<IReportJobRepository>();
        var abandonedJobs = await reportJobs.FailAbandonedAsync(now, CancellationToken.None);
        if (abandonedJobs > 0)
        {
            StartupRecoveryLog.AbandonedReportJobs(logger, abandonedJobs);
        }
    }
}

internal static partial class StartupRecoveryLog
{
    [LoggerMessage(EventId = 2030, Level = LogLevel.Warning,
        Message = "Marked {Count} abandoned sync runs as failed")]
    public static partial void AbandonedSyncRuns(ILogger logger, int count);

    [LoggerMessage(EventId = 2095, Level = LogLevel.Warning,
        Message = "Marked {Count} abandoned report jobs as failed")]
    public static partial void AbandonedReportJobs(ILogger logger, int count);
}
