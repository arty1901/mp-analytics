using Microsoft.Extensions.DependencyInjection;
using MpAnalytics.Core.Workspaces;

namespace MpAnalytics.Jobs;

internal static class WorkspaceJobScope
{
    public static async Task ForEachActiveWorkspaceAsync(
        IServiceScopeFactory scopeFactory,
        Func<IServiceProvider, Guid, CancellationToken, Task> action,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scopeFactory);
        ArgumentNullException.ThrowIfNull(action);

        IReadOnlyList<Guid> workspaceIds;
        await using (var discoveryScope = scopeFactory.CreateAsyncScope())
        {
            var repository = discoveryScope.ServiceProvider
                .GetRequiredService<IWorkspaceRepository>();
            workspaceIds = await repository.ListActiveWorkspaceIdsAsync(cancellationToken);
        }

        foreach (var workspaceId in workspaceIds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await using var scope = scopeFactory.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<IWorkspaceContext>()
                .EnterSystem(workspaceId);
            await action(scope.ServiceProvider, workspaceId, cancellationToken);
        }
    }
}
