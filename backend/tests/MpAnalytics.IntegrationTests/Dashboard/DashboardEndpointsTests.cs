using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Catalog;
using MpAnalytics.Core.Costs;
using MpAnalytics.Core.Orders;
using MpAnalytics.Core.Sales;
using MpAnalytics.Core.Workspaces;
using MpAnalytics.Infrastructure.Persistence;
using MpAnalytics.IntegrationTests.Ozon;
using MpAnalytics.IntegrationTests.Wb;

namespace MpAnalytics.IntegrationTests.Dashboard;

[Collection(ApiTestGroup.Name)]
public sealed class DashboardEndpointsTests(ApiFactory factory)
{
    [Fact]
    public async Task GetSummary_WithoutToken_ReturnsUnauthorized()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/api/v1/dashboard/summary");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task GetSummary_ValidatesQueryParameters()
    {
        using var client = await OzonTestApi.CreateAuthorizedClientAsync(factory);

        await AssertBadRequestAsync(client, "/api/v1/dashboard/summary?from=bad", "Некорректная дата");
        await AssertBadRequestAsync(client, "/api/v1/dashboard/summary?to=2026-13-01", "Некорректная дата");
        await AssertBadRequestAsync(
            client,
            "/api/v1/dashboard/summary?marketplace=ym",
            "Неизвестный маркетплейс");
        await AssertBadRequestAsync(
            client,
            "/api/v1/dashboard/summary?from=2026-12-02&to=2026-12-01",
            "Некорректный период");
        await AssertBadRequestAsync(
            client,
            "/api/v1/dashboard/summary?from=2025-01-01&to=2026-01-02",
            "Слишком большой период");
    }

    [Fact]
    public async Task GetSummary_EmptyPeriod_ReturnsZeroMetricsAndDefaultPeriod()
    {
        using var client = await OzonTestApi.CreateAuthorizedClientAsync(factory);

        using var response = await client.GetAsync(
            "/api/v1/dashboard/summary?from=2020-01-01&to=2020-01-02");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement.Clone();
        Assert.Equal("2020-01-01", root.GetProperty("from").GetString());
        Assert.Equal("2020-01-02", root.GetProperty("to").GetString());
        Assert.Equal("2019-12-30", root.GetProperty("previousFrom").GetString());
        Assert.Equal("2019-12-31", root.GetProperty("previousTo").GetString());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("marketplace").ValueKind);
        var current = root.GetProperty("current");
        Assert.Equal(0m, current.GetProperty("gmvOrdered").GetDecimal());
        Assert.Equal(0m, current.GetProperty("gmvBought").GetDecimal());
        Assert.Equal(0, current.GetProperty("orders").GetInt32());
        Assert.Equal(JsonValueKind.Null, current.GetProperty("grossMarginPercent").ValueKind);
        Assert.True(current.GetProperty("cogsComplete").GetBoolean());
        Assert.Equal(2, root.GetProperty("series").GetArrayLength());
        Assert.Equal(2, root.GetProperty("byMarketplace").GetArrayLength());
        Assert.Empty(root.GetProperty("bySku").EnumerateArray());
        Assert.Empty(root.GetProperty("notAvailable").EnumerateArray());

