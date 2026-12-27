using ClosedXML.Excel;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Core.Reports;
using MpAnalytics.Infrastructure.Reports;

namespace MpAnalytics.UnitTests.Reports;

public sealed class XlsxReportExporterTests
{
    private static readonly DateOnly From = new(2026, 12, 1);
    private static readonly DateOnly To = new(2026, 12, 31);
    private static readonly DateOnly PreviousFrom = new(2026, 11, 1);
    private static readonly DateOnly PreviousTo = new(2026, 11, 30);
    private static readonly DateTimeOffset GeneratedAt = new(2026, 12, 27, 7, 15, 0, TimeSpan.Zero);

    [Fact]
    public void Export_WritesFourSheetsWithSummarySkuDayAndCategoryData()
    {
        var exporter = new XlsxReportExporter();
        var bytes = exporter.Export(CreateDocument());

        Assert.True(bytes.Length > 0);
        Assert.Equal((byte)'P', bytes[0]);
        Assert.Equal((byte)'K', bytes[1]);

        using var stream = new MemoryStream(bytes);
        using var workbook = new XLWorkbook(stream);
        Assert.Equal(
            ["Сводка", "По SKU", "По дням", "По категориям"],
            workbook.Worksheets.Select(sheet => sheet.Name));

        AssertSummarySheet(workbook.Worksheet("Сводка"));
        AssertSkuSheet(workbook.Worksheet("По SKU"));
        AssertDaySheet(workbook.Worksheet("По дням"));
        AssertCategorySheet(workbook.Worksheet("По категориям"));
    }

    [Fact]
    public void Export_WithEmptyMetrics_ProducesSheetsWithoutDataRows()
    {
        var emptyMetrics = new PnlMetrics(
            0m,
            0m,
            0,
            0,
            0,
            0,
            0,
            0,
            0m,
            0m,
            0m,
            null,
            0,
            true);
        var summary = new SummaryMetricsResult(
            From,
            To,
            Marketplace: null,
            PreviousFrom,
            PreviousTo,
            emptyMetrics,
            emptyMetrics,
            [],
            [],
            [],
            []);
        var exporter = new XlsxReportExporter();

        var bytes = exporter.Export(new ReportDocument(
            ReportJob.SummaryType,
            From,
            To,
            null,
            new ReportFilters(null, null, null, null),
            GeneratedAt,
            summary,
            null,
            null,
            null));

        using var stream = new MemoryStream(bytes);
        using var workbook = new XLWorkbook(stream);
        Assert.Equal(
            ["Сводка", "По SKU", "По дням", "По категориям"],
            workbook.Worksheets.Select(sheet => sheet.Name));
        var summarySheet = workbook.Worksheet("Сводка");
        Assert.Equal("Все", summarySheet.Cell("B3").GetString());
        Assert.True(summarySheet.Cell("B18").IsEmpty());
        Assert.Equal("да", summarySheet.Cell("B20").GetString());
        Assert.Equal(1, workbook.Worksheet("По SKU").LastRowUsed()?.RowNumber() ?? 1);
        Assert.Equal(1, workbook.Worksheet("По дням").LastRowUsed()?.RowNumber() ?? 1);
        Assert.Equal(1, workbook.Worksheet("По категориям").LastRowUsed()?.RowNumber() ?? 1);
    }

