using System.Text.Json;
using MpAnalytics.Core.Analytics;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Core.Ozon;
using MpAnalytics.Core.Wb;
using MpAnalytics.Infrastructure.Integrations.Ozon;
using MpAnalytics.Infrastructure.Integrations.Wb;

namespace MpAnalytics.UnitTests.Ozon;

public sealed class MockOzonClientTests
{
    private static readonly OzonCredentials Credentials = new("client-1", "api-key-1");
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ValidateCredentialsAsync_RequiresClientIdAndApiKey()
    {
        var client = CreateClient();

        Assert.True(await client.ValidateCredentialsAsync(Credentials, CancellationToken.None));
        Assert.False(await client.ValidateCredentialsAsync(
            new OzonCredentials("  ", "api-key", null),
            CancellationToken.None));
        Assert.False(await client.ValidateCredentialsAsync(
            new OzonCredentials("client-1", " ", null),
            CancellationToken.None));
    }

    [Fact]
    public async Task GetProductsAsync_PaginatesThroughAllProductsDeterministically()
    {
        var client = CreateClient();
        var allItems = new List<OzonProductListItem>();
        string? lastId = null;
        var pageCount = 0;

        while (true)
        {
            var page = await client.GetProductsAsync(Credentials, lastId, 5, CancellationToken.None);
            pageCount++;
            Assert.True(page.Items.Count <= 5);
            using var raw = JsonDocument.Parse(page.RawJson);
            Assert.Equal(JsonValueKind.Object, raw.RootElement.ValueKind);
            allItems.AddRange(page.Items);
            lastId = page.NextLastId;
            if (lastId is null)
            {
                break;
            }
        }

        Assert.Equal(3, pageCount);
        Assert.Equal(12, allItems.Count);
        Assert.Equal(12, allItems.Select(item => item.ProductId).Distinct().Count());
        Assert.Equal(
            Enumerable.Range(300001, 12).Select(id => (long)id),
            allItems.Select(item => item.ProductId));
        Assert.All(allItems, item => Assert.False(string.IsNullOrWhiteSpace(item.OfferId)));

        var secondPass = new List<OzonProductListItem>();
        lastId = null;
        do
        {
            var page = await client.GetProductsAsync(Credentials, lastId, 5, CancellationToken.None);
            secondPass.AddRange(page.Items);
            lastId = page.NextLastId;
        }
        while (lastId is not null);

        Assert.Equal(
            allItems.Select(item => (item.ProductId, item.OfferId)),
            secondPass.Select(item => (item.ProductId, item.OfferId)));
    }

    [Fact]
    public async Task GetProductInfoAsync_ReturnsDetailsForRequestedIds()
    {
        var client = CreateClient();

        var page = await client.GetProductInfoAsync(
            Credentials,
            [300001, 300003, 300007, 999999],
            CancellationToken.None);

        Assert.Equal(3, page.Items.Count);
        var first = Assert.Single(page.Items, item => item.ProductId == 300001);
        Assert.Equal("TSH-BASIC-01", first.OfferId);
        Assert.Equal("Футболка Oversize Basic", first.Name);
        Assert.Equal("Vladawa", first.Brand);
        Assert.Equal("Футболки", first.Category);
        Assert.Contains("3000000000001", first.Barcodes);
        Assert.NotNull(first.Sku);

        var barcodeMatch = Assert.Single(page.Items, item => item.ProductId == 300007);
        Assert.Equal("OZON-MUG-COLOR-450", barcodeMatch.OfferId);
        Assert.Contains("2000000000007", barcodeMatch.Barcodes);

        using var raw = JsonDocument.Parse(page.RawJson);
        Assert.Equal(JsonValueKind.Object, raw.RootElement.ValueKind);
    }

    [Fact]
    public async Task GetPricesAsync_PaginatesAndMapsOldAndFinalPrices()
    {
        var client = CreateClient();
        var allItems = new List<OzonPrice>();
        string? cursor = null;

        while (true)
        {
            var page = await client.GetPricesAsync(Credentials, cursor, 5, CancellationToken.None);
            Assert.True(page.Items.Count <= 5);
            using var raw = JsonDocument.Parse(page.RawJson);
            allItems.AddRange(page.Items);
            cursor = page.NextCursor;
            if (cursor is null)
            {
                break;
            }
        }

        Assert.Equal(12, allItems.Count);
        Assert.Equal(12, allItems.Select(item => item.ProductId).Distinct().Count());
        Assert.Equal(
            new OzonPrice(300001, "TSH-BASIC-01", 1290m, 10m, 1161m, "RUB"),
            Assert.Single(allItems, item => item.ProductId == 300001));
        Assert.Equal(
            new OzonPrice(300003, "tsh-longsleeve-03", 1690m, 0m, 1690m, "RUB"),
            Assert.Single(allItems, item => item.ProductId == 300003));
    }

