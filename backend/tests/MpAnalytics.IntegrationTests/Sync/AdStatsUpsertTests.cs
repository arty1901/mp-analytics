using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Infrastructure.Persistence;
using MpAnalytics.Infrastructure.Sync;

namespace MpAnalytics.IntegrationTests.Sync;

[Collection(ApiTestGroup.Name)]
public sealed class AdStatsUpsertTests(ApiFactory factory)
{
    [Fact]
    public async Task UpsertAdStats_WhenProductMappingAppears_ReplacesUnmappedRowWithoutDuplicates()
    {
        var suffix = Guid.NewGuid().ToString("N");
        var externalId = $"late-{suffix}";
        var campaignId = $"camp-{suffix}";
        var date = new DateOnly(2024, 6, 1);
        var now = DateTimeOffset.UtcNow;
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var workspaceId = await TestWorkspaces.GetDevWorkspaceIdAsync(factory);
        var account = await db.Accounts.SingleAsync(candidate =>
            candidate.WorkspaceId == workspaceId
            && candidate.Marketplace == Marketplace.Wb
            && candidate.Name == Account.DefaultName);
        var store = new SyncUpsertStore(db);
        var stats = new[]
        {
            new AdStatSyncData(date, campaignId, "Campaign", externalId, 100, 10, 50m, 200m, 2),
        };

        try
        {
            await store.UpsertAdStatsAsync(account, Marketplace.Wb, stats, now, CancellationToken.None);
            var unmapped = await db.AdStats
                .AsNoTracking()
                .SingleAsync(stat => stat.AccountId == account.Id && stat.CampaignExternalId == campaignId);
            Assert.Equal(string.Empty, unmapped.ProductExternalId);
            Assert.Null(unmapped.ProductId);

            await store.UpsertProductsAsync(
                account,
                Marketplace.Wb,
                [new ProductSyncData(externalId, $"SKU-{suffix}", [], "Title", "Brand", "Category")],
                now,
                CancellationToken.None);
            await store.UpsertAdStatsAsync(account, Marketplace.Wb, stats, now, CancellationToken.None);

            var mapped = await db.AdStats
                .AsNoTracking()
                .Where(stat => stat.AccountId == account.Id && stat.CampaignExternalId == campaignId)
                .ToListAsync();
            var row = Assert.Single(mapped);
            Assert.Equal(externalId, row.ProductExternalId);
            Assert.NotNull(row.ProductId);
            Assert.Equal(50m, row.Spend);

            await store.UpsertAdStatsAsync(account, Marketplace.Wb, stats, now, CancellationToken.None);
            Assert.Single(await db.AdStats
                .AsNoTracking()
                .Where(stat => stat.AccountId == account.Id && stat.CampaignExternalId == campaignId)
                .ToListAsync());
        }
        finally
        {
            await db.AdStats
                .Where(stat => stat.AccountId == account.Id && stat.CampaignExternalId == campaignId)
                .ExecuteDeleteAsync();
            await db.Products
                .Where(product => product.AccountId == account.Id && product.ExternalId == externalId)
                .ExecuteDeleteAsync();
        }
    }
}
