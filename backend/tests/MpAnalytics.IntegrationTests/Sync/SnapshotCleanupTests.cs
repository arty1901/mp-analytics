using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Catalog;
using MpAnalytics.Core.Workspaces;
using MpAnalytics.Infrastructure.Persistence;

namespace MpAnalytics.IntegrationTests.Sync;

[Collection(ApiTestGroup.Name)]
public sealed class SnapshotCleanupTests(ApiFactory factory)
{
    [Fact]
    public async Task DeleteOlderThanAsync_RemovesOldSnapshotsInBatchesAndKeepsRecent()
    {
        var now = DateTimeOffset.UtcNow;
        var externalId = $"cleanup-{Guid.NewGuid():N}";
        Guid productId;
        Guid oldPriceId;
        Guid recentPriceId;
        Guid oldStockId;
        Guid recentStockId;

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var workspaceId = await TestWorkspaces.GetDevWorkspaceIdAsync(factory);
            scope.ServiceProvider.GetRequiredService<IWorkspaceContext>().EnterSystem(workspaceId);
            var accounts = scope.ServiceProvider.GetRequiredService<IAccountRepository>();
            var account = await accounts.GetOrCreateDefaultAsync(
                Marketplace.Wb,
                now,
                CancellationToken.None);
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var product = Product.Create(
                account.Id,
                Marketplace.Wb,
                externalId,
                "CLEANUP-SKU",
                Array.Empty<string>(),
                "Cleanup product",
                brand: null,
                category: null,
                now);
            var oldPrice = PriceSnapshot.Create(
                account.Id,
                product.Id,
                100m,
                0m,
                100m,
                "RUB",
                now.AddDays(-100));
            var recentPrice = PriceSnapshot.Create(
                account.Id,
                product.Id,
                110m,
                0m,
                110m,
                "RUB",
                now.AddDays(-1));
            var oldStock = StockSnapshot.Create(
                account.Id,
                product.Id,
                "Cleanup warehouse",
                5,
                now.AddDays(-100));
            var recentStock = StockSnapshot.Create(
                account.Id,
                product.Id,
                "Cleanup warehouse",
                6,
                now.AddDays(-1));
            db.Products.Add(product);
            db.PriceSnapshots.AddRange(oldPrice, recentPrice);
            db.StockSnapshots.AddRange(oldStock, recentStock);
            await db.SaveChangesAsync();
            productId = product.Id;
            oldPriceId = oldPrice.Id;
            recentPriceId = recentPrice.Id;
            oldStockId = oldStock.Id;
            recentStockId = recentStock.Id;
        }

        try
        {
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var repository = scope.ServiceProvider.GetRequiredService<ISnapshotCleanupRepository>();
                var result = await repository.DeleteOlderThanAsync(
                    now.AddDays(-90),
                    batchSize: 1,
                    CancellationToken.None);

                Assert.True(result.PriceSnapshots >= 1);
                Assert.True(result.StockSnapshots >= 1);
            }

            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                Assert.False(await db.PriceSnapshots.AnyAsync(snapshot => snapshot.Id == oldPriceId));
                Assert.True(await db.PriceSnapshots.AnyAsync(snapshot => snapshot.Id == recentPriceId));
                Assert.False(await db.StockSnapshots.AnyAsync(snapshot => snapshot.Id == oldStockId));
                Assert.True(await db.StockSnapshots.AnyAsync(snapshot => snapshot.Id == recentStockId));
            }
        }
        finally
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.PriceSnapshots
                .Where(snapshot => snapshot.ProductId == productId)
                .ExecuteDeleteAsync();
            await db.StockSnapshots
                .Where(snapshot => snapshot.ProductId == productId)
                .ExecuteDeleteAsync();
            await db.Products
                .Where(product => product.Id == productId)
                .ExecuteDeleteAsync();
        }
    }
}