    [Fact]
    public void Export_AssortmentReport_WritesMetaKpiSkuAndDaySheets()
    {
        var result = new AssortmentMetricsResult(
            From,
            To,
            Marketplace.Wb,
            "Футболки",
            "SKU-A",
            80m,
            95m,
            10m,
            25m,
            1,
            1000m,
            200m,
            800m,
            80m,
            1,
            false,
            new AbcCounts(1, 0, 0),
            new AbcCounts(0, 1, 0),
            new XyzCounts(0, 1, 0),
            1,
            1,
            ["Футболки"],
            [new AssortmentDailyPoint(new DateOnly(2026, 12, 1), 500m, 400m, 2)],
            [
                new AssortmentSkuMetrics(
                    Guid.Parse("00000000-0000-0000-0000-000000000001"),
                    Marketplace.Wb,
                    "SKU-A",
                    "Футболка",
                    "Футболки",
                    1000m,
                    200m,
                    800m,
                    80m,
                    100m,
                    100m,
                    2,
                    1,
                    false,
                    AbcClass.A,
                    AbcClass.B,
                    XyzClass.Y,
                    12.5m,
                    5,
                    true,
                    true),
            ]);
        var document = new ReportDocument(
            ReportJob.AssortmentType,
            From,
            To,
            Marketplace.Wb,
            new ReportFilters("Футболки", "SKU-A", null, null),
            GeneratedAt,
            null,
            result,
            null,
            null);

        var bytes = new XlsxReportExporter().Export(document);

        using var stream = new MemoryStream(bytes);
        using var workbook = new XLWorkbook(stream);
        Assert.Equal(
            ["Ассортимент", "По SKU", "По дням"],
            workbook.Worksheets.Select(sheet => sheet.Name));

        var main = workbook.Worksheet("Ассортимент");
        Assert.Equal("Ассортимент ABC/XYZ", main.Cell("A1").GetString());
        Assert.Equal("01.12.2026 – 31.12.2026", main.Cell("B2").GetString());
        Assert.Equal("WB", main.Cell("B3").GetString());
        Assert.Equal("27.12.2026 10:15 МСК", main.Cell("B4").GetString());
        Assert.Contains("Категория: Футболки", main.Cell("B5").GetString(), StringComparison.Ordinal);
        Assert.Contains("SKU: SKU-A", main.Cell("B5").GetString(), StringComparison.Ordinal);
        Assert.Equal("SKU в отчёте", main.Cell("A8").GetString());
        Assert.Equal(1d, Number(main.Cell("B8")));
        Assert.Equal("GMV выкупленный, ₽", main.Cell("A9").GetString());
        Assert.Equal(1000d, Number(main.Cell("B9")));
        Assert.Equal("Маржинальность, %", main.Cell("A12").GetString());
        Assert.Equal(80d, Number(main.Cell("B12")));
        Assert.Equal("нет", main.Cell("B14").GetString());
        Assert.Equal("1 / 0 / 0", main.Cell("B16").GetString());
        Assert.Equal("0 / 1 / 0", main.Cell("B17").GetString());
        Assert.Equal("0 / 1 / 0", main.Cell("B18").GetString());
        Assert.Equal(1d, Number(main.Cell("B19")));
        Assert.Equal(1d, Number(main.Cell("B20")));
        Assert.Contains("неполная себестоимость", main.Cell("A22").GetString(), StringComparison.OrdinalIgnoreCase);

        var skuSheet = workbook.Worksheet("По SKU");
        Assert.Equal("Маркетплейс", skuSheet.Cell("A1").GetString());
        Assert.Equal("ABC выручка", skuSheet.Cell("J1").GetString());
        Assert.Equal("Новинка", skuSheet.Cell("P1").GetString());
        Assert.Equal("WB", skuSheet.Cell("A2").GetString());
        Assert.Equal("SKU-A", skuSheet.Cell("B2").GetString());
        Assert.Equal(1000d, Number(skuSheet.Cell("E2")));
        Assert.Equal(80d, Number(skuSheet.Cell("H2")));
        Assert.Equal(100d, Number(skuSheet.Cell("I2")));
        Assert.Equal("A", skuSheet.Cell("J2").GetString());
        Assert.Equal("B", skuSheet.Cell("K2").GetString());
        Assert.Equal("Y", skuSheet.Cell("L2").GetString());
        Assert.Equal(12.5d, Number(skuSheet.Cell("M2")));
        Assert.Equal(5d, Number(skuSheet.Cell("N2")));
        Assert.Equal("да", skuSheet.Cell("O2").GetString());
        Assert.Equal("да", skuSheet.Cell("P2").GetString());

        var daySheet = workbook.Worksheet("По дням");
        Assert.Equal("01.12.2026", daySheet.Cell("A2").GetFormattedString());
        Assert.Equal(500d, Number(daySheet.Cell("B2")));
        Assert.Equal(400d, Number(daySheet.Cell("C2")));
        Assert.Equal(2d, Number(daySheet.Cell("D2")));
    }