    [Fact]
    public async Task GetStocksAsync_PaginatesAndFlattensFboAndFbsStocks()
    {
        var client = CreateClient();
        var allItems = new List<OzonProductStock>();
        string? cursor = null;

        while (true)
        {
            var page = await client.GetStocksAsync(Credentials, cursor, 5, CancellationToken.None);
            using var raw = JsonDocument.Parse(page.RawJson);
            allItems.AddRange(page.Items);
            cursor = page.NextCursor;
            if (cursor is null)
            {
                break;
            }
        }

        Assert.Equal(24, allItems.Count);
        Assert.Equal(12, allItems.Select(item => item.ProductId).Distinct().Count());
        Assert.Equal(
            ["FBO", "FBS"],
            allItems.Select(item => item.WarehouseName).Distinct().Order(StringComparer.Ordinal));
        Assert.All(allItems, item => Assert.True(item.Quantity >= 0));
        Assert.Contains(allItems, item => item.Quantity == 0);

        var secondPass = await client.GetStocksAsync(Credentials, cursor: "0", 5, CancellationToken.None);
        var firstPass = await client.GetStocksAsync(Credentials, cursor: null, 5, CancellationToken.None);
        Assert.Equal(firstPass.Items, secondPass.Items);
    }

    [Fact]
    public async Task GetPostingsAsync_FiltersByWindowAndPaginatesWithoutDuplicates()
    {
        var client = CreateClient();
        var since = Now.AddDays(-30);
        var fbo = await LoadAllPostingsAsync(client, OzonPostingType.Fbo, since, Now);
        var fbs = await LoadAllPostingsAsync(client, OzonPostingType.Fbs, since, Now);
        var universe = await LoadAllPostingsAsync(client, OzonPostingType.Fbo, since.AddDays(-30), Now.AddDays(1));

        Assert.True(fbo.Count > 50, $"FBO postings: {fbo.Count}");
        Assert.True(fbs.Count > 50, $"FBS postings: {fbs.Count}");
        Assert.Equal(fbo.Count, universe.Count);
        Assert.Equal(
            fbo.Count + fbs.Count,
            fbo.Concat(fbs).Select(posting => posting.PostingNumber).Distinct().Count());
        Assert.All(fbo.Concat(fbs), posting =>
        {
            Assert.InRange(posting.InProcessAt, since, Now);
            var item = Assert.Single(posting.Items);
            Assert.True(item.ProductId > 0);
            Assert.False(string.IsNullOrWhiteSpace(item.OfferId));
            Assert.InRange(item.Quantity, 1, 2);
            Assert.True(item.Price > 0);
        });
        Assert.Contains(fbo.Concat(fbs), posting => posting.Status == "delivered");
        Assert.Contains(fbo.Concat(fbs), posting => posting.Status == "cancelled");
        Assert.Contains(fbo.Concat(fbs), posting => posting.DeliveringDate is not null);
        Assert.Contains(fbo, posting => posting.PostingNumber.StartsWith("FBO-", StringComparison.Ordinal));
        Assert.Contains(fbs, posting => posting.PostingNumber.StartsWith("FBS-", StringComparison.Ordinal));

        var recent = await LoadAllPostingsAsync(
            client,
            OzonPostingType.Fbo,
            Now.AddHours(-6),
            Now);
        Assert.All(recent, posting => Assert.True(posting.InProcessAt >= Now.AddHours(-6)));
    }

    [Fact]
    public async Task GetPostingsAsync_RawJsonMatchesOzonResponseShapes()
    {
        var client = CreateClient();

        var firstFboPage = await client.GetPostingsAsync(
            Credentials,
            OzonPostingType.Fbo,
            Now.AddDays(-30),
            Now,
            cursor: null,
            limit: 5,
            CancellationToken.None);
        var firstFbsPage = await client.GetPostingsAsync(
            Credentials,
            OzonPostingType.Fbs,
            Now.AddDays(-30),
            Now,
            cursor: null,
            limit: 5,
            CancellationToken.None);

        Assert.Equal(5, firstFboPage.Items.Count);
        Assert.True(firstFboPage.HasMore);
        using var fboRaw = JsonDocument.Parse(firstFboPage.RawJson);
        Assert.Equal(JsonValueKind.Array, fboRaw.RootElement.GetProperty("result").ValueKind);

        Assert.Equal(5, firstFbsPage.Items.Count);
        Assert.True(firstFbsPage.HasMore);
        using var fbsRaw = JsonDocument.Parse(firstFbsPage.RawJson);
        var fbsResult = fbsRaw.RootElement.GetProperty("result");
        Assert.Equal(JsonValueKind.Array, fbsResult.GetProperty("postings").ValueKind);
        Assert.True(fbsResult.GetProperty("has_next").GetBoolean());
    }

