using System.Text.Json;
using MpAnalytics.Core.Analytics;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Core.Wb;
using MpAnalytics.Infrastructure.Integrations.Wb;

namespace MpAnalytics.UnitTests.Wb;

public sealed class MockWbClientTests
{
    private const string Token = "mock-token";
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ValidateTokenAsync_NonEmptyToken_ReturnsTrue()
    {
        var client = CreateClient();

        Assert.True(await client.ValidateTokenAsync("token", CancellationToken.None));
        Assert.False(await client.ValidateTokenAsync("   ", CancellationToken.None));
    }

    [Fact]
    public async Task GetCardsAsync_PaginatesThroughAllProductsDeterministically()
    {
        var client = CreateClient();
        var allCards = new List<WbCard>();
        WbCardsCursor? cursor = null;
        var pageCount = 0;

        while (true)
        {
            var page = await client.GetCardsAsync(Token, cursor, 5, CancellationToken.None);
            pageCount++;
            Assert.True(page.Items.Count <= 5);
            using var raw = JsonDocument.Parse(page.RawJson);
            Assert.Equal(JsonValueKind.Object, raw.RootElement.ValueKind);
            allCards.AddRange(page.Items);
            cursor = page.NextCursor;
            if (cursor is null)
            {
                break;
            }
        }

        Assert.Equal(3, pageCount);
        Assert.Equal(12, allCards.Count);
        Assert.Equal(12, allCards.Select(card => card.NmId).Distinct().Count());
        Assert.All(allCards, card =>
        {
            Assert.True(card.NmId > 0);
            Assert.False(string.IsNullOrWhiteSpace(card.VendorCode));
            Assert.False(string.IsNullOrWhiteSpace(card.Title));
            Assert.False(string.IsNullOrWhiteSpace(card.Brand));
            Assert.False(string.IsNullOrWhiteSpace(card.Category));
            Assert.NotEmpty(card.Barcodes);
        });

        var secondPass = new List<WbCard>();
        cursor = null;
        do
        {
            var page = await client.GetCardsAsync(Token, cursor, 5, CancellationToken.None);
            secondPass.AddRange(page.Items);
            cursor = page.NextCursor;
        }
        while (cursor is not null);

        Assert.Equal(allCards.Select(card => card.NmId), secondPass.Select(card => card.NmId));
        Assert.Equal(allCards.Select(card => card.VendorCode), secondPass.Select(card => card.VendorCode));
    }

    [Fact]
    public async Task GetCardsAsync_ExactPageSize_StillHandlesLastPage()
    {
        var client = CreateClient();

        var page = await client.GetCardsAsync(Token, cursor: null, limit: 12, CancellationToken.None);

        Assert.Equal(12, page.Items.Count);
        Assert.Null(page.NextCursor);
    }

    [Fact]
    public async Task GetPricesAsync_PaginatesAndMatchesCards()
    {
        var client = CreateClient();
        var cards = new List<WbCard>();
        WbCardsCursor? cursor = null;
        do
        {
            var page = await client.GetCardsAsync(Token, cursor, 100, CancellationToken.None);
            cards.AddRange(page.Items);
            cursor = page.NextCursor;
        }
        while (cursor is not null);

        var prices = new List<WbPrice>();
        int? offset = 0;
        while (offset is not null)
        {
            var page = await client.GetPricesAsync(Token, offset.Value, 5, CancellationToken.None);
            using var raw = JsonDocument.Parse(page.RawJson);
            Assert.Equal(JsonValueKind.Object, raw.RootElement.ValueKind);
            prices.AddRange(page.Items);
            offset = page.NextOffset;
        }

        Assert.Equal(12, prices.Count);
        Assert.Equal(cards.Select(c => c.NmId).Order(), prices.Select(p => p.NmId).Order());
        Assert.All(prices, price =>
        {
            Assert.True(price.Price > 0);
            Assert.InRange(price.DiscountPercent, 0m, 90m);
            Assert.Equal(
                Math.Round(price.Price * (1 - price.DiscountPercent / 100m), 2, MidpointRounding.AwayFromZero),
                price.FinalPrice);
            Assert.Equal("RUB", price.Currency);
            Assert.False(string.IsNullOrWhiteSpace(price.VendorCode));
        });
    }

    [Fact]
    public async Task GetStocksAsync_ReturnsAllWarehousesIncludingZeroQuantities()
    {
        var client = CreateClient();

        var first = await client.GetStocksAsync(Token, Now.AddHours(-1), CancellationToken.None);
        var second = await client.GetStocksAsync(Token, Now.AddHours(-1), CancellationToken.None);

        using var raw = JsonDocument.Parse(first.RawJson);
        Assert.Equal(JsonValueKind.Array, raw.RootElement.ValueKind);
        Assert.Equal(36, first.Items.Count);
        Assert.Equal(3, first.Items.Select(stock => stock.WarehouseName).Distinct().Count());
        Assert.Contains(first.Items, stock => stock.Quantity == 0);
        Assert.All(first.Items, stock =>
        {
            Assert.True(stock.NmId > 100000);
            Assert.False(string.IsNullOrWhiteSpace(stock.VendorCode));
            Assert.False(string.IsNullOrWhiteSpace(stock.Barcode));
            Assert.True(stock.Quantity >= 0);
        });
        Assert.Equal(first.Items, second.Items);
    }

