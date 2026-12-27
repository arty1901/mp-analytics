using System.Text.Json;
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

    private static MockWbClient CreateClient()
        => new(new FixedTimeProvider(Now));
}
