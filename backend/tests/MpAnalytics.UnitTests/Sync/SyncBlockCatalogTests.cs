using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Sync;

namespace MpAnalytics.UnitTests.Sync;

public sealed class SyncBlockCatalogTests
{
    [Fact]
    public void For_Wb_ContainsOfficialBlocksInExecutionOrder()
    {
        var blocks = SyncBlockCatalog.For(Marketplace.Wb);

        Assert.Equal(
            [
                "cards",
                "prices",
                "ads",
                "funnel",
                "reviews",
                "questions",
                "search",
                "finance",
                "supplies",
                "stocks",
                "orders",
                "sales",
            ],
            blocks.Select(block => block.Key));
        Assert.Contains(blocks, block => block.Key == "cards" && block.Title == "Карточки товаров");
        Assert.Contains(blocks, block => block.Key == "stocks" && block.Title == "Остатки на складах WB");
        Assert.Contains(blocks, block => block.Key == "orders" && block.Title == "Заказы");
    }

    [Fact]
    public void For_Ozon_ContainsOfficialBlocksInExecutionOrder()
    {
        var blocks = SyncBlockCatalog.For(Marketplace.Ozon);

        Assert.Equal(
            [
                "products",
                "prices",
                "ads",
                "funnel",
                "reviews",
                "questions",
                "search",
                "finance",
                "supplies",
                "competitor_prices",
                "stocks",
                "fbo_postings",
                "fbs_postings",
            ],
            blocks.Select(block => block.Key));
        Assert.Contains(blocks, block => block.Key == "products" && block.Section == "Загрузка и обновление товаров");
        Assert.Contains(blocks, block => block.Key == "fbo_postings" && block.Section == "Доставка FBO");
        Assert.Contains(blocks, block => block.Key == "search" && block.Title == "Популярные поисковые запросы");
    }

    [Fact]
    public void AllBlocks_HaveRequirementsAndRestrictions()
    {
        foreach (var block in SyncBlockCatalog.All)
        {
            Assert.NotEmpty(block.Requirements);
            Assert.NotEmpty(block.Restrictions);
            Assert.False(string.IsNullOrWhiteSpace(block.Section));
            Assert.False(string.IsNullOrWhiteSpace(block.Title));
            Assert.All(block.Restrictions, restriction =>
            {
                Assert.False(string.IsNullOrWhiteSpace(restriction.Title));
                Assert.False(string.IsNullOrWhiteSpace(restriction.Description));
            });
        }
    }