    [Fact]
    public void Export_StocksReport_WritesMetaKpiWarehouseSkuAndDaySheets()
    {
        var result = new StocksMetricsResult(
            From,
            To,
            Marketplace.Ozon,
            "Кружки",
            "SKU-B",
            "FBO",
            7,
            1400m,
            1,
            1,
            1,
            2,
            3.5m,
            700m,
            5,
            GeneratedAt,
            ["Кружки"],
            ["FBO"],
            [
                new StockDailyPoint(new DateOnly(2026, 12, 1), true, 7, 1),
                new StockDailyPoint(new DateOnly(2026, 12, 2), false, null, null),
            ],
            [new StockWarehouseSummary("FBO", 7, 1, 1, 2, 5)],
            [
                new StockSkuMetrics(
                    Guid.Parse("00000000-0000-0000-0000-000000000002"),
                    Marketplace.Ozon,
                    "SKU-B",
                    "Кружка",
                    "Кружки",
                    true,
                    7,
                    14.5m,
                    20m,
                    0.5m,
                    2,
                    5,
                    3.5m,
                    700m,
                    1000m,
                    300m,
                    1400m,
                    1,
                    false,
                    [new StockWarehouseBreakdown("FBO", 7, 2, 5)]),
            ]);
        var document = new ReportDocument(
            ReportJob.StocksType,
            From,
            To,
            Marketplace.Ozon,
            new ReportFilters("Кружки", "SKU-B", "FBO", null),
            GeneratedAt,
            null,
            null,
            result,
            null);

        var bytes = new XlsxReportExporter().Export(document);

        using var stream = new MemoryStream(bytes);
        using var workbook = new XLWorkbook(stream);
        Assert.Equal(
            ["Стоки", "По складам", "По SKU", "По дням"],
            workbook.Worksheets.Select(sheet => sheet.Name));

        var main = workbook.Worksheet("Стоки");
        Assert.Equal("Стоки и OOS", main.Cell("A1").GetString());
        Assert.Equal("Ozon", main.Cell("B3").GetString());
        Assert.Contains("Склад: FBO", main.Cell("B5").GetString(), StringComparison.Ordinal);
        Assert.Equal("Остаток, ед.", main.Cell("A8").GetString());
        Assert.Equal(7d, Number(main.Cell("B8")));
        Assert.Equal("Стоимость остатка, ₽", main.Cell("A9").GetString());
        Assert.Equal(1400d, Number(main.Cell("B9")));
        Assert.Equal("SKU с нулевым остатком", main.Cell("A12").GetString());
        Assert.Equal(1d, Number(main.Cell("B12")));
        Assert.Equal("OOS-дни", main.Cell("A13").GetString());
        Assert.Equal(2d, Number(main.Cell("B13")));
        Assert.Equal("Упущенные продажи, ед.", main.Cell("A14").GetString());
        Assert.Equal(3.5d, Number(main.Cell("B14")));
        Assert.Equal("Упущенные продажи, ₽", main.Cell("A15").GetString());
        Assert.Equal(700d, Number(main.Cell("B15")));
        Assert.Equal("Наблюдаемые дни", main.Cell("A16").GetString());
        Assert.Equal(5d, Number(main.Cell("B16")));
        Assert.Equal("Последний снимок", main.Cell("A17").GetString());
        Assert.Equal("27.12.2026 10:15 МСК", main.Cell("B17").GetString());
        Assert.Contains("неполная себестоимость", main.Cell("A19").GetString(), StringComparison.OrdinalIgnoreCase);

        var warehouseSheet = workbook.Worksheet("По складам");
        Assert.Equal("Склад", warehouseSheet.Cell("A1").GetString());
        Assert.Equal("FBO", warehouseSheet.Cell("A2").GetString());
        Assert.Equal(7d, Number(warehouseSheet.Cell("B2")));
        Assert.Equal(1d, Number(warehouseSheet.Cell("C2")));
        Assert.Equal(1d, Number(warehouseSheet.Cell("D2")));
        Assert.Equal(2d, Number(warehouseSheet.Cell("E2")));
        Assert.Equal(5d, Number(warehouseSheet.Cell("F2")));

        var skuSheet = workbook.Worksheet("По SKU");
        Assert.Equal("Ozon", skuSheet.Cell("A2").GetString());
        Assert.Equal("SKU-B", skuSheet.Cell("B2").GetString());
        Assert.Equal("Кружка", skuSheet.Cell("C2").GetString());
        Assert.Equal("да", skuSheet.Cell("E2").GetString());
        Assert.Equal(7d, Number(skuSheet.Cell("F2")));
        Assert.Equal(14.5d, Number(skuSheet.Cell("G2")));
        Assert.Equal(20d, Number(skuSheet.Cell("H2")));
        Assert.Equal(2d, Number(skuSheet.Cell("I2")));
        Assert.Equal(5d, Number(skuSheet.Cell("J2")));
        Assert.Equal(3.5d, Number(skuSheet.Cell("K2")));
        Assert.Equal(700d, Number(skuSheet.Cell("L2")));
        Assert.Equal("FBO: 7", skuSheet.Cell("M2").GetString());

        var daySheet = workbook.Worksheet("По дням");
        Assert.Equal("01.12.2026", daySheet.Cell("A2").GetFormattedString());
        Assert.Equal("да", daySheet.Cell("B2").GetString());
        Assert.Equal(7d, Number(daySheet.Cell("C2")));
        Assert.Equal(1d, Number(daySheet.Cell("D2")));
        Assert.Equal("02.12.2026", daySheet.Cell("A3").GetFormattedString());
        Assert.Equal("нет", daySheet.Cell("B3").GetString());
        Assert.True(daySheet.Cell("C3").IsEmpty());
        Assert.True(daySheet.Cell("D3").IsEmpty());
    }

