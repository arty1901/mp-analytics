using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Sync;
using MpAnalytics.Core.Workspaces;
using MpAnalytics.Infrastructure.Persistence;
using MpAnalytics.IntegrationTests.Wb;

namespace MpAnalytics.IntegrationTests.Sync;

[Collection(ApiTestGroup.Name)]
public sealed class SyncConcurrencyTests(ApiFactory factory)
{
    [Fact]
    public async Task TryStartAsync_ConcurrentCalls_OnlyOneSucceeds()
    {
        var now = DateTimeOffset.UtcNow;
        Guid accountId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var account = Account.Create(
                Marketplace.Wb,
                $"concurrency-{Guid.NewGuid():N}",
                now,
                workspaceId: await TestWorkspaces.GetDevWorkspaceIdAsync(factory));
            db.Accounts.Add(account);
            await db.SaveChangesAsync();
            accountId = account.Id;
        }

        try
        {
            async Task<SyncRun?> StartAsync()
            {
                await using var scope = factory.Services.CreateAsyncScope();
                await Task.Yield();
                var repository = scope.ServiceProvider.GetRequiredService<ISyncRunRepository>();
                return await repository.TryStartAsync(
                    accountId,
                    SyncRunType.Full,
                    SyncTrigger.Manual,
                    now,
                    CancellationToken.None);
            }

            var results = await Task.WhenAll(StartAsync(), StartAsync());

            var started = Assert.Single(results, run => run is not null);
            Assert.NotNull(started);
            await using var verifyScope = factory.Services.CreateAsyncScope();
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(1, await verifyDb.SyncRuns.CountAsync(run =>
                run.AccountId == accountId && run.Status == SyncRunStatus.Running));
        }
        finally
        {
            await using var cleanupScope = factory.Services.CreateAsyncScope();
            var db = cleanupScope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.SyncRuns
                .Where(run => run.AccountId == accountId)
                .ExecuteDeleteAsync();
            await db.Accounts
                .Where(account => account.Id == accountId)
                .ExecuteDeleteAsync();
        }
    }

    [Fact]
    public async Task TryStartAsync_WhenAnotherRunIsRunning_ReturnsNull()
    {
        using var client = await WbTestApi.CreateAuthorizedClientAsync(factory);
        await WbTestApi.WaitForIdleAsync(client);

        Guid accountId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var workspaceId = await TestWorkspaces.GetDevWorkspaceIdAsync(factory);
            scope.ServiceProvider.GetRequiredService<IWorkspaceContext>().EnterSystem(workspaceId);
            var accountRepository = scope.ServiceProvider.GetRequiredService<IAccountRepository>();
            var account = await accountRepository.FindDefaultAsync(Marketplace.Wb, CancellationToken.None);
            Assert.NotNull(account);
            accountId = account.Id;
        }

        SyncRun? firstRun;
        await using (var firstScope = factory.Services.CreateAsyncScope())
        {
            var repository = firstScope.ServiceProvider.GetRequiredService<ISyncRunRepository>();
            firstRun = await repository.TryStartAsync(
                accountId,
                SyncRunType.Full,
                SyncTrigger.Scheduled,
                DateTimeOffset.UtcNow,
                CancellationToken.None);
            Assert.NotNull(firstRun);
        }

        try
        {
            await using (var secondScope = factory.Services.CreateAsyncScope())
            {
                var repository = secondScope.ServiceProvider.GetRequiredService<ISyncRunRepository>();
                var secondRun = await repository.TryStartAsync(
                    accountId,
                    SyncRunType.OrdersStocks,
                    SyncTrigger.Manual,
                    DateTimeOffset.UtcNow,
                    CancellationToken.None);
                Assert.Null(secondRun);
            }

            await using var verifyScope = factory.Services.CreateAsyncScope();
            var db = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(1, await db.SyncRuns.CountAsync(run =>
                run.AccountId == accountId && run.Status == SyncRunStatus.Running));
        }
        finally
        {
            await using var cleanupScope = factory.Services.CreateAsyncScope();
            var repository = cleanupScope.ServiceProvider.GetRequiredService<ISyncRunRepository>();
            var abandoned = await repository.FailAbandonedAsync(
                DateTimeOffset.UtcNow,
                CancellationToken.None);
            Assert.True(abandoned >= 1);
            var reloaded = await repository.GetAsync(firstRun!.Id, CancellationToken.None);
            Assert.NotNull(reloaded);
            Assert.Equal(SyncRunStatus.Failed, reloaded.Status);
            Assert.NotNull(reloaded.FinishedAt);
        }
    }
}
