using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Ads;
using MpAnalytics.Core.Analytics;
using MpAnalytics.Core.Catalog;
using MpAnalytics.Core.Costs;
using MpAnalytics.Core.Orders;
using MpAnalytics.Core.Sales;
using MpAnalytics.Core.Workspaces;
using MpAnalytics.Infrastructure.Persistence;
using MpAnalytics.IntegrationTests.Ozon;

namespace MpAnalytics.IntegrationTests.Dashboard;

[Collection(ApiTestGroup.Name)]
public sealed class AdvancedDashboardEndpointsTests(ApiFactory factory)
{
    private static readonly string[] Paths =
    [
        "/api/v1/dashboard/funnel",
        "/api/v1/dashboard/reviews",
        "/api/v1/dashboard/search",
        "/api/v1/dashboard/finance",
        "/api/v1/dashboard/supplies",
        "/api/v1/dashboard/prices",
    ];

    [Fact]
    public async Task AdvancedDashboards_WithoutToken_ReturnUnauthorized()
    {
        using var client = factory.CreateClient();

        foreach (var path in Paths)
        {
            using var response = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        }
    }

    [Fact]
    public async Task AdvancedDashboards_ValidateQueryParameters()
    {
        using var client = await OzonTestApi.CreateAuthorizedClientAsync(factory);
        var longCategory = new string('c', 300);
        var longSku = new string('s', 200);
        var longWarehouse = new string('w', 300);

        await AssertBadRequestAsync(client, "/api/v1/dashboard/funnel?from=bad", "Некорректная дата");
        await AssertBadRequestAsync(
            client,
            "/api/v1/dashboard/reviews?marketplace=ym",
            "Неизвестный маркетплейс");
        await AssertBadRequestAsync(
            client,
            "/api/v1/dashboard/search?from=2026-12-02&to=2026-12-01",
            "Некорректный период");
        await AssertBadRequestAsync(
            client,
            "/api/v1/dashboard/finance?from=2025-01-01&to=2026-01-02",
            "Слишком большой период");
        foreach (var path in new[]
                 {
                     "/api/v1/dashboard/funnel",
                     "/api/v1/dashboard/reviews",
                     "/api/v1/dashboard/search",
                     "/api/v1/dashboard/finance",
                     "/api/v1/dashboard/prices",
                 })
        {
            await AssertBadRequestAsync(
                client,
                $"{path}?category={longCategory}",
                "Слишком длинное значение фильтра");
            await AssertBadRequestAsync(
                client,
                $"{path}?sku={longSku}",
                "Слишком длинное значение фильтра");
        }

        await AssertBadRequestAsync(
            client,
            $"/api/v1/dashboard/supplies?warehouse={longWarehouse}",
            "Слишком длинное значение фильтра");
    }

