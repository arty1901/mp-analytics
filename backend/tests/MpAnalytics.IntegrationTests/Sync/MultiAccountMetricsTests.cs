using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Catalog;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Core.Orders;
using MpAnalytics.Infrastructure.Persistence;

namespace MpAnalytics.IntegrationTests.Sync;

[Collection(ApiTestGroup.Name)]
public sealed class MultiAccountMetricsTests(ApiFactory factory)
{
    [Fact]
    public async Task Summary_CountsSameOrderNumberInDifferentAccountsAsSeparateOrders()
    {
        var suffix = Guid.NewGuid().ToString("N");
        var day = new DateOnly(2025, 1, 10);
        var orderedAt = MoscowTime.DayStartUtc(day).AddHours(2);
        var now = DateTimeOffset.UtcNow;
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var workspaceId = await TestWorkspaces.GetDevWorkspaceIdAsync(factory);
        var accountA = Account.Create(Marketplace.Wb, $"wb-a-{suffix}", now, workspaceId: workspaceId);
        var accountB = Account.Create(Marketplace.Wb, $"wb-b-{suffix}", now, workspaceId: workspaceId);
        db.Accounts.AddRange(accountA, accountB);
        var productA = Product.Create(
            accountA.Id,
            Marketplace.Wb,
            $"ext-a-{suffix}",
            $"SKU-A-{suffix}",
            [],
            "Товар A",
            "Brand",
            "Одежда",
            now);
        var productB = Product.Create(
            accountB.Id,
            Marketplace.Wb,
            $"ext-b-{suffix}",
            $"SKU-B-{suffix}",
            [],
            "Товар B",
            "Brand",
            "Одежда",
            now);
        db.Products.AddRange(productA, productB);
        var sharedOrderNumber = $"SHARED-{suffix}";
        var orderA = Order.Create(accountA.Id, sharedOrderNumber, orderedAt, orderedAt, 0m, now);
        var orderB = Order.Create(accountB.Id, sharedOrderNumber, orderedAt, orderedAt, 0m, now);
        var itemA = CreateItem(orderA, accountA.Id, productA.Id, $"SKU-A-{suffix}", 500m, orderedAt, now);
        var itemB = CreateItem(orderB, accountB.Id, productB.Id, $"SKU-B-{suffix}", 700m, orderedAt, now);
        orderA.Recalculate([itemA], now);
        orderB.Recalculate([itemB], now);
        db.Orders.AddRange(orderA, orderB);
        db.OrderItems.AddRange(itemA, itemB);
        await db.SaveChangesAsync();
        var summaryService = scope.ServiceProvider.GetRequiredService<SummaryMetricsService>();

        try
        {
            var summary = await summaryService.GetSummaryAsync(
                new MetricsQuery(day, day, Marketplace.Wb),
                CancellationToken.None);

            Assert.Equal(2, summary.Current.Orders);
            Assert.Equal(1200m, summary.Current.GmvOrdered);
        }
        finally
        {
            var orderIds = new[] { orderA.Id, orderB.Id };
            await db.OrderItems.Where(item => orderIds.Contains(item.OrderId)).ExecuteDeleteAsync();
            await db.Orders.Where(order => orderIds.Contains(order.Id)).ExecuteDeleteAsync();
            var productIds = new[] { productA.Id, productB.Id };
            await db.Products.Where(product => productIds.Contains(product.Id)).ExecuteDeleteAsync();
            var accountIds = new[] { accountA.Id, accountB.Id };
            await db.Accounts.Where(account => accountIds.Contains(account.Id)).ExecuteDeleteAsync();
        }
    }

    private static OrderItem CreateItem(
        Order order,
        Guid accountId,
        Guid productId,
        string sku,
        decimal price,
        DateTimeOffset orderedAt,
        DateTimeOffset now)
        => OrderItem.Create(
            order.Id,
            accountId,
            $"it-{productId:N}",
            new OrderItemDetails(
                productId,
                sku,
                Barcode: null,
                Quantity: 1,
                orderedAt,
                orderedAt,
                IsCanceled: false,
                CanceledAt: null,
                price,
                DiscountPercent: 0m,
                Spp: 0m,
                price,
                price,
                OrderType: "FBS",
                Sticker: null,
                WarehouseName: null),
            now);
}
