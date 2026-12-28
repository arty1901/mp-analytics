using Microsoft.EntityFrameworkCore;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Metrics;

namespace MpAnalytics.Infrastructure.Persistence;

public sealed class MetricsRepository(AppDbContext dbContext) : IMetricsRepository
{
    public async Task<MetricsFacts> GetFactsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        Marketplace? marketplace,
        CancellationToken cancellationToken)
    {
        var startUtc = MoscowTime.DayStartUtc(fromDate);
        var endUtc = MoscowTime.DayEndUtcExclusive(toDate);

        var orderQuery = from item in dbContext.OrderItems.AsNoTracking()
                         join order in dbContext.Orders.AsNoTracking() on item.OrderId equals order.Id
                         join product in dbContext.Products.AsNoTracking() on item.ProductId equals product.Id
                         where item.OrderedAt >= startUtc && item.OrderedAt < endUtc
                         select new
                         {
                             item.OrderedAt,
                             item.FinishedPrice,
                             item.Quantity,
                             item.IsCanceled,
                             OrderNumber = order.ExternalId,
                             OrderId = order.Id,
                             product.Marketplace,
                             item.ProductId,
                             item.VendorCode,
                         };
        if (marketplace is { } selectedMarketplace)
        {
            orderQuery = orderQuery.Where(row => row.Marketplace == selectedMarketplace);
        }

        var orderRows = await orderQuery.ToListAsync(cancellationToken);
        var orderLines = orderRows
            .Select(row => new OrderLineFact(
                row.OrderedAt,
                row.FinishedPrice,
                row.Quantity,
                row.IsCanceled,
                row.OrderNumber,
                row.Marketplace,
                row.ProductId,
                row.VendorCode,
                row.OrderId))
            .ToList();

        var saleQuery = from sale in dbContext.Sales.AsNoTracking()
                        join product in dbContext.Products.AsNoTracking() on sale.ProductId equals product.Id
                        where sale.SoldAt >= startUtc && sale.SoldAt < endUtc
                        select new
                        {
                            sale.SoldAt,
                            sale.FinishedPrice,
                            sale.Quantity,
                            sale.IsStorno,
                            product.Marketplace,
                            sale.ProductId,
                            sale.VendorCode,
                        };
        if (marketplace is { } selectedSaleMarketplace)
        {
            saleQuery = saleQuery.Where(row => row.Marketplace == selectedSaleMarketplace);
        }

        var saleRows = await saleQuery.ToListAsync(cancellationToken);
        var saleLines = saleRows
            .Select(row => new SaleLineFact(
                row.SoldAt,
                row.FinishedPrice,
                row.Quantity,
                row.IsStorno,
                row.Marketplace,
                row.ProductId,
                row.VendorCode))
            .ToList();

        var productIds = orderLines
            .Select(line => line.ProductId)
            .Concat(saleLines.Select(line => line.ProductId))
            .Distinct()
            .ToArray();
        var productRows = productIds.Length == 0
            ? []
            : await dbContext.Products
                .AsNoTracking()
                .Where(product => productIds.Contains(product.Id))
                .Select(product => new
                {
                    product.Id,
                    product.Marketplace,
                    product.ExternalId,
                    product.VendorCode,
                    product.Title,
                    product.Category,
                })
                .ToListAsync(cancellationToken);
        var products = productRows
            .Select(row => new ProductFact(
                row.Id,
                row.Marketplace,
                row.ExternalId,
                row.VendorCode,
                row.Title,
                row.Category))
            .ToList();

        var costRows = await dbContext.CostHistories
            .AsNoTracking()
            .Where(cost => cost.EffectiveFrom <= toDate)
            .Select(cost => new
            {
                cost.Sku,
                cost.EffectiveFrom,
                cost.Cost,
                cost.PackagingCost,
                cost.OtherCosts,
            })
            .ToListAsync(cancellationToken);
        var costs = costRows
            .Select(row => new CostFact(
                row.Sku,
                row.EffectiveFrom,
                row.Cost,
                row.PackagingCost,
                row.OtherCosts))
            .ToList();

        return new MetricsFacts(orderLines, saleLines, products, costs);
    }
}
