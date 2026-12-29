using MpAnalytics.Ai;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Ai;

namespace MpAnalytics.UnitTests.Ai;

public sealed class AiAnswerCacheTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void SetAndTryGet_ReturnsAnswerUntilExpiry()
    {
        var cache = new AiAnswerCache();
        var answer = BuildAnswer();
        cache.Set("key", answer, Now, ttlMinutes: 15);

        Assert.True(cache.TryGet("key", Now.AddMinutes(14), out var found));
        Assert.Same(answer, found);
        Assert.False(cache.TryGet("key", Now.AddMinutes(15), out _));
        Assert.False(cache.TryGet("missing", Now, out _));
    }

    [Fact]
    public void Set_EvictsOldestEntryAtMaxCapacity()
    {
        var cache = new AiAnswerCache();
        for (var index = 0; index < AiAnswerCache.MaxEntries; index++)
        {
            cache.Set($"key-{index}", BuildAnswer(), Now.AddSeconds(index), ttlMinutes: 60);
        }

        cache.Set("new-key", BuildAnswer(), Now.AddMinutes(16), ttlMinutes: 60);

        Assert.False(cache.TryGet("key-0", Now, out _));
        Assert.True(cache.TryGet("key-1", Now, out _));
        Assert.True(cache.TryGet("new-key", Now.AddMinutes(16), out _));
    }

    [Fact]
    public void BuildKey_NormalizesQuestionAndIncludesContextPeriodMarketplaceAndModel()
    {
        var from = new DateOnly(2026, 12, 4);
        var to = new DateOnly(2026, 12, 10);

        var workspaceId = Guid.Parse("018f6b8e-2f5b-7c34-9c2e-2d3c4b5a6978");
        var otherWorkspaceId = Guid.Parse("018f6b8e-2f5b-7c34-9c2e-2d3c4b5a6979");
        var baseline = AiAnswerCache.BuildKey(workspaceId, "  Топ   SKU ", "summary", from, to, Marketplace.Wb, "Model");
        var same = AiAnswerCache.BuildKey(workspaceId, "топ sku", " SUMMARY ", from, to, Marketplace.Wb, " model ");

        Assert.Equal(baseline, same);
        Assert.NotEqual(baseline, AiAnswerCache.BuildKey(otherWorkspaceId, "топ sku", "summary", from, to, Marketplace.Wb, "Model"));
        Assert.NotEqual(baseline, AiAnswerCache.BuildKey(workspaceId, "топ sku", "ads", from, to, Marketplace.Wb, "Model"));
        Assert.NotEqual(baseline, AiAnswerCache.BuildKey(workspaceId, "топ sku", "summary", from.AddDays(-1), to, Marketplace.Wb, "Model"));
        Assert.NotEqual(baseline, AiAnswerCache.BuildKey(workspaceId, "топ sku", "summary", from, to.AddDays(1), Marketplace.Wb, "Model"));
        Assert.NotEqual(baseline, AiAnswerCache.BuildKey(workspaceId, "топ sku", "summary", from, to, Marketplace.Ozon, "Model"));
        Assert.NotEqual(baseline, AiAnswerCache.BuildKey(workspaceId, "топ sku", "summary", from, to, null, "Model"));
        Assert.NotEqual(baseline, AiAnswerCache.BuildKey(workspaceId, "топ sku", "summary", from, to, Marketplace.Wb, "OtherModel"));
    }

    private static AiAnswer BuildAnswer()
        => new(
            "Ответ",
            null,
            ["get_kpi"],
            new AiUsageSummary(new AiTokenUsage(10, 5, 15), 1, 50),
            Cached: false,
            Fallback: false,
            new DateOnly(2026, 12, 4),
            new DateOnly(2026, 12, 10),
            Marketplace.Wb,
            Now);
}