    [Fact]
    public async Task GetPostingsAsync_SameTime_IsDeterministic()
    {
        var first = CreateClient();
        var second = CreateClient();

        var firstPage = await first.GetPostingsAsync(
            Credentials,
            OzonPostingType.Fbs,
            Now.AddDays(-30),
            Now,
            cursor: "10",
            limit: 10,
            CancellationToken.None);
        var secondPage = await second.GetPostingsAsync(
            Credentials,
            OzonPostingType.Fbs,
            Now.AddDays(-30),
            Now,
            cursor: "10",
            limit: 10,
            CancellationToken.None);

        Assert.Equal(
            firstPage.Items.Select(posting => (posting.PostingNumber, posting.Status, posting.InProcessAt)),
            secondPage.Items.Select(posting => (posting.PostingNumber, posting.Status, posting.InProcessAt)));
        Assert.Equal(
            firstPage.Items[0].Items.Select(item => (item.ProductId, item.OfferId, item.Quantity, item.Price)),
            secondPage.Items[0].Items.Select(item => (item.ProductId, item.OfferId, item.Quantity, item.Price)));
        Assert.Equal(firstPage.HasMore, secondPage.HasMore);
    }

    [Fact]
    public async Task MockProducts_OverlapWithWbMockByVendorCodeAndBarcode()
    {
        var ozon = CreateClient();
        var wb = new MockWbClient(new FixedTimeProvider(Now));

        var pageInfo = await ozon.GetProductInfoAsync(
            Credentials,
            Enumerable.Range(300001, 12).Select(id => (long)id).ToArray(),
            CancellationToken.None);
        var ozonProducts = pageInfo.Items;

        var wbCards = new List<WbCard>();
        WbCardsCursor? wbCursor = null;
        do
        {
            var page = await wb.GetCardsAsync("token", wbCursor, 100, CancellationToken.None);
            wbCards.AddRange(page.Items);
            wbCursor = page.NextCursor;
        }
        while (wbCursor is not null);

        var wbCodes = wbCards
            .Select(card => card.VendorCode!.ToUpperInvariant())
            .ToHashSet(StringComparer.Ordinal);
        var wbBarcodes = wbCards
            .SelectMany(card => card.Barcodes)
            .ToHashSet(StringComparer.Ordinal);

        var vendorCodeMatches = ozonProducts.Count(product =>
            wbCodes.Contains(product.OfferId.ToUpperInvariant()));
        var barcodeOnlyMatches = ozonProducts.Count(product =>
            !wbCodes.Contains(product.OfferId.ToUpperInvariant())
            && product.Barcodes.Any(wbBarcodes.Contains));

        Assert.Equal(10, vendorCodeMatches);
        Assert.Equal(1, barcodeOnlyMatches);
        Assert.Equal(1, ozonProducts.Count - vendorCodeMatches - barcodeOnlyMatches);
    }

    [Fact]
    public async Task GetAdStatsAsync_WithoutPerformanceKey_ReturnsEmpty()
    {
        var client = CreateClient();

        var page = await client.GetAdStatsAsync(
            Credentials,
            Now.AddDays(-30),
            Now,
            CancellationToken.None);

        Assert.Empty(page.Items);
        using var raw = JsonDocument.Parse(page.RawJson);
        Assert.Equal(JsonValueKind.Object, raw.RootElement.ValueKind);
    }

    [Fact]
    public async Task GetAdStatsAsync_WithPerformanceKey_Returns30DaysAcross2CampaignsDeterministically()
    {
        var client = CreateClient();
        var credentials = Credentials with { PerformanceApiKey = "performance-key" };

        var page = await client.GetAdStatsAsync(
            credentials,
            Now.AddDays(-30),
            Now,
            CancellationToken.None);
        var repeated = await client.GetAdStatsAsync(
            credentials,
            Now.AddDays(-30),
            Now,
            CancellationToken.None);

        using var raw = JsonDocument.Parse(page.RawJson);
        Assert.Equal(JsonValueKind.Object, raw.RootElement.ValueKind);
        Assert.Equal(30, page.Items.Select(item => item.Date).Distinct().Count());
        Assert.Equal(2, page.Items.Select(item => item.CampaignExternalId).Distinct().Count());
        Assert.Contains(page.Items, item => item.CampaignName is not null);
        Assert.Contains(page.Items, item => item.ProductExternalId is not null);
        Assert.Contains(page.Items, item => item.Impressions > 0 && item.Clicks > 0 && item.Spend > 0);
        Assert.Contains(page.Items, item => item.AttributedRevenue > 0 && item.Orders > 0);
        Assert.All(page.Items, item =>
        {
            Assert.InRange(item.Date, MoscowTime.Today(Now).AddDays(-29), MoscowTime.Today(Now));
            Assert.False(string.IsNullOrWhiteSpace(item.CampaignExternalId));
            Assert.True(item.Impressions >= 0);
            Assert.InRange(item.Clicks, 0, item.Impressions);
            Assert.True(item.Spend >= 0);
            Assert.True(item.AttributedRevenue >= 0);
            Assert.True(item.Orders >= 0);
        });
        Assert.Equal(
            page.Items.Select(item => (item.Date, item.CampaignExternalId, item.ProductExternalId, item.Impressions, item.Clicks, item.Spend, item.AttributedRevenue, item.Orders)),
            repeated.Items.Select(item => (item.Date, item.CampaignExternalId, item.ProductExternalId, item.Impressions, item.Clicks, item.Spend, item.AttributedRevenue, item.Orders)));
    }