        using var defaultResponse = await client.GetAsync("/api/v1/dashboard/summary");
        Assert.Equal(HttpStatusCode.OK, defaultResponse.StatusCode);
        using var defaultDocument = JsonDocument.Parse(
            await defaultResponse.Content.ReadAsStringAsync());
        var defaultRoot = defaultDocument.RootElement.Clone();
        var expectedToday = ToMoscowDate(DateTimeOffset.UtcNow);
        var expectedFrom = expectedToday.AddDays(-29);
        Assert.Equal(FormatDate(expectedFrom), defaultRoot.GetProperty("from").GetString());
        Assert.Equal(FormatDate(expectedToday), defaultRoot.GetProperty("to").GetString());
        Assert.Equal(FormatDate(expectedToday.AddDays(-59)), defaultRoot.GetProperty("previousFrom").GetString());
        Assert.Equal(FormatDate(expectedToday.AddDays(-30)), defaultRoot.GetProperty("previousTo").GetString());
        Assert.Equal(30, defaultRoot.GetProperty("series").GetArrayLength());
    }

    [Fact]
    public async Task GetSummary_ControlledDataset_ComputesPnlByMarketplaceSkuCategoryAndDay()
    {
        var suffix = Guid.NewGuid().ToString("N");
        var skuA = $"METRICS-{suffix}-A";
        var skuB = $"METRICS-{suffix}-B";
        var now = DateTimeOffset.UtcNow;
        await SeedControlledDataAsync(suffix, skuA, skuB, now);
        using var client = await OzonTestApi.CreateAuthorizedClientAsync(factory);

        using var response = await client.GetAsync(
            "/api/v1/dashboard/summary?from=2024-03-15&to=2024-03-15");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement.Clone();

        Assert.Equal("2024-03-14", root.GetProperty("previousFrom").GetString());
        Assert.Equal("2024-03-14", root.GetProperty("previousTo").GetString());
        AssertPnl(
            root.GetProperty("current"),
            gmvOrdered: 3600m,
            gmvBought: 2900m,
            orders: 3,
            buyouts: 3,
            cancellations: 1,
            returns: 1,
            unitsOrdered: 5,
            unitsBought: 4,
            averageCheck: 1200m,
            cogs: 300m,
            grossProfit: 2600m,
            grossMarginPercent: 89.66m,
            unitsWithoutCost: 1,
            cogsComplete: false);
        AssertPnl(
            root.GetProperty("previous"),
            gmvOrdered: 700m,
            gmvBought: 700m,
            orders: 1,
            buyouts: 1,
            cancellations: 0,
            returns: 0,
            unitsOrdered: 1,
            unitsBought: 1,
            averageCheck: 700m,
            cogs: 100m,
            grossProfit: 600m,
            grossMarginPercent: 85.71m,
            unitsWithoutCost: 0,
            cogsComplete: true);

        var marketplaces = root.GetProperty("byMarketplace").EnumerateArray().ToList();
        Assert.Equal(2, marketplaces.Count);
        var wb = marketplaces.Single(row => row.GetProperty("marketplace").GetString() == "wb");
        AssertPnl(
            wb.GetProperty("metrics"),
            1600m, 900m, 2, 2, 1, 1, 3, 2, 800m, 100m, 800m, 88.89m, 1, false);
        var ozon = marketplaces.Single(row => row.GetProperty("marketplace").GetString() == "ozon");
        AssertPnl(
            ozon.GetProperty("metrics"),
            2000m, 2000m, 1, 1, 0, 0, 2, 2, 2000m, 200m, 1800m, 90.00m, 0, true);

        var point = Assert.Single(root.GetProperty("series").EnumerateArray());
        Assert.Equal("2024-03-15", point.GetProperty("date").GetString());
        Assert.Equal(3600m, point.GetProperty("gmvOrdered").GetDecimal());
        Assert.Equal(2900m, point.GetProperty("gmvBought").GetDecimal());
        Assert.Equal(300m, point.GetProperty("cogs").GetDecimal());
        Assert.Equal(1, point.GetProperty("unitsWithoutCost").GetInt32());

        var skuRows = root.GetProperty("bySku").EnumerateArray().ToList();
        Assert.Equal(3, skuRows.Count);
        Assert.Equal("ozon", skuRows[0].GetProperty("marketplace").GetString());
        Assert.Equal(skuA, skuRows[0].GetProperty("vendorCode").GetString());
        AssertPnl(
            skuRows[0].GetProperty("metrics"),
            2000m, 2000m, 1, 1, 0, 0, 2, 2, 2000m, 200m, 1800m, 90.00m, 0, true);
        Assert.Equal("wb", skuRows[1].GetProperty("marketplace").GetString());
        AssertPnl(
            skuRows[1].GetProperty("metrics"),
            1600m, 500m, 2, 1, 1, 1, 3, 1, 800m, 100m, 400m, 80.00m, 0, true);
        Assert.Equal(skuB, skuRows[2].GetProperty("vendorCode").GetString());
        Assert.Equal("Кепки", skuRows[2].GetProperty("category").GetString());
        AssertPnl(
            skuRows[2].GetProperty("metrics"),
            0m, 400m, 0, 1, 0, 0, 0, 1, 0m, 0m, 400m, 100.00m, 1, false);

        var categories = root.GetProperty("byCategory").EnumerateArray().ToList();
        Assert.Equal(2, categories.Count);
        Assert.Equal("Футболки", categories[0].GetProperty("category").GetString());
        AssertPnl(
            categories[0].GetProperty("metrics"),
            3600m, 2500m, 3, 2, 1, 1, 5, 3, 1200m, 300m, 2200m, 88.00m, 0, true);
        Assert.Equal("Кепки", categories[1].GetProperty("category").GetString());
        AssertPnl(
            categories[1].GetProperty("metrics"),
            0m, 400m, 0, 1, 0, 0, 0, 1, 0m, 0m, 400m, 100.00m, 1, false);

        using var wbResponse = await client.GetAsync(
            "/api/v1/dashboard/summary?from=2024-03-15&to=2024-03-15&marketplace=wb");
        Assert.Equal(HttpStatusCode.OK, wbResponse.StatusCode);
        using var wbDocument = JsonDocument.Parse(await wbResponse.Content.ReadAsStringAsync());
        var wbRoot = wbDocument.RootElement.Clone();
        Assert.Equal("wb", wbRoot.GetProperty("marketplace").GetString());
        AssertPnl(
            wbRoot.GetProperty("current"),
            1600m, 900m, 2, 2, 1, 1, 3, 2, 800m, 100m, 800m, 88.89m, 1, false);
        var wbMarketplace = Assert.Single(wbRoot.GetProperty("byMarketplace").EnumerateArray());
        Assert.Equal("wb", wbMarketplace.GetProperty("marketplace").GetString());
        Assert.Equal(2, wbRoot.GetProperty("bySku").GetArrayLength());
        Assert.Equal(2, wbRoot.GetProperty("byCategory").GetArrayLength());
    }

    [Fact]
    public async Task GetSummary_AfterMockSyncs_ContainsBothMarketplacesAndSeededCosts()
    {
        using var client = await OzonTestApi.CreateAuthorizedClientAsync(factory);
        await WbTestApi.RunFullSyncAsync(client);
        await OzonTestApi.ResetOzonSyncRunsAsync(factory);
        var ozonRun = await OzonTestApi.RunFullSyncAsync(client);
        Assert.Equal("succeeded", ozonRun.GetProperty("status").GetString());

        using var response = await client.GetAsync("/api/v1/dashboard/summary");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement.Clone();
        var current = root.GetProperty("current");
        Assert.True(current.GetProperty("gmvBought").GetDecimal() > 0m);
        Assert.True(current.GetProperty("gmvOrdered").GetDecimal() > 0m);
        Assert.True(current.GetProperty("orders").GetInt32() > 0);
        Assert.True(current.GetProperty("buyouts").GetInt32() > 0);
        Assert.True(current.GetProperty("cogs").GetDecimal() > 0m);
        Assert.True(current.GetProperty("cogsComplete").GetBoolean());
        Assert.Equal(0, current.GetProperty("unitsWithoutCost").GetInt32());

        var marketplaces = root.GetProperty("byMarketplace").EnumerateArray().ToList();
        Assert.Equal(2, marketplaces.Count);
        Assert.All(
            marketplaces,
            row => Assert.True(row.GetProperty("metrics").GetProperty("gmvBought").GetDecimal() > 0m));

        using var costResponse = await client.GetAsync("/api/v1/costs/tsh-basic-01");
        Assert.Equal(HttpStatusCode.OK, costResponse.StatusCode);
        using var costDocument = JsonDocument.Parse(await costResponse.Content.ReadAsStringAsync());
        var currentCost = costDocument.RootElement.GetProperty("current");
        Assert.Equal(516m + 45m + 25m, currentCost.GetProperty("totalUnitCost").GetDecimal());
    }

    private async Task SeedControlledDataAsync(
        string suffix,
        string skuA,
        string skuB,
        DateTimeOffset now)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var workspaceId = await TestWorkspaces.GetDevWorkspaceIdAsync(factory);
        scope.ServiceProvider.GetRequiredService<IWorkspaceContext>().EnterSystem(workspaceId);
        var wbAccount = Account.Create(Marketplace.Wb, $"metrics-wb-{suffix}", now, workspaceId: workspaceId);
        var ozonAccount = Account.Create(Marketplace.Ozon, $"metrics-ozon-{suffix}", now, workspaceId: workspaceId);
        db.Accounts.AddRange(wbAccount, ozonAccount);

        var wbProductA = Product.Create(
            wbAccount.Id,
            Marketplace.Wb,
            $"wb-a-{suffix}",
            skuA,
            [$"200{suffix[..10]}"],
            "Футболка тест",
            "Test",
            "Футболки",
            now);
        var wbProductB = Product.Create(
            wbAccount.Id,
            Marketplace.Wb,
            $"wb-b-{suffix}",
            skuB,
            [$"201{suffix[..10]}"],
            "Кепка тест",
            "Test",
            "Кепки",
            now);
        var ozonProductA = Product.Create(
            ozonAccount.Id,
            Marketplace.Ozon,
            $"ozon-a-{suffix}",
            skuA,
            [],
            "Футболка тест",
            "Test",
            "Футболки",
            now);
        db.Products.AddRange(wbProductA, wbProductB, ozonProductA);

        db.CostHistories.Add(CostHistory.Create(
            skuA,
            80m,
            15m,
            5m,
            new DateOnly(2024, 3, 1),
            "metrics test",
            createdBy: null,
            now));

        var currentOrderedAt = Utc(2024, 3, 15, 10);
        var previousOrderedAt = Utc(2024, 3, 14, 10);

        AddOrder(
            db,
            wbAccount.Id,
            wbProductA.Id,
            skuA,
            "MET-W-1",
            currentOrderedAt,
            quantity: 2,
            finishedPrice: 1000m,
            isCanceled: false,
            now);
        AddOrder(
            db,
            wbAccount.Id,
            wbProductA.Id,
            skuA,
            "MET-W-2",
            currentOrderedAt.AddMinutes(5),
            quantity: 1,
            finishedPrice: 600m,
            isCanceled: true,
            now);
        AddOrder(
            db,
            ozonAccount.Id,
            ozonProductA.Id,
            skuA,
            "MET-O-1",
            currentOrderedAt.AddMinutes(10),
            quantity: 2,
            finishedPrice: 2000m,
            isCanceled: false,
            now);
        AddOrder(
            db,
            wbAccount.Id,
            wbProductA.Id,
            skuA,
            "MET-W-PREV",
            previousOrderedAt,
            quantity: 1,
            finishedPrice: 700m,
            isCanceled: false,
            now);

        AddSale(db, wbAccount.Id, wbProductA.Id, skuA, "MET-S-1", currentOrderedAt.AddHours(1), 2, 1000m, false, now);
        AddSale(db, wbAccount.Id, wbProductA.Id, skuA, "MET-S-2", currentOrderedAt.AddHours(2), -1, -500m, true, now);
        AddSale(db, wbAccount.Id, wbProductB.Id, skuB, "MET-S-3", currentOrderedAt.AddHours(3), 1, 400m, false, now);
        AddSale(db, ozonAccount.Id, ozonProductA.Id, skuA, "MET-S-4", currentOrderedAt.AddHours(4), 2, 2000m, false, now);
        AddSale(db, wbAccount.Id, wbProductA.Id, skuA, "MET-S-PREV", previousOrderedAt.AddHours(1), 1, 700m, false, now);

        await db.SaveChangesAsync();
    }

    private static void AddOrder(
        AppDbContext db,
        Guid accountId,
        Guid productId,
        string sku,
        string orderNumber,
        DateTimeOffset orderedAt,
        int quantity,
        decimal finishedPrice,
        bool isCanceled,
        DateTimeOffset now)
    {
        var order = Order.Create(accountId, orderNumber, orderedAt, orderedAt, totalPrice: 0m, now);
        var item = OrderItem.Create(
            order.Id,
            accountId,
            $"{orderNumber}-item",
            new OrderItemDetails(
                productId,
                sku,
                Barcode: null,
                quantity,
                orderedAt,
                orderedAt,
                isCanceled,
                isCanceled ? orderedAt : null,
                finishedPrice,
                DiscountPercent: 0m,
                Spp: 0m,
                finishedPrice,
                finishedPrice,
                OrderType: "FBS",
                Sticker: null,
                WarehouseName: null),
            now);
        order.Recalculate([item], now);
        db.Orders.Add(order);
        db.OrderItems.Add(item);
    }

    private static void AddSale(
        AppDbContext db,
        Guid accountId,
        Guid productId,
        string sku,
        string externalId,
        DateTimeOffset soldAt,
        int quantity,
        decimal finishedPrice,
        bool isStorno,
        DateTimeOffset now)
    {
        db.Sales.Add(Sale.Create(
            accountId,
            externalId,
            new SaleDetails(
                OrderNumber: null,
                OrderItemExternalId: null,
                productId,
                sku,
                Barcode: null,
                quantity,
                soldAt,
                soldAt,
                finishedPrice,
                DiscountPercent: 0m,
                Spp: 0m,
                finishedPrice,
                finishedPrice,
                ForPay: finishedPrice,
                isStorno,
                OrderType: "FBS",
                Sticker: null,
                WarehouseName: null),
            now));
    }

    private static void AssertPnl(
        JsonElement metrics,
        decimal gmvOrdered,
        decimal gmvBought,
        int orders,
        int buyouts,
        int cancellations,
        int returns,
        int unitsOrdered,
        int unitsBought,
        decimal averageCheck,
        decimal cogs,
        decimal grossProfit,
        decimal? grossMarginPercent,
        int unitsWithoutCost,
        bool cogsComplete)
    {
        Assert.Equal(gmvOrdered, metrics.GetProperty("gmvOrdered").GetDecimal());
        Assert.Equal(gmvBought, metrics.GetProperty("gmvBought").GetDecimal());
        Assert.Equal(orders, metrics.GetProperty("orders").GetInt32());
        Assert.Equal(buyouts, metrics.GetProperty("buyouts").GetInt32());
        Assert.Equal(cancellations, metrics.GetProperty("cancellations").GetInt32());
        Assert.Equal(returns, metrics.GetProperty("returns").GetInt32());
        Assert.Equal(unitsOrdered, metrics.GetProperty("unitsOrdered").GetInt32());
        Assert.Equal(unitsBought, metrics.GetProperty("unitsBought").GetInt32());
        Assert.Equal(averageCheck, metrics.GetProperty("averageCheck").GetDecimal());
        Assert.Equal(cogs, metrics.GetProperty("cogs").GetDecimal());
        Assert.Equal(grossProfit, metrics.GetProperty("grossProfit").GetDecimal());
        if (grossMarginPercent is { } margin)
        {
            Assert.Equal(margin, metrics.GetProperty("grossMarginPercent").GetDecimal());
        }
        else
        {
            Assert.Equal(JsonValueKind.Null, metrics.GetProperty("grossMarginPercent").ValueKind);
        }

        Assert.Equal(unitsWithoutCost, metrics.GetProperty("unitsWithoutCost").GetInt32());
        Assert.Equal(cogsComplete, metrics.GetProperty("cogsComplete").GetBoolean());
    }

    private static async Task AssertBadRequestAsync(HttpClient client, string url, string expectedTitle)
    {
        using var response = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(expectedTitle, document.RootElement.GetProperty("title").GetString());
    }

    private static DateTimeOffset Utc(int year, int month, int day, int hour)
        => new(year, month, day, hour, 0, 0, TimeSpan.Zero);

    private static DateOnly ToMoscowDate(DateTimeOffset utcNow)
        => DateOnly.FromDateTime(utcNow.ToOffset(TimeSpan.FromHours(3)).DateTime);

    private static string FormatDate(DateOnly date)
        => date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
}
