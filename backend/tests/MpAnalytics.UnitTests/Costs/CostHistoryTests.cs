using MpAnalytics.Core.Costs;

namespace MpAnalytics.UnitTests.Costs;

public sealed class CostHistoryTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1798286400);
    private static readonly DateOnly EffectiveFrom = new(2026, 12, 1);
    private static readonly Guid UserId = Guid.CreateVersion7();

    [Fact]
    public void NormalizeSku_TrimsAndUppercases()
    {
        Assert.Equal("TSH-BASIC-01", CostHistory.NormalizeSku("  tsh-basic-01  "));
        Assert.Null(CostHistory.NormalizeSku(null));
        Assert.Null(CostHistory.NormalizeSku("   "));
        Assert.Null(CostHistory.NormalizeSku(new string('A', CostHistory.MaxSkuLength + 1)));
        Assert.Equal(
            new string('A', CostHistory.MaxSkuLength),
            CostHistory.NormalizeSku(new string('a', CostHistory.MaxSkuLength)));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("12.50")]
    [InlineData("9999999999999999.99")]
    public void IsValidAmount_ValidValues_ReturnsTrue(string value)
    {
        Assert.True(CostHistory.IsValidAmount(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Theory]
    [InlineData("-0.01")]
    [InlineData("10.123")]
    [InlineData("10000000000000000")]
    public void IsValidAmount_InvalidValues_ReturnsFalse(string value)
    {
        Assert.False(CostHistory.IsValidAmount(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void Create_ValidValues_NormalizesAndComputesTotalUnitCost()
    {
        var cost = CostHistory.Create(
            "  tsh-01  ",
            100.50m,
            10.25m,
            5m,
            EffectiveFrom,
            "  note  ",
            UserId,
            Now);

        Assert.NotEqual(Guid.Empty, cost.Id);
        Assert.Equal("TSH-01", cost.Sku);
        Assert.Equal(100.50m, cost.Cost);
        Assert.Equal(10.25m, cost.PackagingCost);
        Assert.Equal(5m, cost.OtherCosts);
        Assert.Equal(115.75m, cost.TotalUnitCost);
        Assert.Equal(EffectiveFrom, cost.EffectiveFrom);
        Assert.Equal("note", cost.Note);
        Assert.Equal(UserId, cost.CreatedBy);
        Assert.Equal(Now, cost.CreatedAt);
        Assert.Null(cost.UpdatedAt);
    }

    [Fact]
    public void Create_NormalizesEmptyNoteAndActor()
    {
        var cost = CostHistory.Create(
            "SKU-1",
            10m,
            0m,
            0m,
            EffectiveFrom,
            "   ",
            Guid.Empty,
            Now);

        Assert.Null(cost.Note);
        Assert.Null(cost.CreatedBy);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1.234)]
    [InlineData(10_000_000_000_000_000)]
    public void Create_InvalidAmount_Throws(decimal invalidAmount)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => CostHistory.Create(
            "SKU-1",
            invalidAmount,
            0m,
            0m,
            EffectiveFrom,
            null,
            null,
            Now));
        Assert.Throws<ArgumentOutOfRangeException>(() => CostHistory.Create(
            "SKU-1",
            1m,
            invalidAmount,
            0m,
            EffectiveFrom,
            null,
            null,
            Now));
        Assert.Throws<ArgumentOutOfRangeException>(() => CostHistory.Create(
            "SKU-1",
            1m,
            0m,
            invalidAmount,
            EffectiveFrom,
            null,
            null,
            Now));
    }

    [Fact]
    public void Create_EmptySku_Throws()
    {
        Assert.Throws<ArgumentException>(() => CostHistory.Create(
            "  ",
            1m,
            0m,
            0m,
            EffectiveFrom,
            null,
            null,
            Now));
    }

    [Fact]
    public void Update_ChangesAmountsNoteAndUpdatedAt_KeepsCreationMetadata()
    {
        var cost = CostHistory.Create(
            "SKU-1",
            100m,
            10m,
            5m,
            EffectiveFrom,
            "old note",
            UserId,
            Now);
        var updatedAt = Now.AddDays(1);

        cost.Update(120m, 12m, 0m, "  new note  ", updatedAt);

        Assert.Equal(120m, cost.Cost);
        Assert.Equal(12m, cost.PackagingCost);
        Assert.Equal(0m, cost.OtherCosts);
        Assert.Equal(132m, cost.TotalUnitCost);
        Assert.Equal("new note", cost.Note);
        Assert.Equal(updatedAt, cost.UpdatedAt);
        Assert.Equal(Now, cost.CreatedAt);
        Assert.Equal(UserId, cost.CreatedBy);
    }

    [Fact]
    public void Update_InvalidAmount_ThrowsAndKeepsValues()
    {
        var cost = CostHistory.Create("SKU-1", 100m, 10m, 5m, EffectiveFrom, null, null, Now);

        Assert.Throws<ArgumentOutOfRangeException>(() => cost.Update(-1m, 10m, 5m, null, Now.AddDays(1)));

        Assert.Equal(100m, cost.Cost);
        Assert.Null(cost.UpdatedAt);
    }
}