    [Fact]
    public async Task GetStockHistoryAsync_ReturnsPastDaysExcludingTodayDeterministically()
    {
        var client = CreateClient();
        var provider = Assert.IsAssignableFrom<IOzonStockHistoryProvider>(client);
        var today = MoscowTime.Today(Now);
        var from = today.AddDays(-3);

        var history = await provider.GetStockHistoryAsync(Credentials, from, today, CancellationToken.None);
        var repeated = await provider.GetStockHistoryAsync(Credentials, from, today, CancellationToken.None);

        Assert.Equal(3, history.Count);
        Assert.Equal(
            [today.AddDays(-3), today.AddDays(-2), today.AddDays(-1)],
            history.Select(day => day.Date));
        Assert.All(history, day =>
        {
            Assert.Equal(24, day.Items.Count);
            Assert.Equal(
                ["FBO", "FBS"],
                day.Items.Select(item => item.WarehouseName).Distinct().Order(StringComparer.Ordinal));
            Assert.All(day.Items, item => Assert.True(item.Quantity >= 0));
            Assert.Equal(day.Items, repeated.Single(other => other.Date == day.Date).Items);
        });
    }

    [Fact]
    public async Task AnalyticsEndpoints_GenerateDeterministicDataIncludingCompetitorPrices()
    {
        var client = CreateClient();
        var today = MoscowTime.Today(Now);
        var fromDate = today.AddDays(-29);
        var from = MoscowTime.DayStartUtc(fromDate);

        var funnel = await client.GetFunnelAsync(Credentials, fromDate, today, CancellationToken.None);
        var repeatedFunnel = await client.GetFunnelAsync(Credentials, fromDate, today, CancellationToken.None);
        var reviews = await client.GetReviewsAsync(Credentials, from, CancellationToken.None);
        var questions = await client.GetQuestionsAsync(Credentials, from, CancellationToken.None);
        var search = await client.GetSearchQueriesAsync(Credentials, fromDate, today, CancellationToken.None);
        var finance = await client.GetFinanceOperationsAsync(Credentials, from, Now, CancellationToken.None);
        var supplies = await client.GetSuppliesAsync(Credentials, from, Now, CancellationToken.None);
        var competitors = await client.GetCompetitorPricesAsync(Credentials, fromDate, today, CancellationToken.None);

        Assert.Equal(360, funnel.Items.Count);
        Assert.Equal(funnel.Items, repeatedFunnel.Items);
        Assert.NotEmpty(reviews.Items);
        Assert.NotEmpty(questions.Items);
        Assert.True(search.Items.Count > 360);
        Assert.NotEmpty(finance.Items);
        Assert.Contains(finance.Items, item => item.OperationType == FinanceOperationTypes.Sale);
        Assert.NotEmpty(supplies.Items);
        Assert.True(competitors.Items.Count > 360);
        Assert.Equal(
            ["Конкурент A", "Конкурент B"],
            competitors.Items.Select(item => item.CompetitorName).Distinct().Order(StringComparer.Ordinal));
        Assert.All(competitors.Items, item =>
        {
            Assert.True(item.OwnPrice > 0m);
            Assert.True(item.CompetitorPrice > 0m);
            Assert.False(string.IsNullOrWhiteSpace(item.VendorCode));
            Assert.False(string.IsNullOrWhiteSpace(item.ProductExternalId));
            Assert.False(string.IsNullOrWhiteSpace(item.Category));
        });
    }

    private static MockOzonClient CreateClient() => new(new FixedTimeProvider(Now));

    private static async Task<List<OzonPosting>> LoadAllPostingsAsync(
        MockOzonClient client,
        OzonPostingType type,
        DateTimeOffset since,
        DateTimeOffset to)
    {
        var result = new List<OzonPosting>();
        string? cursor = null;
        while (true)
        {
            var page = await client.GetPostingsAsync(Credentials, type, since, to, cursor, 7, CancellationToken.None);
            result.AddRange(page.Items);
            if (page.NextCursor is null || page.Items.Count == 0)
            {
                break;
            }

            cursor = page.NextCursor;
        }

        return result;
    }
}