    [Fact]
    public void Export_AdsReport_WritesMetaKpiCampaignSkuAndDaySheets()
    {
        var result = new AdsMetricsResult(
            From,
            To,
            PreviousFrom,
            PreviousTo,
            Marketplace.Wb,
            "Футболки",
            "SKU-A",
            "camp-1",
            new AdsTotals(1000, 50, 1200m, 4500m, 5, 5m, 24m, 26.67m, 3.75m),
            new AdsTotals(800, 40, 1000m, 3000m, 3, 5m, 25m, 33.33m, 3m),
            9000m,
            7000m,
            ["Футболки"],
            [new AdCampaignOption(Marketplace.Wb, "camp-1", "Кампания 1")],
            [new AdDailyPoint(new DateOnly(2026, 12, 1), 1200m, 4500m, 50, 1000, 5)],
            [
                new AdCampaignMetrics(
                    Marketplace.Wb,
                    "camp-1",
                    "Кампания 1",
                    1,
                    1000,
                    50,
                    1200m,
                    4500m,
                    5,
                    5m,
                    24m,
                    26.67m,
                    3.75m),
            ],
            [
                new AdSkuMetrics(
                    Guid.Parse("00000000-0000-0000-0000-000000000003"),
                    Marketplace.Wb,
                    "SKU-A",
                    "Футболка",
                    1000,
                    50,
                    1200m,
                    4500m,
                    5,
                    5m,
                    24m,
                    26.67m,
                    3.75m),
            ]);
        var document = new ReportDocument(
            ReportJob.AdsType,
            From,
            To,
            Marketplace.Wb,
            new ReportFilters("Футболки", "SKU-A", null, "camp-1"),
            GeneratedAt,
            null,
            null,
            null,
            result);

        var bytes = new XlsxReportExporter().Export(document);

        using var stream = new MemoryStream(bytes);
        using var workbook = new XLWorkbook(stream);
        Assert.Equal(
            ["Реклама", "По кампаниям", "По SKU", "По дням"],
            workbook.Worksheets.Select(sheet => sheet.Name));

        var main = workbook.Worksheet("Реклама");
        Assert.Equal("Реклама: ДРР и ROAS", main.Cell("A1").GetString());
        Assert.Contains("Кампания: camp-1", main.Cell("B5").GetString(), StringComparison.Ordinal);
        Assert.Contains("Категория: Футболки", main.Cell("B5").GetString(), StringComparison.Ordinal);
        Assert.Contains("SKU: SKU-A", main.Cell("B5").GetString(), StringComparison.Ordinal);
        Assert.Equal("Показатель", main.Cell("A7").GetString());
        Assert.Equal("Текущий период", main.Cell("B7").GetString());
        Assert.Equal("Предыдущий период", main.Cell("C7").GetString());
        Assert.Equal("Показы", main.Cell("A8").GetString());
        Assert.Equal(1000d, Number(main.Cell("B8")));
        Assert.Equal(800d, Number(main.Cell("C8")));
        Assert.Equal("CTR %", main.Cell("A10").GetString());
        Assert.Equal(5d, Number(main.Cell("B10")));
        Assert.Equal("CPC ₽", main.Cell("A11").GetString());
        Assert.Equal(24d, Number(main.Cell("B11")));
        Assert.Equal("Расходы ₽", main.Cell("A12").GetString());
        Assert.Equal(1200d, Number(main.Cell("B12")));
        Assert.Equal(1000d, Number(main.Cell("C12")));
        Assert.Equal("ДРР %", main.Cell("A15").GetString());
        Assert.Equal(26.67d, Number(main.Cell("B15")));
        Assert.Equal(33.33d, Number(main.Cell("C15")));
        Assert.Equal("ROAS", main.Cell("A16").GetString());
        Assert.Equal(3.75d, Number(main.Cell("B16")));
        Assert.Equal("GMV выкупленный, ₽", main.Cell("A17").GetString());
        Assert.Equal(9000d, Number(main.Cell("B17")));
        Assert.Equal(7000d, Number(main.Cell("C17")));

        var campaignSheet = workbook.Worksheet("По кампаниям");
        Assert.Equal("WB", campaignSheet.Cell("A2").GetString());
        Assert.Equal("camp-1", campaignSheet.Cell("B2").GetString());
        Assert.Equal("Кампания 1", campaignSheet.Cell("C2").GetString());
        Assert.Equal(1d, Number(campaignSheet.Cell("D2")));
        Assert.Equal(1000d, Number(campaignSheet.Cell("E2")));
        Assert.Equal(1200d, Number(campaignSheet.Cell("I2")));
        Assert.Equal(26.67d, Number(campaignSheet.Cell("L2")));
        Assert.Equal(3.75d, Number(campaignSheet.Cell("M2")));

        var skuSheet = workbook.Worksheet("По SKU");
        Assert.Equal("WB", skuSheet.Cell("A2").GetString());
        Assert.Equal("SKU-A", skuSheet.Cell("B2").GetString());
        Assert.Equal("Футболка", skuSheet.Cell("C2").GetString());
        Assert.Equal(1000d, Number(skuSheet.Cell("D2")));
        Assert.Equal(1200d, Number(skuSheet.Cell("H2")));
        Assert.Equal(4500d, Number(skuSheet.Cell("I2")));
        Assert.Equal(26.67d, Number(skuSheet.Cell("K2")));
        Assert.Equal(3.75d, Number(skuSheet.Cell("L2")));

        var daySheet = workbook.Worksheet("По дням");
        Assert.Equal("01.12.2026", daySheet.Cell("A2").GetFormattedString());
        Assert.Equal(1200d, Number(daySheet.Cell("B2")));
        Assert.Equal(4500d, Number(daySheet.Cell("C2")));
        Assert.Equal(50d, Number(daySheet.Cell("D2")));
        Assert.Equal(1000d, Number(daySheet.Cell("E2")));
        Assert.Equal(5d, Number(daySheet.Cell("F2")));
    }

