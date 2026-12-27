using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MpAnalytics.Core.Raw;
using Quartz;

namespace MpAnalytics.Jobs.Sync;

[DisallowConcurrentExecution]
public sealed partial class RawPayloadCleanupJob(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<RawPayloadCleanupJob> logger) : IJob
{
    public async Task Execute(IJobExecutionContext context)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IRawPayloadRepository>();
        var deleted = await repository.DeleteExpiredAsync(
            timeProvider.GetUtcNow(),
            context.CancellationToken);
        LogCleanupCompleted(logger, deleted);
    }

    [LoggerMessage(EventId = 2044, Level = LogLevel.Information,
        Message = "Deleted {Count} expired raw payloads")]
    private static partial void LogCleanupCompleted(ILogger logger, int count);
}
