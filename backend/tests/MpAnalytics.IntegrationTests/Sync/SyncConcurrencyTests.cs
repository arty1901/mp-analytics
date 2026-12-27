using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Sync;
using MpAnalytics.Infrastructure.Persistence;
using MpAnalytics.IntegrationTests.Wb;

namespace MpAnalytics.IntegrationTests.Sync;

[Collection(ApiTestGroup.Name)]
public sealed class SyncConcurrencyTests(ApiFactory factory)
{
    [Fact]
    public async Task TryStartAsync_WhenAnotherRunIsRunning_ReturnsNull()
    {
        using var client = await WbTestApi.CreateAuthorizedClientAsync(factory);
        await WbTestApi.WaitForIdleAsync(client);

        Guid accountId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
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