    [Fact]
    public void CriticalMarketplaceLimits_ArePresentInCatalog()
    {
        var wbOrders = Get(Marketplace.Wb, "orders");
        Assert.Contains(wbOrders.Restrictions, restriction =>
            restriction.Description.Contains("80 000", StringComparison.Ordinal));
        Assert.Contains(wbOrders.Restrictions, restriction =>
            restriction.Description.Contains("90 дней", StringComparison.Ordinal));
        Assert.Contains(Get(Marketplace.Wb, "funnel").Restrictions, restriction =>
            restriction.Description.Contains("7 дней", StringComparison.Ordinal));
        Assert.Contains(Get(Marketplace.Wb, "ads").Restrictions, restriction =>
            restriction.Description.Contains("31", StringComparison.Ordinal));
        Assert.Contains(Get(Marketplace.Wb, "questions").Restrictions, restriction =>
            restriction.Description.Contains("10 000", StringComparison.Ordinal));

        Assert.Contains(Get(Marketplace.Ozon, "products").Restrictions, restriction =>
            restriction.Description.Contains("1000", StringComparison.Ordinal));
        Assert.Contains(Get(Marketplace.Ozon, "funnel").Restrictions, restriction =>
            restriction.Description.Contains("50 запросов", StringComparison.Ordinal));
        Assert.Contains(Get(Marketplace.Ozon, "search").Restrictions, restriction =>
            restriction.Description.Contains("offset", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(Get(Marketplace.Ozon, "fbo_postings").Restrictions, restriction =>
            restriction.Description.Contains("года", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void OnlyOzonAds_RequiresPerformanceKey()
    {
        var requiringKey = SyncBlockCatalog.All
            .Where(SyncBlockCatalog.RequiresPerformanceKey)
            .Select(block => (block.Marketplace, block.Key));

        Assert.Equal([(Marketplace.Ozon, "ads")], requiringKey);
    }

    [Fact]
    public void TryNormalize_DeduplicatesAndUsesCanonicalOrder()
    {
        var success = SyncBlockCatalog.TryNormalize(
            Marketplace.Wb,
            [" sales ", "ORDERS", "sales"],
            out var normalized,
            out var invalid);

        Assert.True(success);
        Assert.Empty(invalid);
        Assert.Equal(["orders", "sales"], normalized);
    }

    [Fact]
    public void TryNormalize_UnknownKey_ReturnsFalseAndListsInvalidKey()
    {
        var success = SyncBlockCatalog.TryNormalize(
            Marketplace.Ozon,
            ["prices", "unknown_block"],
            out var normalized,
            out var invalid);

        Assert.False(success);
        Assert.Equal(["prices"], normalized);
        Assert.Equal(["unknown_block"], invalid);
    }

    [Fact]
    public void TryNormalize_KeyFromAnotherMarketplace_IsInvalid()
    {
        var success = SyncBlockCatalog.TryNormalize(
            Marketplace.Wb,
            ["fbo_postings"],
            out _,
            out var invalid);

        Assert.False(success);
        Assert.Equal(["fbo_postings"], invalid);
    }

    [Fact]
    public void OrdersWindowBlocks_MatchIncrementalEndpoints()
    {
        Assert.Equal(
            ["orders", "sales"],
            SyncBlockCatalog.For(Marketplace.Wb)
                .Where(block => block.UsesOrdersWindow)
                .Select(block => block.Key));
        Assert.Equal(
            ["fbo_postings", "fbs_postings"],
            SyncBlockCatalog.For(Marketplace.Ozon)
                .Where(block => block.UsesOrdersWindow)
                .Select(block => block.Key));
    }

    [Fact]
    public void GetFreshness_MapsBlocksToStoredTimestamps()
    {
        var timestamp = new DateTimeOffset(2026, 12, 30, 10, 0, 0, TimeSpan.Zero);
        var freshness = new DataFreshness(
            timestamp.AddMinutes(1),
            timestamp.AddMinutes(2),
            timestamp.AddMinutes(3),
            timestamp.AddMinutes(4),
            timestamp.AddMinutes(5),
            AdsSyncedAt: timestamp.AddMinutes(6),
            FunnelSyncedAt: timestamp.AddMinutes(7),
            ReviewsSyncedAt: timestamp.AddMinutes(8),
            QuestionsSyncedAt: timestamp.AddMinutes(9),
            SearchQueriesSyncedAt: timestamp.AddMinutes(10),
            FinanceSyncedAt: timestamp.AddMinutes(11),
            SuppliesSyncedAt: timestamp.AddMinutes(12),
            CompetitorPricesSyncedAt: timestamp.AddMinutes(13));

        Assert.Equal(timestamp.AddMinutes(1), SyncBlockCatalog.GetFreshness(freshness, Marketplace.Wb, "cards"));
        Assert.Equal(timestamp.AddMinutes(5), SyncBlockCatalog.GetFreshness(freshness, Marketplace.Wb, "sales"));
        Assert.Equal(timestamp.AddMinutes(5), SyncBlockCatalog.GetFreshness(freshness, Marketplace.Ozon, "fbo_postings"));
        Assert.Equal(timestamp.AddMinutes(13), SyncBlockCatalog.GetFreshness(freshness, Marketplace.Ozon, "competitor_prices"));
        Assert.Null(SyncBlockCatalog.GetFreshness(new DataFreshness(null, null, null, null, null), Marketplace.Ozon, "fbo_postings"));
    }

    private static SyncBlockDefinition Get(Marketplace marketplace, string key)
        => SyncBlockCatalog.For(marketplace).Single(block => block.Key == key);
}