    [Fact]
    public async Task AdvancedDashboards_EmptyPeriods_ReturnZeroedResponses()
    {
        using var client = await OzonTestApi.CreateAuthorizedClientAsync(factory);
        var suffix = Guid.NewGuid().ToString("N");
        var missingCategory = $"missing-{suffix}";
        var missingWarehouse = $"missing-wh-{suffix}";

        using (var funnelResponse = await client.GetAsync(
                   $"/api/v1/dashboard/funnel?from=2020-01-01&to=2020-01-02&category={missingCategory}"))
        {
            Assert.Equal(HttpStatusCode.OK, funnelResponse.StatusCode);
            using var document = JsonDocument.Parse(await funnelResponse.Content.ReadAsStringAsync());
            var root = document.RootElement.Clone();
            Assert.Equal("2019-12-30", root.GetProperty("previousFrom").GetString());
            Assert.Equal("2019-12-31", root.GetProperty("previousTo").GetString());
            Assert.Equal(0, root.GetProperty("current").GetProperty("views").GetInt32());
            Assert.Equal(JsonValueKind.Null, root.GetProperty("current").GetProperty("overallConversionPercent").ValueKind);
            Assert.Equal(2, root.GetProperty("series").GetArrayLength());
            Assert.Empty(root.GetProperty("bySku").EnumerateArray());
        }

        using (var reviewsResponse = await client.GetAsync(
                   $"/api/v1/dashboard/reviews?from=2020-01-01&to=2020-01-02&category={missingCategory}"))
        {
            Assert.Equal(HttpStatusCode.OK, reviewsResponse.StatusCode);
            using var document = JsonDocument.Parse(await reviewsResponse.Content.ReadAsStringAsync());
            var root = document.RootElement.Clone();
            Assert.Equal(0, root.GetProperty("current").GetProperty("reviewCount").GetInt32());
            Assert.Equal(JsonValueKind.Null, root.GetProperty("current").GetProperty("averageRating").ValueKind);
            Assert.Equal(0, root.GetProperty("distribution").GetProperty("five").GetInt32());
            Assert.Equal(2, root.GetProperty("series").GetArrayLength());
            Assert.Empty(root.GetProperty("themes").EnumerateArray());
            Assert.Empty(root.GetProperty("recentSamples").EnumerateArray());
        }

        using (var searchResponse = await client.GetAsync(
                   $"/api/v1/dashboard/search?from=2020-01-01&to=2020-01-02&category={missingCategory}"))
        {
            Assert.Equal(HttpStatusCode.OK, searchResponse.StatusCode);
            using var document = JsonDocument.Parse(await searchResponse.Content.ReadAsStringAsync());
            var root = document.RootElement.Clone();
            var current = root.GetProperty("current");
            Assert.Equal(0, current.GetProperty("uniqueQueries").GetInt32());
            Assert.Equal(JsonValueKind.Null, current.GetProperty("ctrPercent").ValueKind);
            Assert.Equal(2, root.GetProperty("series").GetArrayLength());
            Assert.Empty(root.GetProperty("topQueries").EnumerateArray());
        }

        using (var financeResponse = await client.GetAsync(
                   $"/api/v1/dashboard/finance?from=2020-01-01&to=2020-01-02&category={missingCategory}"))
        {
            Assert.Equal(HttpStatusCode.OK, financeResponse.StatusCode);
            using var document = JsonDocument.Parse(await financeResponse.Content.ReadAsStringAsync());
            var root = document.RootElement.Clone();
            Assert.Equal(0m, root.GetProperty("current").GetProperty("revenue").GetDecimal());
            Assert.Equal(0m, root.GetProperty("current").GetProperty("contributionMargin").GetDecimal());
            Assert.Equal(JsonValueKind.Null, root.GetProperty("current").GetProperty("contributionMarginPercent").ValueKind);
            Assert.Equal("unavailable", root.GetProperty("reconciliation").GetProperty("status").GetString());
            Assert.Equal(0m, root.GetProperty("reconciliation").GetProperty("difference").GetDecimal());
            Assert.Equal(2, root.GetProperty("series").GetArrayLength());
            Assert.Empty(root.GetProperty("operations").EnumerateArray());
        }

        using (var suppliesResponse = await client.GetAsync(
                   $"/api/v1/dashboard/supplies?from=2020-01-01&to=2020-01-02&warehouse={missingWarehouse}"))
        {
            Assert.Equal(HttpStatusCode.OK, suppliesResponse.StatusCode);
            using var document = JsonDocument.Parse(await suppliesResponse.Content.ReadAsStringAsync());
            var root = document.RootElement.Clone();
            Assert.Equal(0, root.GetProperty("current").GetProperty("supplyCount").GetInt32());
            Assert.Equal(JsonValueKind.Null, root.GetProperty("current").GetProperty("acceptanceRatePercent").ValueKind);
            Assert.Equal(2, root.GetProperty("series").GetArrayLength());
            Assert.Empty(root.GetProperty("supplies").EnumerateArray());
        }

        using (var pricesResponse = await client.GetAsync(
                   $"/api/v1/dashboard/prices?from=2020-01-01&to=2020-01-02&category={missingCategory}"))
        {
            Assert.Equal(HttpStatusCode.OK, pricesResponse.StatusCode);
            using var document = JsonDocument.Parse(await pricesResponse.Content.ReadAsStringAsync());
            var root = document.RootElement.Clone();
            Assert.False(root.GetProperty("competitorDataAvailable").GetBoolean());
            Assert.Equal(0, root.GetProperty("totals").GetProperty("productsCount").GetInt32());
            Assert.Equal(JsonValueKind.Null, root.GetProperty("totals").GetProperty("averageOwnPrice").ValueKind);
            Assert.Equal(2, root.GetProperty("series").GetArrayLength());
            Assert.Empty(root.GetProperty("products").EnumerateArray());
        }
    }

    [Fact]
    public async Task AdvancedDashboards_ControlledDataset_MapsMetricsAndFilters()
    {
        var suffix = Guid.NewGuid().ToString("N");
        var category = $"adv-{suffix}";
        var skuA = $"ADV-A-{suffix}";
        var skuB = $"ADV-B-{suffix}";
        await SeedControlledDataAsync(suffix, category, skuA, skuB);
        using var client = await OzonTestApi.CreateAuthorizedClientAsync(factory);

        using (var response = await client.GetAsync(
                   $"/api/v1/dashboard/funnel?from=2024-03-01&to=2024-03-02&category={category}"))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = document.RootElement.Clone();
            var current = root.GetProperty("current");
            Assert.Equal(1500, current.GetProperty("views").GetInt32());
            Assert.Equal(250, current.GetProperty("addToCart").GetInt32());
            Assert.Equal(70, current.GetProperty("orders").GetInt32());
            Assert.Equal(55, current.GetProperty("buyouts").GetInt32());
            Assert.Equal(16.67m, current.GetProperty("viewToCartPercent").GetDecimal());
            Assert.Equal(28.00m, current.GetProperty("cartToOrderPercent").GetDecimal());
            Assert.Equal(78.57m, current.GetProperty("orderToBuyoutPercent").GetDecimal());
            Assert.Equal(3.67m, current.GetProperty("overallConversionPercent").GetDecimal());
            Assert.Equal(400, root.GetProperty("previous").GetProperty("views").GetInt32());
            Assert.Equal(2, root.GetProperty("series").GetArrayLength());
            Assert.Equal(2, root.GetProperty("bySku").GetArrayLength());
            Assert.Contains(category, root.GetProperty("categories").EnumerateArray().Select(item => item.GetString()));

            using var skuResponse = await client.GetAsync(
                $"/api/v1/dashboard/funnel?from=2024-03-01&to=2024-03-02&category={category}&sku={skuA}");
            using var skuDocument = JsonDocument.Parse(await skuResponse.Content.ReadAsStringAsync());
            var skuRoot = skuDocument.RootElement.Clone();
            Assert.Equal(1000, skuRoot.GetProperty("current").GetProperty("views").GetInt32());
            Assert.Single(skuRoot.GetProperty("bySku").EnumerateArray());
        }

