using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Ads;
using MpAnalytics.Core.Catalog;
using MpAnalytics.Core.Costs;
using MpAnalytics.Core.Sales;
using MpAnalytics.Core.Workspaces;
using MpAnalytics.Infrastructure.Persistence;
using MpAnalytics.IntegrationTests.Ozon;

namespace MpAnalytics.IntegrationTests.Dashboard;

[Collection(ApiTestGroup.Name)]
public sealed class DashboardAnalyticsEndpointsTests(ApiFactory factory)
{
    [Fact]
    public async Task NewDashboards_WithoutToken_ReturnUnauthorized()
    {
        using var client = factory.CreateClient();

        foreach (var path in new[]
                 {
                     "/api/v1/dashboard/assortment",
                     "/api/v1/dashboard/stocks",
                     "/api/v1/dashboard/ads",
                 })
        {
            using var response = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        }
    }

    [Fact]
    public async Task NewDashboards_ValidateQueryParameters()
    {
        using var client = await OzonTestApi.CreateAuthorizedClientAsync(factory);

        await AssertBadRequestAsync(
            client,
            "/api/v1/dashboard/assortment?from=bad",
            "Некорректная дата");
        await AssertBadRequestAsync(
            client,
            "/api/v1/dashboard/stocks?marketplace=ym",
            "Неизвестный маркетплейс");
        await AssertBadRequestAsync(
            client,
            "/api/v1/dashboard/ads?from=2026-12-02&to=2026-12-01",
            "Некорректный период");
        await AssertBadRequestAsync(
            client,
            "/api/v1/dashboard/ads?from=2025-01-01&to=2026-01-02",
            "Слишком большой период");
        await AssertBadRequestAsync(
            client,
            $"/api/v1/dashboard/assortment?category={new string('c', 300)}",
            "Слишком длинное значение фильтра");
        await AssertBadRequestAsync(
            client,
            $"/api/v1/dashboard/stocks?warehouse={new string('w', 300)}",
            "Слишком длинное значение фильтра");
        await AssertBadRequestAsync(
            client,
            $"/api/v1/dashboard/ads?campaign={new string('c', 200)}",
            "Слишком длинное значение фильтра");
    }

    [Fact]
    public async Task EmptyPeriods_ReturnZeroedResponses()
    {
        using var client = await OzonTestApi.CreateAuthorizedClientAsync(factory);
        var suffix = Guid.NewGuid().ToString("N");

        using var assortmentResponse = await client.GetAsync(
            $"/api/v1/dashboard/assortment?from=2020-01-01&to=2020-01-02&category=missing-{suffix}");
        Assert.Equal(HttpStatusCode.OK, assortmentResponse.StatusCode);
        using var assortmentDocument = JsonDocument.Parse(
            await assortmentResponse.Content.ReadAsStringAsync());
        var assortment = assortmentDocument.RootElement.Clone();
        Assert.Equal(0, assortment.GetProperty("productCount").GetInt32());
        Assert.Equal(0m, assortment.GetProperty("gmvBought").GetDecimal());
        Assert.Equal(2, assortment.GetProperty("series").GetArrayLength());
        Assert.Empty(assortment.GetProperty("bySku").EnumerateArray());

        using var stocksResponse = await client.GetAsync(
            $"/api/v1/dashboard/stocks?from=2020-01-01&to=2020-01-02&category=missing-{suffix}");
        Assert.Equal(HttpStatusCode.OK, stocksResponse.StatusCode);
        using var stocksDocument = JsonDocument.Parse(await stocksResponse.Content.ReadAsStringAsync());
        var stocks = stocksDocument.RootElement.Clone();
        Assert.Equal(0, stocks.GetProperty("skuCount").GetInt32());
        Assert.Equal(0, stocks.GetProperty("observedDays").GetInt32());
        Assert.Equal(JsonValueKind.Null, stocks.GetProperty("latestCapturedAt").ValueKind);
        Assert.Equal(2, stocks.GetProperty("series").GetArrayLength());
        Assert.False(stocks.GetProperty("series")[0].GetProperty("observed").GetBoolean());
        Assert.Equal(JsonValueKind.Null, stocks.GetProperty("series")[0].GetProperty("stockUnits").ValueKind);

        using var adsResponse = await client.GetAsync(
            "/api/v1/dashboard/ads?from=2020-01-01&to=2020-01-02");
        Assert.Equal(HttpStatusCode.OK, adsResponse.StatusCode);
        using var adsDocument = JsonDocument.Parse(await adsResponse.Content.ReadAsStringAsync());
        var ads = adsDocument.RootElement.Clone();
        Assert.Equal(0, ads.GetProperty("current").GetProperty("spend").GetDecimal());
        Assert.Equal(JsonValueKind.Null, ads.GetProperty("current").GetProperty("drrPercent").ValueKind);
        Assert.Equal(JsonValueKind.Null, ads.GetProperty("current").GetProperty("roas").ValueKind);
        Assert.Equal(2, ads.GetProperty("series").GetArrayLength());
    }