    [Fact]
    public async Task GetOrdersAsync_Generates30DaysDeterministicallyAndFiltersByLastChange()
    {
        var client = CreateClient();
        var from = Now.AddDays(-30);

        var orders = await client.GetOrdersAsync(Token, from, CancellationToken.None);
        var repeated = await client.GetOrdersAsync(Token, from, CancellationToken.None);

        using var raw = JsonDocument.Parse(orders.RawJson);
        Assert.Equal(JsonValueKind.Array, raw.RootElement.ValueKind);
        Assert.True(orders.Items.Count > 100);
        Assert.Equal(
            orders.Items.Select(order => order.ExternalId),
            repeated.Items.Select(order => order.ExternalId));
        Assert.All(orders.Items, order =>
        {
            Assert.False(string.IsNullOrWhiteSpace(order.ExternalId));
            Assert.False(string.IsNullOrWhiteSpace(order.OrderNumber));
            Assert.True(order.NmId > 100000);
            Assert.True(order.OrderedAt >= from.AddHours(-1));
            Assert.True(order.OrderedAt <= Now);
            Assert.True(order.LastChangeAt >= order.OrderedAt);
            Assert.True(order.LastChangeAt <= Now);
            Assert.True(order.TotalPrice > 0);
            Assert.True(order.PriceWithDiscount > 0);
            Assert.True(order.FinishedPrice > 0);
            Assert.InRange(order.Spp, 0m, 10m);
        });
        Assert.Contains(orders.Items, order => order.IsCanceled && order.CanceledAt is not null);
        Assert.True(orders.Items.Max(order => order.OrderedAt) - orders.Items.Min(order => order.OrderedAt) > TimeSpan.FromDays(25));

        var incrementalFrom = Now.AddHours(-24);
        var incremental = await client.GetOrdersAsync(Token, incrementalFrom, CancellationToken.None);

        Assert.NotEmpty(incremental.Items);
        Assert.True(incremental.Items.Count < orders.Items.Count);
        Assert.All(incremental.Items, order => Assert.True(order.LastChangeAt >= incrementalFrom));
    }

    [Fact]
    public async Task GetSalesAsync_GeneratesSalesWithReturnsAndForPay()
    {
        var client = CreateClient();
        var from = Now.AddDays(-30);

        var sales = await client.GetSalesAsync(Token, from, CancellationToken.None);
        var repeated = await client.GetSalesAsync(Token, from, CancellationToken.None);

        using var raw = JsonDocument.Parse(sales.RawJson);
        Assert.Equal(JsonValueKind.Array, raw.RootElement.ValueKind);
        Assert.True(sales.Items.Count > 50);
        Assert.Equal(sales.Items.Select(sale => sale.ExternalId), repeated.Items.Select(sale => sale.ExternalId));
        Assert.Contains(sales.Items, sale => !sale.IsStorno);
        Assert.Contains(sales.Items, sale => sale.IsStorno);
        Assert.All(sales.Items, sale =>
        {
            Assert.False(string.IsNullOrWhiteSpace(sale.ExternalId));
            Assert.True(sale.NmId > 100000);
            Assert.True(sale.SoldAt >= from.AddHours(-1));
            Assert.True(sale.SoldAt <= Now);
            Assert.True(sale.LastChangeAt >= sale.SoldAt || sale.IsStorno);
            Assert.True(sale.LastChangeAt <= Now);
            if (sale.IsStorno)
            {
                Assert.StartsWith("R-", sale.ExternalId, StringComparison.Ordinal);
                Assert.True(sale.ForPay < 0);
            }
            else
            {
                Assert.StartsWith("S-", sale.ExternalId, StringComparison.Ordinal);
                Assert.True(sale.ForPay > 0);
            }
        });

        var incrementalFrom = Now.AddHours(-24);
        var incremental = await client.GetSalesAsync(Token, incrementalFrom, CancellationToken.None);

        Assert.All(incremental.Items, sale => Assert.True(sale.LastChangeAt >= incrementalFrom));
        Assert.True(incremental.Items.Count < sales.Items.Count);
    }

    [Fact]
    public async Task GetAdStatsAsync_Returns30DaysAcross3CampaignsAndProductsDeterministically()
    {
        var client = CreateClient();

        var page = await client.GetAdStatsAsync(Token, Now.AddDays(-30), Now, CancellationToken.None);
        var repeated = await client.GetAdStatsAsync(Token, Now.AddDays(-30), Now, CancellationToken.None);

        using var raw = JsonDocument.Parse(page.RawJson);
        Assert.Equal(JsonValueKind.Array, raw.RootElement.ValueKind);
        Assert.Equal(30, page.Items.Select(item => item.Date).Distinct().Count());
        Assert.Equal(3, page.Items.Select(item => item.CampaignExternalId).Distinct().Count());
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

        var recentFrom = MoscowTime.Today(Now).AddDays(-6);
        var recentTo = MoscowTime.Today(Now).AddDays(-1);
        var recent = await client.GetAdStatsAsync(
            Token,
            MoscowTime.DayStartUtc(recentFrom),
            MoscowTime.DayEndUtcExclusive(recentTo).AddMinutes(-1),
            CancellationToken.None);

        Assert.Equal(6, recent.Items.Select(item => item.Date).Distinct().Count());
        Assert.All(recent.Items, item => Assert.InRange(item.Date, recentFrom, recentTo));
    }