    private static void AssertSummarySheet(IXLWorksheet sheet)
    {
        Assert.Contains("Сводка", sheet.Cell("A1").GetString(), StringComparison.Ordinal);
        Assert.Equal("Период", sheet.Cell("A2").GetString());
        Assert.Equal("01.12.2026 – 31.12.2026", sheet.Cell("B2").GetString());
        Assert.Equal("Маркетплейс", sheet.Cell("A3").GetString());
        Assert.Equal("WB", sheet.Cell("B3").GetString());
        Assert.Equal("Сформировано", sheet.Cell("A4").GetString());
        Assert.Equal("27.12.2026 10:15 МСК", sheet.Cell("B4").GetString());

        Assert.Equal("Показатель", sheet.Cell("A6").GetString());
        Assert.Equal("Текущий период", sheet.Cell("B6").GetString());
        Assert.Equal("Предыдущий период", sheet.Cell("C6").GetString());

        Assert.Equal("GMV заказанный, ₽", sheet.Cell("A7").GetString());
        Assert.Equal("GMV выкупленный, ₽", sheet.Cell("A8").GetString());
        Assert.Equal("Заказы", sheet.Cell("A9").GetString());
        Assert.Equal("Выкупы", sheet.Cell("A10").GetString());
        Assert.Equal("Отмены", sheet.Cell("A11").GetString());
        Assert.Equal("Возвраты", sheet.Cell("A12").GetString());
        Assert.Equal("Единиц заказано", sheet.Cell("A13").GetString());
        Assert.Equal("Единиц выкуплено", sheet.Cell("A14").GetString());
        Assert.Equal("Средний чек, ₽", sheet.Cell("A15").GetString());
        Assert.Equal("COGS, ₽", sheet.Cell("A16").GetString());
        Assert.Equal("Валовая прибыль, ₽", sheet.Cell("A17").GetString());
        Assert.Equal("Маржинальность, %", sheet.Cell("A18").GetString());
        Assert.Equal("Единиц без себестоимости", sheet.Cell("A19").GetString());
        Assert.Equal("COGS полная", sheet.Cell("A20").GetString());

        Assert.Equal(1000d, Number(sheet.Cell("B7")));
        Assert.Equal(800d, Number(sheet.Cell("C7")));
        Assert.Equal(900d, Number(sheet.Cell("B8")));
        Assert.Equal(750d, Number(sheet.Cell("C8")));
        Assert.Equal(5d, Number(sheet.Cell("B9")));
        Assert.Equal(4d, Number(sheet.Cell("C9")));
        Assert.Equal(4d, Number(sheet.Cell("B10")));
        Assert.Equal(3d, Number(sheet.Cell("C10")));
        Assert.Equal(1d, Number(sheet.Cell("B11")));
        Assert.Equal(1d, Number(sheet.Cell("C11")));
        Assert.Equal(0d, Number(sheet.Cell("B12")));
        Assert.Equal(1d, Number(sheet.Cell("C12")));
        Assert.Equal(6d, Number(sheet.Cell("B13")));
        Assert.Equal(5d, Number(sheet.Cell("C13")));
        Assert.Equal(5d, Number(sheet.Cell("B14")));
        Assert.Equal(4d, Number(sheet.Cell("C14")));
        Assert.Equal(200d, Number(sheet.Cell("B15")));
        Assert.Equal(200d, Number(sheet.Cell("C15")));
        Assert.Equal(200d, Number(sheet.Cell("B16")));
        Assert.Equal(150d, Number(sheet.Cell("C16")));
        Assert.Equal(700d, Number(sheet.Cell("B17")));
        Assert.Equal(600d, Number(sheet.Cell("C17")));
        Assert.Equal(77.78d, Number(sheet.Cell("B18")));
        Assert.Equal(80d, Number(sheet.Cell("C18")));
        Assert.Equal(1d, Number(sheet.Cell("B19")));
        Assert.Equal(0d, Number(sheet.Cell("C19")));
        Assert.Equal("нет", sheet.Cell("B20").GetString());
        Assert.Equal("да", sheet.Cell("C20").GetString());
        Assert.Equal("#,##0.00", sheet.Cell("B7").Style.NumberFormat.Format);
        Assert.Equal("0.00", sheet.Cell("B18").Style.NumberFormat.Format);

        Assert.Equal("По маркетплейсам", sheet.Cell("A22").GetString());
        Assert.Equal("Маркетплейс", sheet.Cell("A23").GetString());
        Assert.Equal("GMV заказанный, ₽", sheet.Cell("B23").GetString());
        Assert.Equal("GMV выкупленный, ₽", sheet.Cell("C23").GetString());
        Assert.Equal("Заказы", sheet.Cell("D23").GetString());
        Assert.Equal("Выкупы", sheet.Cell("E23").GetString());
        Assert.Equal("Отмены", sheet.Cell("F23").GetString());
        Assert.Equal("Возвраты", sheet.Cell("G23").GetString());
        Assert.Equal("COGS, ₽", sheet.Cell("H23").GetString());
        Assert.Equal("Валовая прибыль, ₽", sheet.Cell("I23").GetString());
        Assert.Equal("Маржинальность, %", sheet.Cell("J23").GetString());

        Assert.Equal("WB", sheet.Cell("A24").GetString());
        Assert.Equal(1000d, Number(sheet.Cell("B24")));
        Assert.Equal(900d, Number(sheet.Cell("C24")));
        Assert.Equal(5d, Number(sheet.Cell("D24")));
        Assert.Equal(4d, Number(sheet.Cell("E24")));
        Assert.Equal(1d, Number(sheet.Cell("F24")));
        Assert.Equal(0d, Number(sheet.Cell("G24")));
        Assert.Equal(200d, Number(sheet.Cell("H24")));
        Assert.Equal(700d, Number(sheet.Cell("I24")));
        Assert.Equal(77.78d, Number(sheet.Cell("J24")));

        Assert.Equal("Ozon", sheet.Cell("A25").GetString());
        Assert.Equal(300d, Number(sheet.Cell("B25")));
        Assert.Equal(250d, Number(sheet.Cell("C25")));
        Assert.Equal(2d, Number(sheet.Cell("D25")));
        Assert.Equal(2d, Number(sheet.Cell("E25")));
        Assert.Equal(0d, Number(sheet.Cell("F25")));
        Assert.Equal(0d, Number(sheet.Cell("G25")));
        Assert.Equal(50d, Number(sheet.Cell("H25")));
        Assert.Equal(200d, Number(sheet.Cell("I25")));
        Assert.Equal(80d, Number(sheet.Cell("J25")));

        Assert.Contains(
            "нет данных",
            sheet.Cell("A27").GetString(),
            StringComparison.OrdinalIgnoreCase);
    }

