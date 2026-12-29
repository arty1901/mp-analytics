using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Sync;
using MpAnalytics.Core.Workspaces;
using MpAnalytics.Infrastructure.Persistence;
using MpAnalytics.IntegrationTests.Wb;

namespace MpAnalytics.IntegrationTests.Sync;

[Collection(ApiTestGroup.Name)]
public sealed class SyncMemoryTests(ApiFactory factory)
{
    [Fact]
    public async Task ExecuteOrdersStocks_ClearsChangeTrackerAfterEachStage()
    {
        using var client = await WbTestApi.CreateAuthorizedClientAsync(factory);
        await WbTestApi.EnsureWbTokenConfiguredAsync(client);
        await WbTestApi.WaitForIdleAsync(client);

        Guid runId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var workspaceId = await TestWorkspaces.GetDevWorkspaceIdAsync(factory);
            scope.ServiceProvider.GetRequiredService<IWorkspaceContext>().EnterSystem(workspaceId);
            var accountId = await db.Accounts
                .AsNoTracking()
                .Where(account => account.WorkspaceId == workspaceId
                    && account.Marketplace == Marketplace.Wb
                    && account.Name == Account.DefaultName)
                .Select(account => account.Id)
                .SingleAsync();
            var repository = scope.ServiceProvider.GetRequiredService<ISyncRunRepository>();
            var run = await repository.TryStartAsync(
                accountId,
                SyncRunType.OrdersStocks,
                SyncTrigger.Manual,
                DateTimeOffset.UtcNow,
                CancellationToken.None);
            Assert.NotNull(run);
            runId = run.Id;

            try
            {
                var runner = scope.ServiceProvider.GetRequiredService<IWbSyncRunner>();
                await runner.ExecuteAsync(runId, CancellationToken.None);

                var finished = await db.SyncRuns
                    .AsNoTracking()
                    .SingleAsync(candidate => candidate.Id == runId);
                Assert.Equal(SyncRunStatus.Succeeded, finished.Status);

                var trackedTypes = db.ChangeTracker.Entries()
                    .Select(entry => entry.Entity.GetType().Name)
                    .ToArray();
                Assert.True(
                    trackedTypes.Length <= 2,
                    $"ChangeTracker retained entities: {string.Join(", ", trackedTypes)}");
                Assert.DoesNotContain(trackedTypes, type => type is
                    "RawPayload"
                    or "Product"
                    or "PriceSnapshot"
                    or "StockSnapshot"
                    or "Order"
                    or "OrderItem"
                    or "Sale");
            }
            finally
            {
                await EnsureRunNotRunningAsync(runId);
            }
        }
    }

    private async Task EnsureRunNotRunningAsync(Guid runId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var workspaceId = await TestWorkspaces.GetDevWorkspaceIdAsync(factory);
        scope.ServiceProvider.GetRequiredService<IWorkspaceContext>().EnterSystem(workspaceId);
        var repository = scope.ServiceProvider.GetRequiredService<ISyncRunRepository>();
        var run = await repository.GetAsync(runId, CancellationToken.None);
        if (run is { Status: SyncRunStatus.Running })
        {
            run.Fail("Test cleanup", SyncCounts.Zero, DateTimeOffset.UtcNow);
            await repository.SaveAsync(run, CancellationToken.None);
        }
    }
}