    [Fact]
    public async Task GetStockHistoryAsync_ReturnsPastDaysExcludingTodayDeterministically()
    {
        var client = CreateClient();
        var provider = Assert.IsAssignableFrom<IWbStockHistoryProvider>(client);
        var today = MoscowTime.Today(Now);
        var from = today.AddDays(-3);

        var history = await provider.GetStockHistoryAsync(Token, from, today, CancellationToken.None);
        var repeated = await provider.GetStockHistoryAsync(Token, from, today, CancellationToken.None);

        Assert.Equal(3, history.Count);
        Assert.Equal(
            [today.AddDays(-3), today.AddDays(-2), today.AddDays(-1)],
            history.Select(day => day.Date));
        Assert.All(history, day =>
        {
            Assert.Equal(36, day.Items.Count);
            Assert.Equal(3, day.Items.Select(item => item.WarehouseName).Distinct().Count());
            Assert.All(day.Items, item => Assert.True(item.Quantity >= 0));
            Assert.Equal(day.Items, repeated.Single(other => other.Date == day.Date).Items);
        });
    }

    [Fact]
    public async Task GetFunnelAsync_Generates30DaysForAllProductsDeterministically()
    {
        var client = CreateClient();
        var today = MoscowTime.Today(Now);
        var from = today.AddDays(-29);

        var page = await client.GetFunnelAsync(Token, from, today, CancellationToken.None);
        var repeated = await client.GetFunnelAsync(Token, from, today, CancellationToken.None);

        Assert.Equal(360, page.Items.Count);
        Assert.Equal(12, page.Items.Select(item => item.ProductExternalId).Distinct().Count());
        Assert.Equal(30, page.Items.Select(item => item.Date).Distinct().Count());
        Assert.All(page.Items, item =>
        {
            Assert.True(item.Views > 0);
            Assert.True(item.AddToCart <= item.Views);
            Assert.True(item.Orders <= item.AddToCart);
            Assert.True(item.Buyouts <= item.Orders);
            Assert.False(string.IsNullOrWhiteSpace(item.VendorCode));
            Assert.False(string.IsNullOrWhiteSpace(item.Category));
        });
        Assert.Equal(page.Items, repeated.Items);
        using var raw = JsonDocument.Parse(page.RawJson);
        Assert.Equal(JsonValueKind.Array, raw.RootElement.GetProperty("items").ValueKind);
    }

    [Fact]
    public async Task AnalyticsCollections_GenerateDeterministicReviewsQuestionsSearchFinanceAndSupplies()
    {
        var client = CreateClient();
        var today = MoscowTime.Today(Now);
        var fromDate = today.AddDays(-29);
        var from = MoscowTime.DayStartUtc(fromDate);

        var reviews = await client.GetReviewsAsync(Token, from, CancellationToken.None);
        var questions = await client.GetQuestionsAsync(Token, from, CancellationToken.None);
        var search = await client.GetSearchQueriesAsync(Token, fromDate, today, CancellationToken.None);
        var finance = await client.GetFinanceOperationsAsync(Token, from, Now, CancellationToken.None);
        var supplies = await client.GetSuppliesAsync(Token, from, Now, CancellationToken.None);

        Assert.NotEmpty(reviews.Items);
        Assert.Contains(reviews.Items, item => item.RespondedAt is not null);
        Assert.Contains(reviews.Items, item => item.Rating is >= 1 and <= 5);
        Assert.NotEmpty(questions.Items);
        Assert.Contains(questions.Items, item => item.AnsweredAt is not null);
        Assert.True(search.Items.Count > 360);
        Assert.Contains(search.Items, item => item.Position is null);
        Assert.All(search.Items, item =>
        {
            Assert.False(string.IsNullOrWhiteSpace(item.Query));
            Assert.True(item.Clicks <= item.Impressions);
            Assert.True(item.Orders <= item.Clicks);
        });
        Assert.NotEmpty(finance.Items);
        Assert.Contains(finance.Items, item => item.OperationType == FinanceOperationTypes.Sale);
        Assert.Contains(finance.Items, item => item.OperationType == FinanceOperationTypes.Commission);
        Assert.All(finance.Items, item => Assert.True(item.Amount >= 0m));
        Assert.NotEmpty(supplies.Items);
        Assert.Contains(supplies.Items, item => item.Status == SupplyStatuses.Accepted);
    }

    private static MockWbClient CreateClient()
        => new(new FixedTimeProvider(Now));
}