    private static void AssertSkuSheet(IXLWorksheet sheet)
    {
        Assert.Equal("Маркетплейс", sheet.Cell("A1").GetString());
        Assert.Equal("SKU", sheet.Cell("B1").GetString());
        Assert.Equal("Название", sheet.Cell("C1").GetString());
        Assert.Equal("Категория", sheet.Cell("D1").GetString());
        Assert.Equal("Заказано, ед.", sheet.Cell("E1").GetString());
        Assert.Equal("GMV заказанный, ₽", sheet.Cell("F1").GetString());
        Assert.Equal("Выкуплено, ед.", sheet.Cell("G1").GetString());
        Assert.Equal("GMV выкупленный, ₽", sheet.Cell("H1").GetString());
        Assert.Equal("Возвраты", sheet.Cell("I1").GetString());
        Assert.Equal("COGS, ₽", sheet.Cell("J1").GetString());
        Assert.Equal("Валовая прибыль, ₽", sheet.Cell("K1").GetString());
        Assert.Equal("Маржинальность, %", sheet.Cell("L1").GetString());
        Assert.Equal("Ед. без себестоимости", sheet.Cell("M1").GetString());

        Assert.Equal(2, sheet.LastRowUsed()?.RowNumber());
        Assert.Equal("WB", sheet.Cell("A2").GetString());
        Assert.Equal("SKU-A", sheet.Cell("B2").GetString());
        Assert.Equal("Футболка", sheet.Cell("C2").GetString());
        Assert.Equal("Футболки", sheet.Cell("D2").GetString());
        Assert.Equal(6d, Number(sheet.Cell("E2")));
        Assert.Equal(1000d, Number(sheet.Cell("F2")));
        Assert.Equal(5d, Number(sheet.Cell("G2")));
        Assert.Equal(900d, Number(sheet.Cell("H2")));
        Assert.Equal(0d, Number(sheet.Cell("I2")));
        Assert.Equal(200d, Number(sheet.Cell("J2")));
        Assert.Equal(700d, Number(sheet.Cell("K2")));
        Assert.Equal(77.78d, Number(sheet.Cell("L2")));
        Assert.Equal(1d, Number(sheet.Cell("M2")));
    }

