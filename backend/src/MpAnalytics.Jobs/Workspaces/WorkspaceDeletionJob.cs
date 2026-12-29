using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MpAnalytics.Core.Workspaces;
using MpAnalytics.Infrastructure.Workspaces;
using Quartz;

namespace MpAnalytics.Jobs.Workspaces;

[DisallowConcurrentExecution]
public sealed partial class WorkspaceDeletionJob(
    IServiceScopeFactory scopeFactory,
    ILogger<WorkspaceDeletionJob> logger) : IJob
{
    public async Task Execute(IJobExecutionContext context)
    {
        IReadOnlyList<Guid> workspaceIds;
        await using (var discoveryScope = scopeFactory.CreateAsyncScope())
        {
            var repository = discoveryScope.ServiceProvider
                .GetRequiredService<IWorkspaceRepository>();
            workspaceIds = await repository.ListDeletionPendingWorkspaceIdsAsync(
                context.CancellationToken);
        }

        var deleted = 0;
        var failed = 0;
        foreach (var workspaceId in workspaceIds)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var service = scope.ServiceProvider.GetRequiredService<WorkspaceDeletionService>();
                if (await service.DeleteAsync(workspaceId, context.CancellationToken))
                {
                    deleted++;
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                failed++;
                LogFailed(logger, workspaceId, exception);
            }
        }

        LogFinished(logger, deleted, failed);
    }

    [LoggerMessage(EventId = 2130, Level = LogLevel.Warning,
        Message = "Workspace deletion failed: workspaceId={WorkspaceId}")]
    private static partial void LogFailed(ILogger logger, Guid workspaceId, Exception exception);

    [LoggerMessage(EventId = 2131, Level = LogLevel.Information,
        Message = "Workspace deletion finished: deleted={Deleted}, failed={Failed}")]
    private static partial void LogFinished(ILogger logger, int deleted, int failed);
}