        using (var response = await client.GetAsync(
                   $"/api/v1/dashboard/reviews?from=2024-03-01&to=2024-03-02&category={category}"))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = document.RootElement.Clone();
            var current = root.GetProperty("current");
            Assert.Equal(3, current.GetProperty("reviewCount").GetInt32());
            Assert.Equal(3.33m, current.GetProperty("averageRating").GetDecimal());
            Assert.Equal(2, current.GetProperty("positiveCount").GetInt32());
            Assert.Equal(1, current.GetProperty("negativeCount").GetInt32());
            Assert.Equal(0, current.GetProperty("neutralCount").GetInt32());
            Assert.Equal(66.67m, current.GetProperty("positivePercent").GetDecimal());
            Assert.Equal(33.33m, current.GetProperty("negativePercent").GetDecimal());
            Assert.Equal(66.67m, current.GetProperty("responseRatePercent").GetDecimal());
            Assert.Equal(1.50m, current.GetProperty("averageResponseHours").GetDecimal());
            Assert.Equal(2, current.GetProperty("questionCount").GetInt32());
            Assert.Equal(1, current.GetProperty("answeredQuestionCount").GetInt32());
            Assert.Equal(50.00m, current.GetProperty("questionAnswerRatePercent").GetDecimal());
            Assert.Equal(1, root.GetProperty("previous").GetProperty("reviewCount").GetInt32());
            Assert.Equal(3.00m, root.GetProperty("previous").GetProperty("averageRating").GetDecimal());
            Assert.Equal(1, root.GetProperty("distribution").GetProperty("five").GetInt32());
            Assert.Equal(1, root.GetProperty("distribution").GetProperty("four").GetInt32());
            Assert.Equal(0, root.GetProperty("distribution").GetProperty("three").GetInt32());
            Assert.Equal(1, root.GetProperty("distribution").GetProperty("one").GetInt32());
            var themes = root.GetProperty("themes").EnumerateArray().ToList();
            Assert.Contains(themes, theme =>
                theme.GetProperty("theme").GetString() == "negative_delivery"
                && theme.GetProperty("count").GetInt32() == 1);
            Assert.Contains(themes, theme =>
                theme.GetProperty("theme").GetString() == "negative_packaging"
                && theme.GetProperty("count").GetInt32() == 1);
            var samples = root.GetProperty("recentSamples").EnumerateArray().ToList();
            Assert.NotEmpty(samples);
            Assert.All(samples, sample =>
                Assert.DoesNotContain("@example.com", sample.GetProperty("snippet").GetString(), StringComparison.OrdinalIgnoreCase));
            Assert.Equal(2, root.GetProperty("series").GetArrayLength());
            Assert.Equal(2, root.GetProperty("bySku").GetArrayLength());
        }

        using (var response = await client.GetAsync(
                   $"/api/v1/dashboard/search?from=2024-03-01&to=2024-03-02&category={category}"))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = document.RootElement.Clone();
            var current = root.GetProperty("current");
            Assert.Equal(2, current.GetProperty("uniqueQueries").GetInt32());
            Assert.Equal(1500, current.GetProperty("impressions").GetInt32());
            Assert.Equal(75, current.GetProperty("clicks").GetInt32());
            Assert.Equal(2, current.GetProperty("orders").GetInt32());
            Assert.Equal(2900m, current.GetProperty("revenue").GetDecimal());
            Assert.Equal(5.00m, current.GetProperty("ctrPercent").GetDecimal());
            Assert.Equal(2.67m, current.GetProperty("clickToOrderPercent").GetDecimal());
            Assert.Equal(100.00m, current.GetProperty("orderSharePercent").GetDecimal());
            Assert.Equal(3.67m, current.GetProperty("averagePosition").GetDecimal());
            Assert.Equal(100.00m, root.GetProperty("previous").GetProperty("orderSharePercent").GetDecimal());
            var topQueries = root.GetProperty("topQueries").EnumerateArray().ToList();
            Assert.Equal(2, topQueries.Count);
            Assert.Equal("футболка оверсайз", topQueries[0].GetProperty("queryText").GetString());
            Assert.Equal(3.00m, topQueries[0].GetProperty("averagePosition").GetDecimal());
            Assert.Equal(2, root.GetProperty("bySku").GetArrayLength());
            Assert.Equal(2, root.GetProperty("series").GetArrayLength());
        }

        using (var response = await client.GetAsync(
                   $"/api/v1/dashboard/finance?from=2024-03-01&to=2024-03-02&category={category}"))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = document.RootElement.Clone();
            var current = root.GetProperty("current");
            Assert.Equal(1500m, current.GetProperty("revenue").GetDecimal());
            Assert.Equal(300m, current.GetProperty("commission").GetDecimal());
            Assert.Equal(80m, current.GetProperty("logistics").GetDecimal());
            Assert.Equal(10m, current.GetProperty("storage").GetDecimal());
            Assert.Equal(15m, current.GetProperty("acquiring").GetDecimal());
            Assert.Equal(20m, current.GetProperty("penalties").GetDecimal());
            Assert.Equal(5m, current.GetProperty("deductions").GetDecimal());
            Assert.Equal(3m, current.GetProperty("otherDeductions").GetDecimal());
            Assert.Equal(433m, current.GetProperty("totalDeductions").GetDecimal());
            Assert.Equal(1067m, current.GetProperty("netRevenue").GetDecimal());
            Assert.Equal(0m, current.GetProperty("payouts").GetDecimal());
            Assert.Equal(120m, current.GetProperty("cogs").GetDecimal());
            Assert.Equal(150m, current.GetProperty("ads").GetDecimal());
            Assert.Equal(797m, current.GetProperty("contributionMargin").GetDecimal());
            Assert.Equal(53.13m, current.GetProperty("contributionMarginPercent").GetDecimal());
            Assert.Equal(1500m, current.GetProperty("gmvOrdered").GetDecimal());
            Assert.Equal(1500m, current.GetProperty("gmvBought").GetDecimal());
            Assert.Equal(2, current.GetProperty("ordersCount").GetInt32());
            Assert.Equal(2, current.GetProperty("buyouts").GetInt32());
            Assert.Equal(3, current.GetProperty("unitsBought").GetInt32());
            Assert.Equal(0, current.GetProperty("unitsWithoutCost").GetInt32());
            Assert.Equal(11, current.GetProperty("operationsCount").GetInt32());

            var previous = root.GetProperty("previous");
            Assert.Equal(400m, previous.GetProperty("revenue").GetDecimal());
            Assert.Equal(230m, previous.GetProperty("contributionMargin").GetDecimal());
            Assert.Equal(57.50m, previous.GetProperty("contributionMarginPercent").GetDecimal());

            var reconciliation = root.GetProperty("reconciliation");
            Assert.Equal("matched", reconciliation.GetProperty("status").GetString());
            Assert.Equal(2, reconciliation.GetProperty("ordersCount").GetInt32());
            Assert.Equal(2, reconciliation.GetProperty("financeOrdersCount").GetInt32());
            Assert.Equal(0m, reconciliation.GetProperty("difference").GetDecimal());
            Assert.Equal("matched", root.GetProperty("previousReconciliation").GetProperty("status").GetString());
            Assert.Equal(2, root.GetProperty("series").GetArrayLength());
            Assert.Equal(8, root.GetProperty("byOperationType").GetArrayLength());
            Assert.Equal(2, root.GetProperty("bySku").GetArrayLength());
            Assert.Equal(11, root.GetProperty("operations").GetArrayLength());
            var skuRows = root.GetProperty("bySku").EnumerateArray().ToList();
            var skuRowA = skuRows.Single(row => row.GetProperty("vendorCode").GetString() == skuA);
            Assert.Equal(697m, skuRowA.GetProperty("netRevenue").GetDecimal());
            Assert.Equal(497m, skuRowA.GetProperty("contributionMargin").GetDecimal());
            Assert.Equal(49.70m, skuRowA.GetProperty("contributionMarginPercent").GetDecimal());
            Assert.Equal(248.50m, skuRowA.GetProperty("contributionPerUnit").GetDecimal());
            var skuRowB = skuRows.Single(row => row.GetProperty("vendorCode").GetString() == skuB);
            Assert.Equal(300m, skuRowB.GetProperty("contributionMargin").GetDecimal());
            Assert.Equal(60.00m, skuRowB.GetProperty("contributionMarginPercent").GetDecimal());
            var saleOperation = root.GetProperty("operations").EnumerateArray()
                .Single(row => row.GetProperty("orderNumber").GetString() == "ORD-1"
                    && row.GetProperty("operationType").GetString() == "sale");
            Assert.Equal("sale", saleOperation.GetProperty("operationType").GetString());
            Assert.Equal(1000m, saleOperation.GetProperty("amount").GetDecimal());

            using var skuResponse = await client.GetAsync(
                $"/api/v1/dashboard/finance?from=2024-03-01&to=2024-03-02&category={category}&sku={skuB}");
            using var skuDocument = JsonDocument.Parse(await skuResponse.Content.ReadAsStringAsync());
            var skuRoot = skuDocument.RootElement.Clone();
            Assert.Equal(500m, skuRoot.GetProperty("current").GetProperty("revenue").GetDecimal());
            Assert.Single(skuRoot.GetProperty("bySku").EnumerateArray());
            Assert.Equal("matched", skuRoot.GetProperty("reconciliation").GetProperty("status").GetString());
        }

        using (var response = await client.GetAsync(
                   $"/api/v1/dashboard/supplies?from=2024-03-01&to=2024-03-02&marketplace=wb"))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = document.RootElement.Clone();
            var current = root.GetProperty("current");
            Assert.Equal(2, current.GetProperty("supplyCount").GetInt32());
            Assert.Equal(150, current.GetProperty("plannedUnits").GetInt32());
            Assert.Equal(95, current.GetProperty("acceptedUnits").GetInt32());
            Assert.Equal(5, current.GetProperty("rejectedUnits").GetInt32());
            Assert.Equal(55, current.GetProperty("discrepancyUnits").GetInt32());
            Assert.Equal(1, current.GetProperty("acceptedSupplyCount").GetInt32());
            Assert.Equal(1, current.GetProperty("onTimeSupplyCount").GetInt32());
            Assert.Equal(63.33m, current.GetProperty("acceptanceRatePercent").GetDecimal());
            Assert.Equal(100.00m, current.GetProperty("onTimePercent").GetDecimal());
            Assert.Equal(0.96m, current.GetProperty("averageAcceptanceDays").GetDecimal());
            Assert.Equal(1, root.GetProperty("previous").GetProperty("supplyCount").GetInt32());
            Assert.Equal(2, root.GetProperty("series").GetArrayLength());
            Assert.Equal(2, root.GetProperty("byStatus").GetArrayLength());
            Assert.Equal(2, root.GetProperty("byWarehouse").GetArrayLength());
            Assert.Equal(2, root.GetProperty("supplies").GetArrayLength());
            Assert.Contains("Коледино", root.GetProperty("warehouses").EnumerateArray().Select(item => item.GetString()));

            using var warehouseResponse = await client.GetAsync(
                $"/api/v1/dashboard/supplies?from=2024-03-01&to=2024-03-02&marketplace=wb&warehouse=Казань");
            using var warehouseDocument = JsonDocument.Parse(await warehouseResponse.Content.ReadAsStringAsync());
            var warehouseRoot = warehouseDocument.RootElement.Clone();
            Assert.Equal(1, warehouseRoot.GetProperty("current").GetProperty("supplyCount").GetInt32());
            Assert.Equal(50, warehouseRoot.GetProperty("current").GetProperty("plannedUnits").GetInt32());
            Assert.Single(warehouseRoot.GetProperty("supplies").EnumerateArray());
        }

        using (var response = await client.GetAsync(
                   $"/api/v1/dashboard/prices?from=2024-03-01&to=2024-03-02&category={category}"))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = document.RootElement.Clone();
            Assert.True(root.GetProperty("competitorDataAvailable").GetBoolean());
            var totals = root.GetProperty("totals");
            Assert.Equal(2, totals.GetProperty("productsCount").GetInt32());
            Assert.Equal(1, totals.GetProperty("productsWithCompetitorData").GetInt32());
            Assert.Equal(2, totals.GetProperty("productsWithOwnPrice").GetInt32());
            Assert.Equal(700m, totals.GetProperty("averageOwnPrice").GetDecimal());
            Assert.Equal(5m, totals.GetProperty("averageDiscountPercent").GetDecimal());
            Assert.Equal(500m, totals.GetProperty("averageCompetitorPrice").GetDecimal());
            Assert.Equal(100m, totals.GetProperty("averagePriceIndexPercent").GetDecimal());
            Assert.Equal(1, totals.GetProperty("equalCount").GetInt32());
            Assert.Equal(0, totals.GetProperty("cheaperCount").GetInt32());
            Assert.Equal(0, totals.GetProperty("moreExpensiveCount").GetInt32());
            Assert.Equal(2, root.GetProperty("competitors").GetArrayLength());
            Assert.Equal(2, root.GetProperty("series").GetArrayLength());
            var products = root.GetProperty("products").EnumerateArray().ToList();
            Assert.Equal(2, products.Count);
            Assert.Equal("equal", products[0].GetProperty("status").GetString());
            Assert.Equal("Конкурент 1", products[0].GetProperty("cheapestCompetitorName").GetString());
            Assert.Equal(400m, products[0].GetProperty("competitorMinPrice").GetDecimal());
            Assert.Equal(500m, products[0].GetProperty("competitorAveragePrice").GetDecimal());
            Assert.Equal(600m, products[0].GetProperty("competitorMaxPrice").GetDecimal());
            Assert.Equal(100m, products[0].GetProperty("priceIndexPercent").GetDecimal());
            Assert.Equal(2, products[0].GetProperty("competitorCount").GetInt32());
            Assert.Equal("no_data", products[1].GetProperty("status").GetString());
            Assert.Equal(0, products[1].GetProperty("competitorCount").GetInt32());

            using var wbResponse = await client.GetAsync(
                $"/api/v1/dashboard/prices?from=2024-03-01&to=2024-03-02&category={category}&marketplace=wb");
            using var wbDocument = JsonDocument.Parse(await wbResponse.Content.ReadAsStringAsync());
            var wbRoot = wbDocument.RootElement.Clone();
            Assert.False(wbRoot.GetProperty("competitorDataAvailable").GetBoolean());
            Assert.Equal(1, wbRoot.GetProperty("totals").GetProperty("productsCount").GetInt32());
            Assert.Empty(wbRoot.GetProperty("competitors").EnumerateArray());
        }
    }

    private async Task SeedControlledDataAsync(
        string suffix,
        string category,
        string skuA,
        string skuB)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTimeOffset.UtcNow;
        var workspaceId = await TestWorkspaces.GetDevWorkspaceIdAsync(factory);
        scope.ServiceProvider.GetRequiredService<IWorkspaceContext>().EnterSystem(workspaceId);
        var wbAccount = Account.Create(Marketplace.Wb, $"adv-wb-{suffix}", now, workspaceId: workspaceId);
        var ozonAccount = Account.Create(Marketplace.Ozon, $"adv-ozon-{suffix}", now, workspaceId: workspaceId);
        db.Accounts.AddRange(wbAccount, ozonAccount);

        var wbProduct = Product.Create(
            wbAccount.Id,
            Marketplace.Wb,
            $"wb-{suffix}",
            skuA,
            [],
            "Футболка",
            "Test",
            category,
            now);
        var ozonProduct = Product.Create(
            ozonAccount.Id,
            Marketplace.Ozon,
            $"ozon-{suffix}",
            skuB,
            [],
            "Кепка",
            "Test",
            category,
            now);
        db.Products.AddRange(wbProduct, ozonProduct);
        db.CostHistories.Add(CostHistory.Create(
            skuA,
            50m,
            0m,
            0m,
            new DateOnly(2024, 1, 1),
            "adv test",
            null,
            now));
        db.CostHistories.Add(CostHistory.Create(
            skuB,
            20m,
            0m,
            0m,
            new DateOnly(2024, 1, 1),
            "adv test",
            null,
            now));

        AddOrder(db, wbAccount.Id, wbProduct.Id, skuA, "ORD-1", Utc(2024, 3, 1, 10), 2, 1000m, now);
        AddOrder(db, ozonAccount.Id, ozonProduct.Id, skuB, "ORD-2", Utc(2024, 3, 2, 10), 1, 500m, now);
        AddOrder(db, wbAccount.Id, wbProduct.Id, skuA, "ORD-PREV", Utc(2024, 2, 28, 10), 1, 400m, now);
        AddSale(db, wbAccount.Id, wbProduct.Id, skuA, "ADV-S-B-1", Utc(2024, 3, 1, 11), 2, 1000m, now);
        AddSale(db, ozonAccount.Id, ozonProduct.Id, skuB, "ADV-S-B-2", Utc(2024, 3, 2, 11), 1, 500m, now);
        AddSale(db, wbAccount.Id, wbProduct.Id, skuA, "ADV-S-B-PREV", Utc(2024, 2, 28, 11), 1, 400m, now);

        db.AdStats.AddRange(
            AdStatDaily.Create(
                wbAccount.Id, Marketplace.Wb, new DateOnly(2024, 3, 1), "adv-c1", "WB",
                wbProduct.Id, $"wb-{suffix}", 1000, 20, 100m, 400m, 2, now),
            AdStatDaily.Create(
                ozonAccount.Id, Marketplace.Ozon, new DateOnly(2024, 3, 2), "adv-c2", "Ozon",
                ozonProduct.Id, $"ozon-{suffix}", 500, 10, 50m, 200m, 1, now),
            AdStatDaily.Create(
                wbAccount.Id, Marketplace.Wb, new DateOnly(2024, 2, 28), "adv-c1", "WB",
                wbProduct.Id, $"wb-{suffix}", 200, 5, 20m, 100m, 1, now));

        db.FunnelDaily.AddRange(
            FunnelDaily.Create(
                wbAccount.Id, Marketplace.Wb, new DateOnly(2024, 3, 1), wbProduct.Id,
                $"wb-{suffix}", skuA, "Футболка", category, 1000, 200, 50, 40, now),
            FunnelDaily.Create(
                ozonAccount.Id, Marketplace.Ozon, new DateOnly(2024, 3, 2), ozonProduct.Id,
                $"ozon-{suffix}", skuB, "Кепка", category, 500, 50, 20, 15, now),
            FunnelDaily.Create(
                wbAccount.Id, Marketplace.Wb, new DateOnly(2024, 2, 28), wbProduct.Id,
                $"wb-{suffix}", skuA, "Футболка", category, 400, 80, 20, 10, now));

        db.Reviews.AddRange(
            CustomerReview.Create(
                wbAccount.Id, Marketplace.Wb, $"rev-1-{suffix}", wbProduct.Id,
                $"wb-{suffix}", skuA, "Футболка", category, 1,
                "Ужасная доставка: курьер опоздал, помятая упаковка. test@example.com",
                Utc(2024, 3, 1, 12), Utc(2024, 3, 1, 14), now),
            CustomerReview.Create(
                wbAccount.Id, Marketplace.Wb, $"rev-2-{suffix}", wbProduct.Id,
                $"wb-{suffix}", skuA, "Футболка", category, 5,
                "Отличное качество, быстрая доставка",
                Utc(2024, 3, 2, 12), null, now),
            CustomerReview.Create(
                ozonAccount.Id, Marketplace.Ozon, $"rev-3-{suffix}", ozonProduct.Id,
                $"ozon-{suffix}", skuB, "Кепка", category, 4,
                "Хорошо",
                Utc(2024, 3, 2, 15), Utc(2024, 3, 2, 16), now),
            CustomerReview.Create(
                wbAccount.Id, Marketplace.Wb, $"rev-prev-{suffix}", wbProduct.Id,
                $"wb-{suffix}", skuA, "Футболка", category, 3,
                "Нормально",
                Utc(2024, 2, 28, 12), null, now));
        db.Questions.AddRange(
            CustomerQuestion.Create(
                wbAccount.Id, Marketplace.Wb, $"q-1-{suffix}", wbProduct.Id,
                $"wb-{suffix}", skuA, "Футболка", category, "Какой размер?",
                Utc(2024, 3, 1, 12), Utc(2024, 3, 1, 13), now),
            CustomerQuestion.Create(
                ozonAccount.Id, Marketplace.Ozon, $"q-2-{suffix}", ozonProduct.Id,
                $"ozon-{suffix}", skuB, "Кепка", category, "Есть ли доставка?",
                Utc(2024, 3, 2, 12), null, now));

        db.SearchQueriesDaily.AddRange(
            SearchQueryDaily.Create(
                wbAccount.Id, Marketplace.Wb, new DateOnly(2024, 3, 1), "футболка оверсайз",
                wbProduct.Id, $"wb-{suffix}", skuA, "Футболка", category, 3, 1000, 50, 1, 2000m, now),
            SearchQueryDaily.Create(
                ozonAccount.Id, Marketplace.Ozon, new DateOnly(2024, 3, 2), "кепка летняя",
                ozonProduct.Id, $"ozon-{suffix}", skuB, "Кепка", category, 5, 500, 25, 1, 900m, now),
            SearchQueryDaily.Create(
                wbAccount.Id, Marketplace.Wb, new DateOnly(2024, 2, 28), "футболка оверсайз",
                wbProduct.Id, $"wb-{suffix}", skuA, "Футболка", category, 4, 200, 10, 1, 400m, now));

        db.FinanceOperations.AddRange(
            FinanceOperation.Create(
                wbAccount.Id, Marketplace.Wb, $"fin-s1-{suffix}", Utc(2024, 3, 1, 10),
                "sale", "ORD-1", wbProduct.Id, $"wb-{suffix}", skuA, "Футболка", category,
                1000m, null, now),
            FinanceOperation.Create(
                wbAccount.Id, Marketplace.Wb, $"fin-c1-{suffix}", Utc(2024, 3, 1, 10),
                "commission", "ORD-1", wbProduct.Id, $"wb-{suffix}", skuA, "Футболка", category,
                200m, null, now),
            FinanceOperation.Create(
                wbAccount.Id, Marketplace.Wb, $"fin-l1-{suffix}", Utc(2024, 3, 1, 10),
                "logistics", "ORD-1", wbProduct.Id, $"wb-{suffix}", skuA, "Футболка", category,
                50m, null, now),
            FinanceOperation.Create(
                wbAccount.Id, Marketplace.Wb, $"fin-st1-{suffix}", Utc(2024, 3, 1, 10),
                "storage", null, wbProduct.Id, $"wb-{suffix}", skuA, "Футболка", category,
                10m, null, now),
            FinanceOperation.Create(
                wbAccount.Id, Marketplace.Wb, $"fin-a1-{suffix}", Utc(2024, 3, 1, 10),
                "acquiring", "ORD-1", wbProduct.Id, $"wb-{suffix}", skuA, "Футболка", category,
                15m, null, now),
            FinanceOperation.Create(
                wbAccount.Id, Marketplace.Wb, $"fin-p1-{suffix}", Utc(2024, 3, 1, 10),
                "penalty", null, wbProduct.Id, $"wb-{suffix}", skuA, "Футболка", category,
                20m, null, now),
            FinanceOperation.Create(
                wbAccount.Id, Marketplace.Wb, $"fin-d1-{suffix}", Utc(2024, 3, 1, 10),
                "deduction", null, wbProduct.Id, $"wb-{suffix}", skuA, "Футболка", category,
                5m, null, now),
            FinanceOperation.Create(
                wbAccount.Id, Marketplace.Wb, $"fin-o1-{suffix}", Utc(2024, 3, 1, 10),
                "other", null, wbProduct.Id, $"wb-{suffix}", skuA, "Футболка", category,
                3m, null, now),
            FinanceOperation.Create(
                wbAccount.Id, Marketplace.Wb, $"fin-pay1-{suffix}", Utc(2024, 3, 1, 10),
                "payout", null, null, null, null, null, null, 800m, null, now),
            FinanceOperation.Create(
                ozonAccount.Id, Marketplace.Ozon, $"fin-s2-{suffix}", Utc(2024, 3, 2, 10),
                "sale", "ORD-2", ozonProduct.Id, $"ozon-{suffix}", skuB, "Кепка", category,
                500m, null, now),
            FinanceOperation.Create(
                ozonAccount.Id, Marketplace.Ozon, $"fin-c2-{suffix}", Utc(2024, 3, 2, 10),
                "commission", "ORD-2", ozonProduct.Id, $"ozon-{suffix}", skuB, "Кепка", category,
                100m, null, now),
            FinanceOperation.Create(
                ozonAccount.Id, Marketplace.Ozon, $"fin-l2-{suffix}", Utc(2024, 3, 2, 10),
                "logistics", "ORD-2", ozonProduct.Id, $"ozon-{suffix}", skuB, "Кепка", category,
                30m, null, now),
            FinanceOperation.Create(
                wbAccount.Id, Marketplace.Wb, $"fin-sprev-{suffix}", Utc(2024, 2, 28, 10),
                "sale", "ORD-PREV", wbProduct.Id, $"wb-{suffix}", skuA, "Футболка", category,
                400m, null, now),
            FinanceOperation.Create(
                wbAccount.Id, Marketplace.Wb, $"fin-cprev-{suffix}", Utc(2024, 2, 28, 10),
                "commission", "ORD-PREV", wbProduct.Id, $"wb-{suffix}", skuA, "Футболка", category,
                80m, null, now),
            FinanceOperation.Create(
                wbAccount.Id, Marketplace.Wb, $"fin-lprev-{suffix}", Utc(2024, 2, 28, 10),
                "logistics", "ORD-PREV", wbProduct.Id, $"wb-{suffix}", skuA, "Футболка", category,
                20m, null, now));

        db.Supplies.AddRange(
            Supply.Create(
                wbAccount.Id, Marketplace.Wb, $"sup-1-{suffix}", "SUP-1", "accepted", "Коледино",
                Utc(2024, 3, 1, 10), Utc(2024, 2, 29, 10), Utc(2024, 3, 1, 9),
                100, 95, 5, now),
            Supply.Create(
                wbAccount.Id, Marketplace.Wb, $"sup-2-{suffix}", "SUP-2", "in_transit", "Казань",
                Utc(2024, 3, 2, 10), null, null,
                50, 0, 0, now),
            Supply.Create(
                wbAccount.Id, Marketplace.Wb, $"sup-prev-{suffix}", "SUP-PREV", "accepted", "Коледино",
                Utc(2024, 2, 28, 10), Utc(2024, 2, 27, 10), Utc(2024, 2, 28, 12),
                40, 38, 2, now));

        db.PriceSnapshots.AddRange(
            PriceSnapshot.Create(
                wbAccount.Id, wbProduct.Id, 1000m, 10m, 900m, "RUB", Utc(2024, 3, 1, 8)),
            PriceSnapshot.Create(
                ozonAccount.Id, ozonProduct.Id, 500m, 0m, 500m, "RUB", Utc(2024, 3, 2, 8)));
        db.CompetitorPrices.AddRange(
            CompetitorPrice.Create(
                ozonAccount.Id, Marketplace.Ozon, new DateOnly(2024, 3, 2), ozonProduct.Id,
                $"ozon-{suffix}", skuB, "Кепка", category, "Конкурент 1", 500m, 400m, now),
            CompetitorPrice.Create(
                ozonAccount.Id, Marketplace.Ozon, new DateOnly(2024, 3, 2), ozonProduct.Id,
                $"ozon-{suffix}", skuB, "Кепка", category, "Конкурент 2", 500m, 600m, now));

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
                IsCanceled: false,
                CanceledAt: null,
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
                IsStorno: false,
                OrderType: "FBS",
                Sticker: null,
                WarehouseName: null),
            now));
    }

    private static async Task AssertBadRequestAsync(
        HttpClient client,
        string url,
        string expectedTitle)
    {
        using var response = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(expectedTitle, document.RootElement.GetProperty("title").GetString());
    }

    private static DateTimeOffset Utc(int year, int month, int day, int hour)
        => new(year, month, day, hour, 0, 0, TimeSpan.Zero);
}