    private static void AssertDaySheet(IXLWorksheet sheet)
    {
        Assert.Equal("Дата", sheet.Cell("A1").GetString());
        Assert.Equal("GMV заказанный, ₽", sheet.Cell("B1").GetString());
        Assert.Equal("GMV выкупленный, ₽", sheet.Cell("C1").GetString());
        Assert.Equal("Заказы", sheet.Cell("D1").GetString());
        Assert.Equal("Выкупы", sheet.Cell("E1").GetString());
        Assert.Equal("Отмены", sheet.Cell("F1").GetString());
        Assert.Equal("Возвраты", sheet.Cell("G1").GetString());
        Assert.Equal("COGS, ₽", sheet.Cell("H1").GetString());
        Assert.Equal("Валовая прибыль, ₽", sheet.Cell("I1").GetString());

        Assert.Equal(2, sheet.LastRowUsed()?.RowNumber());
        Assert.Equal("01.12.2026", sheet.Cell("A2").GetFormattedString());
        Assert.Equal(500d, Number(sheet.Cell("B2")));
        Assert.Equal(400d, Number(sheet.Cell("C2")));
        Assert.Equal(2d, Number(sheet.Cell("D2")));
        Assert.Equal(2d, Number(sheet.Cell("E2")));
        Assert.Equal(0d, Number(sheet.Cell("F2")));
        Assert.Equal(0d, Number(sheet.Cell("G2")));
        Assert.Equal(100d, Number(sheet.Cell("H2")));
        Assert.Equal(300d, Number(sheet.Cell("I2")));
    }

