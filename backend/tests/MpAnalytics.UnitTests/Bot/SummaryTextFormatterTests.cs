using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Bot;
using MpAnalytics.Core.Metrics;

namespace MpAnalytics.UnitTests.Bot;

public sealed class SummaryTextFormatterTests
{
    private static readonly PnlMetrics FilledCurrent = new(
        GmvOrdered: 1234567.50m,
        GmvBought: 1000000m,
        Orders: 10,
        Buyouts: 8,
        Cancellations: 1,
        Returns: 1,
        UnitsOrdered: 12,
        UnitsBought: 9,
        AverageCheck: 125000m,
        Cogs: 400000m,
        GrossProfit: 600000m,
        GrossMarginPercent: 60m,
        UnitsWithoutCost: 2,
        CogsComplete: false);

    private static readonly PnlMetrics FilledPrevious = new(
        GmvOrdered: 900000m,
        GmvBought: 800000m,
        Orders: 9,
        Buyouts: 7,
        Cancellations: 1,
        Returns: 1,
        UnitsOrdered: 10,
        UnitsBought: 8,
        AverageCheck: 100000m,
        Cogs: 300000m,
        GrossProfit: 500000m,
        GrossMarginPercent: 50m,
        UnitsWithoutCost: 0,
        CogsComplete: true);

    [Fact]
    public void Format_FullSummary_ContainsPeriodMetricsComparisonMarketplacesAndWarning()
    {
        var byMarketplace = new MarketplaceMetrics[]
        {
            new(
                Marketplace.Wb,
                FilledCurrent with { GmvOrdered = 700000m, GmvBought = 600000m, GrossProfit = 350000m }),
            new(
                Marketplace.Ozon,
                FilledCurrent with { GmvOrdered = 534567.50m, GmvBought = 400000m, GrossProfit = 250000m }),
        };
        var summary = CreateSummary(FilledCurrent, FilledPrevious, byMarketplace);

        var text = SummaryTextFormatter.Format(summary);

        Assert.Contains("Сводка за 01.12.2026 – 07.12.2026", text);
        Assert.Contains("GMV заказанный: 1 234 567,50 ₽", text);
        Assert.Contains("GMV выкупленный: 1 000 000,00 ₽ (+25,0% к прошлому периоду)", text);
        Assert.Contains("Заказы: 10 · Выкупы: 8 · Отмены: 1 · Возвраты: 1", text);
        Assert.Contains("Средний чек: 125 000,00 ₽", text);
        Assert.Contains("COGS: 400 000,00 ₽", text);
        Assert.Contains("Валовая прибыль: 600 000,00 ₽ (маржа 60,00%)", text);
        Assert.Contains("Внимание: COGS неполная — 2 ед. без себестоимости", text);
        Assert.Contains("WB: заказано 700 000,00 ₽, выкуплено 600 000,00 ₽, прибыль 350 000,00 ₽", text);
        Assert.Contains("Ozon: заказано 534 567,50 ₽, выкуплено 400 000,00 ₽, прибыль 250 000,00 ₽", text);
        Assert.Contains(
            "Сводка P&L показывает валовую прибыль (GMV − COGS); комиссии, логистика и unit-экономика — в дашборде «Финансы».",
            text);
    }

    [Fact]
    public void Format_ZeroRevenue_OmitsMarginComparisonAndCompleteCogsWarning()
    {
        var empty = new PnlMetrics(
            GmvOrdered: 0m,
            GmvBought: 0m,
            Orders: 0,
            Buyouts: 0,
            Cancellations: 0,
            Returns: 0,
            UnitsOrdered: 0,
            UnitsBought: 0,
            AverageCheck: 0m,
            Cogs: 0m,
            GrossProfit: 0m,
            GrossMarginPercent: null,
            UnitsWithoutCost: 0,
            CogsComplete: true);
        var summary = CreateSummary(empty, empty with { CogsComplete = false });

        var text = SummaryTextFormatter.Format(summary);

        Assert.Contains("GMV заказанный: 0,00 ₽", text);
        Assert.Contains("GMV выкупленный: 0,00 ₽", text);
        Assert.DoesNotContain("к прошлому периоду", text);
        Assert.Contains("Валовая прибыль: 0,00 ₽ (маржа н/д)", text);
        Assert.DoesNotContain("COGS неполная", text);
        Assert.DoesNotContain("WB:", text);
        Assert.DoesNotContain("Ozon:", text);
    }

    [Fact]
    public void Format_Decrease_ShowsNegativePercentChange()
    {
        var current = FilledCurrent with { GmvBought = 700000m, GrossMarginPercent = null };
        var previous = FilledPrevious with { GmvBought = 1000000m };

        var text = SummaryTextFormatter.Format(CreateSummary(current, previous));

        Assert.Contains("GMV выкупленный: 700 000,00 ₽ (-30,0% к прошлому периоду)", text);
        Assert.Contains("(маржа н/д)", text);
    }

    [Fact]
    public void FormatMoney_FormatsRublesWithRussianSeparators()
    {
        Assert.Equal("1 234 567,89 ₽", SummaryTextFormatter.FormatMoney(1234567.89m));
        Assert.Equal("0,00 ₽", SummaryTextFormatter.FormatMoney(0m));
        Assert.Equal("-1 234,50 ₽", SummaryTextFormatter.FormatMoney(-1234.5m));
    }

    private static SummaryMetricsResult CreateSummary(
        PnlMetrics current,
        PnlMetrics previous,
        IReadOnlyList<MarketplaceMetrics>? byMarketplace = null)
        => new(
            new DateOnly(2026, 12, 1),
            new DateOnly(2026, 12, 7),
            Marketplace: null,
            new DateOnly(2026, 11, 24),
            new DateOnly(2026, 11, 30),
            current,
            previous,
            byMarketplace ?? [],
            [],
            [],
            []);
}