    [Fact]
    public async Task Assortment_ControlledDataset_ComputesAbcXyzAndFilters()
    {
        var suffix = Guid.NewGuid().ToString("N");
        var category = $"assortment-{suffix}";
        await SeedAssortmentDataAsync(suffix, category);
        using var client = await OzonTestApi.CreateAuthorizedClientAsync(factory);

        using var response = await client.GetAsync(
            $"/api/v1/dashboard/assortment?from=2024-03-01&to=2024-03-04&category={category}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement.Clone();

        Assert.Equal(JsonValueKind.Null, root.GetProperty("marketplace").ValueKind);
        Assert.Equal(3, root.GetProperty("productCount").GetInt32());
        Assert.Equal(1700m, root.GetProperty("gmvBought").GetDecimal());
        Assert.Equal(450m, root.GetProperty("cogs").GetDecimal());
        Assert.Equal(1250m, root.GetProperty("grossProfit").GetDecimal());
        Assert.Equal(1, root.GetProperty("deadStockCount").GetInt32());
        Assert.Equal(1, root.GetProperty("newCount").GetInt32());
        Assert.True(root.GetProperty("cogsComplete").GetBoolean());
        Assert.Equal(80m, root.GetProperty("abcThresholdA").GetDecimal());
        Assert.Equal(95m, root.GetProperty("abcThresholdB").GetDecimal());
        Assert.Equal(1, root.GetProperty("abcRevenueCounts").GetProperty("a").GetInt32());
        Assert.Equal(1, root.GetProperty("abcRevenueCounts").GetProperty("b").GetInt32());
        Assert.Equal(1, root.GetProperty("abcRevenueCounts").GetProperty("c").GetInt32());
        Assert.Equal(1, root.GetProperty("xyzCounts").GetProperty("x").GetInt32());
        Assert.Equal(0, root.GetProperty("xyzCounts").GetProperty("y").GetInt32());
        Assert.Equal(2, root.GetProperty("xyzCounts").GetProperty("z").GetInt32());
        Assert.Contains(category, root.GetProperty("categories").EnumerateArray().Select(item => item.GetString()));

        var rows = root.GetProperty("bySku").EnumerateArray().ToList();
        Assert.Equal(3, rows.Count);
        var first = rows.Single(row => row.GetProperty("vendorCode").GetString() == $"S5A-{suffix}");
        Assert.Equal("A", first.GetProperty("abcRevenue").GetString());
        Assert.Equal("A", first.GetProperty("abcProfit").GetString());
        Assert.Equal("X", first.GetProperty("xyz").GetString());
        Assert.Equal(0.00m, first.GetProperty("coefficientOfVariationPercent").GetDecimal());
        Assert.Equal(10, first.GetProperty("latestStock").GetInt32());
        Assert.False(first.GetProperty("deadStock").GetBoolean());
        Assert.False(first.GetProperty("isNew").GetBoolean());
        Assert.Equal(73.33m, first.GetProperty("grossMarginPercent").GetDecimal());
        Assert.Equal(1500m, first.GetProperty("gmvBought").GetDecimal());

        var second = rows.Single(row => row.GetProperty("vendorCode").GetString() == $"S5B-{suffix}");
        Assert.Equal("ozon", second.GetProperty("marketplace").GetString());
        Assert.Equal("B", second.GetProperty("abcRevenue").GetString());
        Assert.Equal("B", second.GetProperty("abcProfit").GetString());
        Assert.Equal("Z", second.GetProperty("xyz").GetString());
        Assert.True(second.GetProperty("isNew").GetBoolean());

        var third = rows.Single(row => row.GetProperty("vendorCode").GetString() == $"S5C-{suffix}");
        Assert.Equal("C", third.GetProperty("abcRevenue").GetString());
        Assert.Equal(7, third.GetProperty("latestStock").GetInt32());
        Assert.True(third.GetProperty("deadStock").GetBoolean());

        var series = root.GetProperty("series").EnumerateArray().ToList();
        Assert.Equal(4, series.Count);
        Assert.Equal(1700m, series.Sum(point => point.GetProperty("gmvBought").GetDecimal()));
        Assert.Equal(1250m, series.Sum(point => point.GetProperty("grossProfit").GetDecimal()));

        using var skuResponse = await client.GetAsync(
            $"/api/v1/dashboard/assortment?from=2024-03-01&to=2024-03-04&category={category}&sku=s5b-{suffix}");
        using var skuDocument = JsonDocument.Parse(await skuResponse.Content.ReadAsStringAsync());
        var skuRow = Assert.Single(skuDocument.RootElement.GetProperty("bySku").EnumerateArray());
        Assert.Equal($"S5B-{suffix}", skuRow.GetProperty("vendorCode").GetString());

        using var wbResponse = await client.GetAsync(
            $"/api/v1/dashboard/assortment?from=2024-03-01&to=2024-03-04&category={category}&marketplace=wb");
        using var wbDocument = JsonDocument.Parse(await wbResponse.Content.ReadAsStringAsync());
        var wbRoot = wbDocument.RootElement.Clone();
        Assert.Equal("wb", wbRoot.GetProperty("marketplace").GetString());
        Assert.Equal(2, wbRoot.GetProperty("productCount").GetInt32());
        Assert.Equal(1500m, wbRoot.GetProperty("gmvBought").GetDecimal());
    }

    [Fact]
    public async Task Stocks_ControlledDataset_ComputesOosCoverTurnoverAndWarehouseFilter()
    {
        var suffix = Guid.NewGuid().ToString("N");
        var category = $"stocks-{suffix}";
        await SeedStocksDataAsync(suffix, category);
        using var client = await OzonTestApi.CreateAuthorizedClientAsync(factory);

        using var response = await client.GetAsync(
            $"/api/v1/dashboard/stocks?from=2024-03-01&to=2024-03-03&category={category}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement.Clone();

        Assert.Equal(6, root.GetProperty("totalStockUnits").GetInt32());
        Assert.Equal(500m, root.GetProperty("totalStockValue").GetDecimal());
        Assert.Equal(2, root.GetProperty("stockUnitsWithoutCost").GetInt32());
        Assert.Equal(4, root.GetProperty("skuCount").GetInt32());
        Assert.Equal(0, root.GetProperty("zeroStockSkuCount").GetInt32());
        Assert.Equal(2, root.GetProperty("totalOosDays").GetInt32());
        Assert.Equal(0.67m, root.GetProperty("lostSalesUnits").GetDecimal());
        Assert.Equal(200m, root.GetProperty("lostSalesEstimate").GetDecimal());
        Assert.Equal(3, root.GetProperty("observedDays").GetInt32());
        Assert.Contains("Коледино", root.GetProperty("warehouses").EnumerateArray().Select(item => item.GetString()));

        var series = root.GetProperty("series").EnumerateArray().ToList();
        Assert.Equal(3, series.Count);
        Assert.True(series[0].GetProperty("observed").GetBoolean());
        Assert.Equal(8, series[0].GetProperty("stockUnits").GetInt32());
        Assert.Equal(1, series[0].GetProperty("oosSkuCount").GetInt32());
        Assert.Equal(5, series[1].GetProperty("stockUnits").GetInt32());
        Assert.Equal(6, series[2].GetProperty("stockUnits").GetInt32());
        Assert.Equal(0, series[2].GetProperty("oosSkuCount").GetInt32());

        var warehouseRows = root.GetProperty("byWarehouse").EnumerateArray().ToList();
        var koledino = warehouseRows.Single(row => row.GetProperty("warehouse").GetString() == "Коледино");
        Assert.Equal(5, koledino.GetProperty("stockUnits").GetInt32());
        Assert.Equal(2, koledino.GetProperty("skuCount").GetInt32());
        Assert.Equal(3, koledino.GetProperty("oosDays").GetInt32());
        Assert.Equal(3, koledino.GetProperty("observedDays").GetInt32());
        var kazan = warehouseRows.Single(row => row.GetProperty("warehouse").GetString() == "Казань");
        Assert.Equal(0, kazan.GetProperty("stockUnits").GetInt32());
        Assert.Equal(1, kazan.GetProperty("zeroStockSkuCount").GetInt32());

        var skuRows = root.GetProperty("bySku").EnumerateArray().ToList();
        Assert.Equal(4, skuRows.Count);
        var first = skuRows.Single(row => row.GetProperty("vendorCode").GetString() == $"S5S-A-{suffix}");
        Assert.True(first.GetProperty("stockKnown").GetBoolean());
        Assert.Equal(3, first.GetProperty("currentStock").GetInt32());
        Assert.Equal(3.00m, first.GetProperty("daysOfCover").GetDecimal());
        Assert.Equal(4.67m, first.GetProperty("turnoverDays").GetDecimal());
        Assert.Equal(300m, first.GetProperty("stockValue").GetDecimal());
        Assert.True(first.GetProperty("cogsComplete").GetBoolean());
        Assert.Equal(2, first.GetProperty("warehouses").GetArrayLength());

        var second = skuRows.Single(row => row.GetProperty("vendorCode").GetString() == $"S5S-B-{suffix}");
        Assert.Equal(6.00m, second.GetProperty("daysOfCover").GetDecimal());
        Assert.Equal(2, second.GetProperty("oosDays").GetInt32());
        Assert.Equal(200m, second.GetProperty("lostSalesEstimate").GetDecimal());
        Assert.Equal(2, second.GetProperty("stockUnitsWithoutCost").GetInt32());
        Assert.False(second.GetProperty("cogsComplete").GetBoolean());

        var missingStock = skuRows.Single(row => row.GetProperty("vendorCode").GetString() == $"S5S-D-{suffix}");
        Assert.False(missingStock.GetProperty("stockKnown").GetBoolean());
        Assert.Equal(JsonValueKind.Null, missingStock.GetProperty("daysOfCover").ValueKind);

        using var filteredResponse = await client.GetAsync(
            $"/api/v1/dashboard/stocks?from=2024-03-01&to=2024-03-03&category={category}&warehouse=Казань");
        Assert.Equal(HttpStatusCode.OK, filteredResponse.StatusCode);
        using var filteredDocument = JsonDocument.Parse(
            await filteredResponse.Content.ReadAsStringAsync());
        var filteredRoot = filteredDocument.RootElement.Clone();
        Assert.Equal(1, filteredRoot.GetProperty("skuCount").GetInt32());
        Assert.Equal(1, filteredRoot.GetProperty("totalOosDays").GetInt32());
        Assert.Equal(500m, filteredRoot.GetProperty("lostSalesEstimate").GetDecimal());
        var filteredRow = Assert.Single(filteredRoot.GetProperty("bySku").EnumerateArray());
        Assert.Equal($"S5S-A-{suffix}", filteredRow.GetProperty("vendorCode").GetString());
        Assert.Equal(0.00m, filteredRow.GetProperty("daysOfCover").GetDecimal());
    }

    [Fact]
    public async Task Ads_ControlledDataset_ComputesEfficiencyAndFilters()
    {
        var suffix = Guid.NewGuid().ToString("N");
        var category = $"ads-{suffix}";
        await SeedAdsDataAsync(suffix, category);
        using var client = await OzonTestApi.CreateAuthorizedClientAsync(factory);

        using var response = await client.GetAsync(
            $"/api/v1/dashboard/ads?from=2024-03-01&to=2024-03-02&category={category}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement.Clone();

        Assert.Equal("2024-02-28", root.GetProperty("previousFrom").GetString());
        Assert.Equal("2024-02-29", root.GetProperty("previousTo").GetString());
        Assert.Equal(1800m, root.GetProperty("gmvBought").GetDecimal());
        Assert.Equal(1000m, root.GetProperty("previousGmvBought").GetDecimal());

        var current = root.GetProperty("current");
        Assert.Equal(3000, current.GetProperty("impressions").GetInt32());
        Assert.Equal(90, current.GetProperty("clicks").GetInt32());
        Assert.Equal(400m, current.GetProperty("spend").GetDecimal());
        Assert.Equal(1450m, current.GetProperty("attributedRevenue").GetDecimal());
        Assert.Equal(12, current.GetProperty("orders").GetInt32());
        Assert.Equal(3.00m, current.GetProperty("ctrPercent").GetDecimal());
        Assert.Equal(4.44m, current.GetProperty("cpc").GetDecimal());
        Assert.Equal(22.22m, current.GetProperty("drrPercent").GetDecimal());
        Assert.Equal(3.63m, current.GetProperty("roas").GetDecimal());

        var previous = root.GetProperty("previous");
        Assert.Equal(1400, previous.GetProperty("impressions").GetInt32());
        Assert.Equal(46, previous.GetProperty("clicks").GetInt32());
        Assert.Equal(180m, previous.GetProperty("spend").GetDecimal());
        Assert.Equal(700m, previous.GetProperty("attributedRevenue").GetDecimal());
        Assert.Equal(18.00m, previous.GetProperty("drrPercent").GetDecimal());
        Assert.Equal(3.89m, previous.GetProperty("roas").GetDecimal());

        var series = root.GetProperty("series").EnumerateArray().ToList();
        Assert.Equal(2, series.Count);
        Assert.Equal(350m, series[0].GetProperty("spend").GetDecimal());
        Assert.Equal(50m, series[1].GetProperty("spend").GetDecimal());

        var campaigns = root.GetProperty("byCampaign").EnumerateArray().ToList();
        var wbSearch = campaigns.Single(row => row.GetProperty("campaignId").GetString() == "camp-1");
        Assert.Equal("wb", wbSearch.GetProperty("marketplace").GetString());
        Assert.Equal(2, wbSearch.GetProperty("skuCount").GetInt32());
        Assert.Equal(2000, wbSearch.GetProperty("impressions").GetInt32());
        Assert.Equal(200m, wbSearch.GetProperty("spend").GetDecimal());
        Assert.Equal(23.53m, wbSearch.GetProperty("drrPercent").GetDecimal());
        Assert.Equal(4.25m, wbSearch.GetProperty("roas").GetDecimal());
        var ozon = campaigns.Single(row => row.GetProperty("campaignId").GetString() == "camp-o1");
        Assert.Equal(33.33m, ozon.GetProperty("drrPercent").GetDecimal());
        Assert.DoesNotContain(campaigns, row => row.GetProperty("campaignId").GetString() == "camp-2");
        Assert.Contains(
            root.GetProperty("campaigns").EnumerateArray(),
            option => option.GetProperty("campaignId").GetString() == "camp-2");

        var skus = root.GetProperty("bySku").EnumerateArray().ToList();
        Assert.Equal(3, skus.Count);
        var firstSku = skus.Single(row => row.GetProperty("vendorCode").GetString() == $"S5AD-A-{suffix}");
        Assert.Equal(20.00m, firstSku.GetProperty("drrPercent").GetDecimal());
        Assert.Equal(5.00m, firstSku.GetProperty("roas").GetDecimal());

        using var campaignResponse = await client.GetAsync(
            $"/api/v1/dashboard/ads?from=2024-03-01&to=2024-03-02&category={category}&campaign=camp-1");
        Assert.Equal(HttpStatusCode.OK, campaignResponse.StatusCode);
        using var campaignDocument = JsonDocument.Parse(
            await campaignResponse.Content.ReadAsStringAsync());
        var campaignRoot = campaignDocument.RootElement.Clone();
        Assert.Equal(2000, campaignRoot.GetProperty("current").GetProperty("impressions").GetInt32());
        Assert.Equal(200m, campaignRoot.GetProperty("current").GetProperty("spend").GetDecimal());
        Assert.Equal(11.11m, campaignRoot.GetProperty("current").GetProperty("drrPercent").GetDecimal());
        Assert.Single(campaignRoot.GetProperty("byCampaign").EnumerateArray());
        Assert.Equal(2, campaignRoot.GetProperty("bySku").GetArrayLength());
    }

    private async Task SeedAssortmentDataAsync(string suffix, string category)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTimeOffset.UtcNow;
        var workspaceId = await TestWorkspaces.GetDevWorkspaceIdAsync(factory);
        scope.ServiceProvider.GetRequiredService<IWorkspaceContext>().EnterSystem(workspaceId);
        var wbAccount = Account.Create(Marketplace.Wb, $"s5a-wb-{suffix}", now, workspaceId: workspaceId);
        var ozonAccount = Account.Create(Marketplace.Ozon, $"s5a-ozon-{suffix}", now, workspaceId: workspaceId);
        db.Accounts.AddRange(wbAccount, ozonAccount);
        var skuA = $"S5A-{suffix}";
        var skuB = $"S5B-{suffix}";
        var skuC = $"S5C-{suffix}";
        var p1 = Product.Create(
            wbAccount.Id,
            Marketplace.Wb,
            $"wb-a-{suffix}",
            skuA,
            [],
            "Футболка",
            "Test",
            category,
            Utc(2024, 2, 1));
        var p2 = Product.Create(
            ozonAccount.Id,
            Marketplace.Ozon,
            $"ozon-b-{suffix}",
            skuB,
            [],
            "Кепка",
            "Test",
            category,
            Utc(2024, 3, 2));
        var p3 = Product.Create(
            wbAccount.Id,
            Marketplace.Wb,
            $"wb-c-{suffix}",
            skuC,
            [],
            "Шоппер",
            "Test",
            category,
            Utc(2024, 2, 1));
        db.Products.AddRange(p1, p2, p3);
        db.CostHistories.Add(CostHistory.Create(
            skuA,
            60m,
            20m,
            20m,
            new DateOnly(2024, 1, 1),
            "s5 test",
            null,
            now));
        db.CostHistories.Add(CostHistory.Create(
            skuB,
            30m,
            10m,
            10m,
            new DateOnly(2024, 1, 1),
            "s5 test",
            null,
            now));
        for (var day = 0; day < 4; day++)
        {
            AddSale(db, wbAccount.Id, p1.Id, skuA, $"S5A-S-{suffix}-{day}", Utc(2024, 3, 1 + day, 10), 1, 375m, now);
        }

        AddSale(db, ozonAccount.Id, p2.Id, skuB, $"S5B-S1-{suffix}", Utc(2024, 3, 2, 10), 2, 400m, now);
        AddSale(db, ozonAccount.Id, p2.Id, skuB, $"S5B-S2-{suffix}", Utc(2024, 3, 4, 10), -1, -200m, now, isStorno: true);
        db.StockSnapshots.Add(StockSnapshot.Create(wbAccount.Id, p1.Id, "Коледино", 10, Utc(2024, 3, 4, 20)));
        db.StockSnapshots.Add(StockSnapshot.Create(ozonAccount.Id, p2.Id, "FBO", 5, Utc(2024, 3, 4, 20)));
        db.StockSnapshots.Add(StockSnapshot.Create(wbAccount.Id, p3.Id, "Коледино", 7, Utc(2024, 3, 4, 20)));
        await db.SaveChangesAsync();
    }

    private async Task SeedStocksDataAsync(string suffix, string category)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTimeOffset.UtcNow;
        var workspaceId = await TestWorkspaces.GetDevWorkspaceIdAsync(factory);
        scope.ServiceProvider.GetRequiredService<IWorkspaceContext>().EnterSystem(workspaceId);
        var wbAccount = Account.Create(Marketplace.Wb, $"s5s-wb-{suffix}", now, workspaceId: workspaceId);
        var ozonAccount = Account.Create(Marketplace.Ozon, $"s5s-ozon-{suffix}", now, workspaceId: workspaceId);
        db.Accounts.AddRange(wbAccount, ozonAccount);
        var skuA = $"S5S-A-{suffix}";
        var skuB = $"S5S-B-{suffix}";
        var skuC = $"S5S-C-{suffix}";
        var skuD = $"S5S-D-{suffix}";
        var p1 = Product.Create(wbAccount.Id, Marketplace.Wb, $"wb-a-{suffix}", skuA, [], "Товар A", "Test", category, now);
        var p2 = Product.Create(wbAccount.Id, Marketplace.Wb, $"wb-b-{suffix}", skuB, [], "Товар B", "Test", category, now);
        var p3 = Product.Create(ozonAccount.Id, Marketplace.Ozon, $"oz-c-{suffix}", skuC, [], "Товар C", "Test", category, now);
        var p4 = Product.Create(wbAccount.Id, Marketplace.Wb, $"wb-d-{suffix}", skuD, [], "Товар D", "Test", category, now);
        db.Products.AddRange(p1, p2, p3, p4);
        db.CostHistories.Add(CostHistory.Create(skuA, 60m, 20m, 20m, new DateOnly(2024, 1, 1), "s5 test", null, now));
        db.CostHistories.Add(CostHistory.Create(skuC, 120m, 40m, 40m, new DateOnly(2024, 1, 1), "s5 test", null, now));

        AddSale(db, wbAccount.Id, p1.Id, skuA, $"S5S-A1-{suffix}", Utc(2024, 3, 1, 10), 3, 1500m, now);
        AddSale(db, wbAccount.Id, p1.Id, skuA, $"S5S-A2-{suffix}", Utc(2024, 3, 2, 10), 1, 500m, now);
        AddSale(db, wbAccount.Id, p1.Id, skuA, $"S5S-A3-{suffix}", Utc(2024, 3, 3, 10), -1, -500m, now, isStorno: true);
        AddSale(db, wbAccount.Id, p2.Id, skuB, $"S5S-B1-{suffix}", Utc(2024, 3, 1, 10), 1, 300m, now);
        AddSale(db, ozonAccount.Id, p3.Id, skuC, $"S5S-C1-{suffix}", Utc(2024, 3, 2, 10), 2, 200m, now);
        AddSale(db, wbAccount.Id, p4.Id, skuD, $"S5S-D1-{suffix}", Utc(2024, 3, 1, 10), 1, 100m, now);

        AddSnapshot(db, wbAccount.Id, p1.Id, "Коледино", 5, Utc(2024, 3, 1, 20));
        AddSnapshot(db, wbAccount.Id, p1.Id, "Коледино", 9, Utc(2024, 3, 1, 8));
        AddSnapshot(db, wbAccount.Id, p1.Id, "Казань", 2, Utc(2024, 3, 1, 20));
        AddSnapshot(db, wbAccount.Id, p1.Id, "Коледино", 10, Utc(2024, 3, 2, 8));
        AddSnapshot(db, wbAccount.Id, p1.Id, "Коледино", 0, Utc(2024, 3, 2, 20));
        AddSnapshot(db, wbAccount.Id, p1.Id, "Казань", 4, Utc(2024, 3, 2, 20));
        AddSnapshot(db, wbAccount.Id, p1.Id, "Коледино", 3, Utc(2024, 3, 3, 20));
        AddSnapshot(db, wbAccount.Id, p1.Id, "Казань", 0, Utc(2024, 3, 3, 20));

        AddSnapshot(db, wbAccount.Id, p2.Id, "Коледино", 0, Utc(2024, 3, 1, 20));
        AddSnapshot(db, wbAccount.Id, p2.Id, "Коледино", 0, Utc(2024, 3, 2, 20));
        AddSnapshot(db, wbAccount.Id, p2.Id, "Коледино", 2, Utc(2024, 3, 3, 20));

        AddSnapshot(db, ozonAccount.Id, p3.Id, "FBO", 1, Utc(2024, 3, 1, 20));
        AddSnapshot(db, ozonAccount.Id, p3.Id, "FBO", 1, Utc(2024, 3, 2, 20));
        AddSnapshot(db, ozonAccount.Id, p3.Id, "FBO", 1, Utc(2024, 3, 3, 20));
        await db.SaveChangesAsync();
    }

    private async Task SeedAdsDataAsync(string suffix, string category)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTimeOffset.UtcNow;
        var workspaceId = await TestWorkspaces.GetDevWorkspaceIdAsync(factory);
        scope.ServiceProvider.GetRequiredService<IWorkspaceContext>().EnterSystem(workspaceId);
        var wbAccount = Account.Create(Marketplace.Wb, $"s5ad-wb-{suffix}", now, workspaceId: workspaceId);
        var ozonAccount = Account.Create(Marketplace.Ozon, $"s5ad-ozon-{suffix}", now, workspaceId: workspaceId);
        db.Accounts.AddRange(wbAccount, ozonAccount);
        var skuA = $"S5AD-A-{suffix}";
        var skuB = $"S5AD-B-{suffix}";
        var skuC = $"S5AD-C-{suffix}";
        var p1 = Product.Create(wbAccount.Id, Marketplace.Wb, $"wb-a-{suffix}", skuA, [], "Футболка", "Test", category, now);
        var p2 = Product.Create(wbAccount.Id, Marketplace.Wb, $"wb-b-{suffix}", skuB, [], "Кепка", "Test", category, now);
        var p3 = Product.Create(ozonAccount.Id, Marketplace.Ozon, $"oz-c-{suffix}", skuC, [], "Худи", "Test", category, now);
        db.Products.AddRange(p1, p2, p3);

        AddSale(db, wbAccount.Id, p1.Id, skuA, $"S5AD-S1-{suffix}", Utc(2024, 3, 1, 10), 1, 1000m, now);
        AddSale(db, wbAccount.Id, p2.Id, skuB, $"S5AD-S2-{suffix}", Utc(2024, 3, 1, 10), 1, 300m, now);
        AddSale(db, ozonAccount.Id, p3.Id, skuC, $"S5AD-S3-{suffix}", Utc(2024, 3, 2, 10), 1, 500m, now);
        AddSale(db, wbAccount.Id, p1.Id, skuA, $"S5AD-P1-{suffix}", Utc(2024, 2, 28, 10), 1, 600m, now);
        AddSale(db, ozonAccount.Id, p3.Id, skuC, $"S5AD-P2-{suffix}", Utc(2024, 2, 29, 10), 1, 400m, now);

        db.AdStats.AddRange(
            AdStatDaily.Create(
                wbAccount.Id, Marketplace.Wb, new DateOnly(2024, 3, 1), "camp-1", "WB Поиск",
                p1.Id, $"wb-a-{suffix}", 1000, 20, 100m, 500m, 5, now),
            AdStatDaily.Create(
                wbAccount.Id, Marketplace.Wb, new DateOnly(2024, 3, 2), "camp-1", "WB Поиск",
                p1.Id, $"wb-a-{suffix}", 500, 10, 50m, 250m, 2, now),
            AdStatDaily.Create(
                wbAccount.Id, Marketplace.Wb, new DateOnly(2024, 3, 1), "camp-1", "WB Поиск",
                p2.Id, $"wb-b-{suffix}", 500, 10, 50m, 100m, 1, now),
            AdStatDaily.Create(
                wbAccount.Id, Marketplace.Wb, new DateOnly(2024, 3, 2), "camp-2", "WB Авто",
                null, null, 400, 8, 40m, 0m, 0, now),
            AdStatDaily.Create(
                ozonAccount.Id, Marketplace.Ozon, new DateOnly(2024, 3, 1), "camp-o1", "Ozon Performance",
                p3.Id, $"oz-c-{suffix}", 1000, 50, 200m, 600m, 4, now),
            AdStatDaily.Create(
                wbAccount.Id, Marketplace.Wb, new DateOnly(2024, 2, 28), "camp-1", "WB Поиск",
                p1.Id, $"wb-a-{suffix}", 800, 16, 80m, 400m, 4, now),
            AdStatDaily.Create(
                ozonAccount.Id, Marketplace.Ozon, new DateOnly(2024, 2, 28), "camp-o1", "Ozon Performance",
                p3.Id, $"oz-c-{suffix}", 600, 30, 100m, 300m, 2, now));
        await db.SaveChangesAsync();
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
        DateTimeOffset now,
        bool isStorno = false)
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

    private static void AddSnapshot(
        AppDbContext db,
        Guid accountId,
        Guid productId,
        string warehouse,
        int quantity,
        DateTimeOffset capturedAt)
        => db.StockSnapshots.Add(StockSnapshot.Create(
            accountId,
            productId,
            warehouse,
            quantity,
            capturedAt));

    private static async Task AssertBadRequestAsync(
        HttpClient client,
        string url,
        string expectedTitle)
    {
        using var response = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(expectedTitle, document.RootElement.GetProperty("title").GetString());
    }

    private static DateTimeOffset Utc(int year, int month, int day, int hour = 0)
        => new(year, month, day, hour, 0, 0, TimeSpan.Zero);
}