    private static void AssertCategorySheet(IXLWorksheet sheet)
    {
        Assert.Equal("Категория", sheet.Cell("A1").GetString());
        Assert.Equal("GMV заказанный, ₽", sheet.Cell("B1").GetString());
        Assert.Equal("GMV выкупленный, ₽", sheet.Cell("C1").GetString());
        Assert.Equal("Заказы", sheet.Cell("D1").GetString());
        Assert.Equal("Выкупы", sheet.Cell("E1").GetString());
        Assert.Equal("COGS, ₽", sheet.Cell("F1").GetString());
        Assert.Equal("Валовая прибыль, ₽", sheet.Cell("G1").GetString());
        Assert.Equal("Маржинальность, %", sheet.Cell("H1").GetString());

        Assert.Equal(2, sheet.LastRowUsed()?.RowNumber());
        Assert.Equal("Футболки", sheet.Cell("A2").GetString());
        Assert.Equal(500d, Number(sheet.Cell("B2")));
        Assert.Equal(400d, Number(sheet.Cell("C2")));
        Assert.Equal(1d, Number(sheet.Cell("D2")));
        Assert.Equal(1d, Number(sheet.Cell("E2")));
        Assert.Equal(100d, Number(sheet.Cell("F2")));
        Assert.Equal(300d, Number(sheet.Cell("G2")));
        Assert.Equal(75d, Number(sheet.Cell("H2")));
    }

    private static ReportDocument CreateDocument()
    {
        var current = new PnlMetrics(1000m, 900m, 5, 4, 1, 0, 6, 5, 200m, 200m, 700m, 77.78m, 1, false);
        var previous = new PnlMetrics(800m, 750m, 4, 3, 1, 1, 5, 4, 200m, 150m, 600m, 80.00m, 0, true);
        var ozon = new PnlMetrics(300m, 250m, 2, 2, 0, 0, 2, 2, 150m, 50m, 200m, 80.00m, 0, true);
        var summary = new SummaryMetricsResult(
            From,
            To,
            Marketplace.Wb,
            PreviousFrom,
            PreviousTo,
            current,
            previous,
            [
                new MarketplaceMetrics(Marketplace.Wb, current),
                new MarketplaceMetrics(Marketplace.Ozon, ozon),
            ],
            [
                new DailyMetricsPoint(
                    new DateOnly(2026, 12, 1),
                    500m,
                    400m,
                    2,
                    2,
                    0,
                    0,
                    3,
                    2,
                    100m,
                    300m,
                    75.00m,
                    0),
            ],
            [
                new SkuMetricsRow(
                    Guid.Parse("00000000-0000-0000-0000-000000000001"),
                    Marketplace.Wb,
                    "SKU-A",
                    "Футболка",
                    "Футболки",
                    current),
            ],
            [
                new CategoryMetricsRow(
                    "Футболки",
                    new PnlMetrics(500m, 400m, 1, 1, 0, 0, 2, 1, 500m, 100m, 300m, 75.00m, 0, true)),
            ]);
        return new ReportDocument(
            ReportJob.SummaryType,
            From,
            To,
            Marketplace.Wb,
            new ReportFilters(null, null, null, null),
            GeneratedAt,
            summary,
            null,
            null,
            null);
    }

    private static double Number(IXLCell cell) => cell.GetValue<double>();
}
