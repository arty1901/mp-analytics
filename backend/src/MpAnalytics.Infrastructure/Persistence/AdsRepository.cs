using Microsoft.EntityFrameworkCore;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Metrics;

namespace MpAnalytics.Infrastructure.Persistence;

public sealed class AdsRepository(AppDbContext dbContext) : IAdsRepository
{
    public async Task<AdsFacts> GetFactsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        Marketplace? marketplace,
        CancellationToken cancellationToken)
    {
        var rows = await (
            from stat in dbContext.AdStats.AsNoTracking()
            join product in dbContext.Products.AsNoTracking()
                on stat.ProductId equals (Guid?)product.Id into productGroup
            from product in productGroup.DefaultIfEmpty()
            where stat.StatDate >= fromDate
                && stat.StatDate <= toDate
                && (marketplace == null || stat.Marketplace == marketplace)
            orderby stat.StatDate, stat.CampaignExternalId
            select new
            {
                stat.StatDate,
                stat.Marketplace,
                stat.CampaignExternalId,
                stat.CampaignName,
                stat.ProductId,
                VendorCode = product != null ? product.VendorCode : null,
                Title = product != null ? product.Title : null,
                Category = product != null ? product.Category : null,
                stat.Impressions,
                stat.Clicks,
                stat.Spend,
                stat.AttributedRevenue,
                stat.Orders,
            }).ToListAsync(cancellationToken);

        var facts = rows
            .Select(row => new AdStatFact(
                row.StatDate,
                row.Marketplace,
                row.CampaignExternalId,
                row.CampaignName,
                row.ProductId,
                row.VendorCode,
                row.Title,
                row.Category,
                row.Impressions,
                row.Clicks,
                row.Spend,
                row.AttributedRevenue,
                row.Orders))
            .ToList();
        return new AdsFacts(facts);
    }
}
