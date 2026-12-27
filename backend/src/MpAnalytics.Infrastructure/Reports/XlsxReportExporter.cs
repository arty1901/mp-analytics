using System.Globalization;
using ClosedXML.Excel;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Core.Reports;

namespace MpAnalytics.Infrastructure.Reports;

public sealed class XlsxReportExporter : IReportExporter
{
    private const string MoneyFormat = "#,##0.00";
    private const string PercentFormat = "0.00";
    private const string DateFormat = "dd.MM.yyyy";
    private const string DateTimeFormat = "dd.MM.yyyy HH:mm";
    private const string UnavailableNote =
        "Комиссия, логистика, хранение и эквайринг не синхронизированы — нет данных (см. docs/metrics.md).";

    public byte[] Export(ReportDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        using var workbook = new XLWorkbook();
        workbook.Properties.Title = "MP Analytics report";
        workbook.Properties.Author = "MP Analytics";

        switch (document.Type)
        {
            case ReportJob.SummaryType:
                ExportSummary(workbook, document);
                break;
            case ReportJob.AssortmentType:
                ExportAssortment(workbook, document);
                break;
            case ReportJob.StocksType:
                ExportStocks(workbook, document);
                break;
            case ReportJob.AdsType:
                ExportAds(workbook, document);
                break;
            default:
                throw new InvalidOperationException($"Unsupported report type '{document.Type}'.");
        }

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static void ExportSummary(XLWorkbook workbook, ReportDocument document)
    {
        var summary = document.Summary
            ?? throw new InvalidOperationException("Summary metrics are missing.");
        WriteSummarySheet(workbook.Worksheets.Add("Сводка"), document, summary);
        WriteSkuSheet(workbook.Worksheets.Add("По SKU"), summary);
        WriteDaySheet(workbook.Worksheets.Add("По дням"), summary);
        WriteCategorySheet(workbook.Worksheets.Add("По категориям"), summary);
    }

    private static void ExportAssortment(XLWorkbook workbook, ReportDocument document)
    {
        var result = document.Assortment
            ?? throw new InvalidOperationException("Assortment metrics are missing.");
        WriteAssortmentSheet(workbook.Worksheets.Add("Ассортимент"), document, result);
        WriteAssortmentSkuSheet(workbook.Worksheets.Add("По SKU"), result);
        WriteAssortmentDaySheet(workbook.Worksheets.Add("По дням"), result);
    }

    private static void ExportStocks(XLWorkbook workbook, ReportDocument document)
    {
        var result = document.Stocks
            ?? throw new InvalidOperationException("Stocks metrics are missing.");
        WriteStocksSheet(workbook.Worksheets.Add("Стоки"), document, result);
        WriteWarehouseSheet(workbook.Worksheets.Add("По складам"), result);
        WriteStocksSkuSheet(workbook.Worksheets.Add("По SKU"), result);
        WriteStocksDaySheet(workbook.Worksheets.Add("По дням"), result);
    }

    private static void ExportAds(XLWorkbook workbook, ReportDocument document)
    {
        var result = document.Ads
            ?? throw new InvalidOperationException("Ads metrics are missing.");
        WriteAdsSheet(workbook.Worksheets.Add("Реклама"), document, result);
        WriteCampaignSheet(workbook.Worksheets.Add("По кампаниям"), result);
        WriteAdsSkuSheet(workbook.Worksheets.Add("По SKU"), result);
        WriteAdsDaySheet(workbook.Worksheets.Add("По дням"), result);
    }

    private static void WriteSummarySheet(
        IXLWorksheet sheet,
        ReportDocument document,
        SummaryMetricsResult metrics)
    {
        sheet.Cell("A1").Value = "Сводка P&L";
        sheet.Cell("A1").Style.Font.Bold = true;
        sheet.Cell("A1").Style.Font.FontSize = 14;

        sheet.Cell("A2").Value = "Период";
        sheet.Cell("B2").Value = $"{FormatDate(document.From)} – {FormatDate(document.To)}";
        sheet.Cell("A3").Value = "Маркетплейс";
        sheet.Cell("B3").Value = MarketplaceLabel(document.Marketplace);
        sheet.Cell("A4").Value = "Сформировано";
        sheet.Cell("B4").Value =
            $"{document.GeneratedAt.ToOffset(MoscowTime.Offset).ToString(DateTimeFormat, CultureInfo.InvariantCulture)} МСК";

        sheet.Cell("A6").Value = "Показатель";
        sheet.Cell("B6").Value = "Текущий период";
        sheet.Cell("C6").Value = "Предыдущий период";
        StyleHeader(sheet, 6, 3);

        var current = metrics.Current;
        var previous = metrics.Previous;
        WriteMoneyRow(sheet, 7, "GMV заказанный, ₽", current.GmvOrdered, previous.GmvOrdered);
        WriteMoneyRow(sheet, 8, "GMV выкупленный, ₽", current.GmvBought, previous.GmvBought);
        WriteIntegerRow(sheet, 9, "Заказы", current.Orders, previous.Orders);
        WriteIntegerRow(sheet, 10, "Выкупы", current.Buyouts, previous.Buyouts);
        WriteIntegerRow(sheet, 11, "Отмены", current.Cancellations, previous.Cancellations);
        WriteIntegerRow(sheet, 12, "Возвраты", current.Returns, previous.Returns);
        WriteIntegerRow(sheet, 13, "Единиц заказано", current.UnitsOrdered, previous.UnitsOrdered);
        WriteIntegerRow(sheet, 14, "Единиц выкуплено", current.UnitsBought, previous.UnitsBought);
        WriteMoneyRow(sheet, 15, "Средний чек, ₽", current.AverageCheck, previous.AverageCheck);
        WriteMoneyRow(sheet, 16, "COGS, ₽", current.Cogs, previous.Cogs);
        WriteMoneyRow(sheet, 17, "Валовая прибыль, ₽", current.GrossProfit, previous.GrossProfit);
        WritePercentRow(sheet, 18, "Маржинальность, %", current.GrossMarginPercent, previous.GrossMarginPercent);
        WriteIntegerRow(sheet, 19, "Единиц без себестоимости", current.UnitsWithoutCost, previous.UnitsWithoutCost);
        WriteBoolRow(sheet, 20, "COGS полная", current.CogsComplete, previous.CogsComplete);

        sheet.Cell("A22").Value = "По маркетплейсам";
        sheet.Cell("A22").Style.Font.Bold = true;
        string[] marketplaceHeaders =
        [
            "Маркетплейс",
            "GMV заказанный, ₽",
            "GMV выкупленный, ₽",
            "Заказы",
            "Выкупы",
            "Отмены",
            "Возвраты",
            "COGS, ₽",
            "Валовая прибыль, ₽",
            "Маржинальность, %",
        ];
        WriteHeaderRow(sheet, 23, marketplaceHeaders);

        var row = 24;
        foreach (var marketplace in metrics.ByMarketplace)
        {
            var values = marketplace.Metrics;
            sheet.Cell(row, 1).Value = MarketplaceLabel(marketplace.Marketplace);
            SetMoney(sheet.Cell(row, 2), values.GmvOrdered);
            SetMoney(sheet.Cell(row, 3), values.GmvBought);
            SetInteger(sheet.Cell(row, 4), values.Orders);
            SetInteger(sheet.Cell(row, 5), values.Buyouts);
            SetInteger(sheet.Cell(row, 6), values.Cancellations);
            SetInteger(sheet.Cell(row, 7), values.Returns);
            SetMoney(sheet.Cell(row, 8), values.Cogs);
            SetMoney(sheet.Cell(row, 9), values.GrossProfit);
            SetPercent(sheet.Cell(row, 10), values.GrossMarginPercent);
            row++;
        }

        sheet.Columns(1, 10).AdjustToContents();
        sheet.Cell(row + 1, 1).Value = UnavailableNote;
        sheet.Cell(row + 1, 1).Style.Font.Italic = true;
    }

    private static void WriteAssortmentSheet(
        IXLWorksheet sheet,
        ReportDocument document,
        AssortmentMetricsResult result)
    {
        WriteDocumentHeader(sheet, "Ассортимент ABC/XYZ", document);
        sheet.Cell("A7").Value = "Показатель";
        sheet.Cell("B7").Value = "Значение";
        StyleHeader(sheet, 7, 2);

        sheet.Cell("A8").Value = "SKU в отчёте";
        SetInteger(sheet.Cell("B8"), result.ProductCount);
        sheet.Cell("A9").Value = "GMV выкупленный, ₽";
        SetMoney(sheet.Cell("B9"), result.GmvBought);
        sheet.Cell("A10").Value = "COGS, ₽";
        SetMoney(sheet.Cell("B10"), result.Cogs);
        sheet.Cell("A11").Value = "Валовая прибыль, ₽";
        SetMoney(sheet.Cell("B11"), result.GrossProfit);
        sheet.Cell("A12").Value = "Маржинальность, %";
        SetPercent(sheet.Cell("B12"), result.GrossMarginPercent);
        sheet.Cell("A13").Value = "Единиц без себестоимости";
        SetInteger(sheet.Cell("B13"), result.UnitsWithoutCost);
        sheet.Cell("A14").Value = "COGS полная";
        sheet.Cell("B14").Value = BoolLabel(result.CogsComplete);
        sheet.Cell("A15").Value = "Пороги ABC";
        sheet.Cell("B15").Value = string.Create(
            CultureInfo.InvariantCulture,
            $"{result.AbcThresholdA:0.##} / {result.AbcThresholdB:0.##} %");
        sheet.Cell("A16").Value = "ABC по выручке (A/B/C)";
        sheet.Cell("B16").Value = FormatAbcCounts(result.AbcRevenueCounts);
        sheet.Cell("A17").Value = "ABC по прибыли (A/B/C)";
        sheet.Cell("B17").Value = FormatAbcCounts(result.AbcProfitCounts);
        sheet.Cell("A18").Value = "XYZ (X/Y/Z)";
        sheet.Cell("B18").Value = string.Create(
            CultureInfo.InvariantCulture,
            $"{result.XyzCounts.X} / {result.XyzCounts.Y} / {result.XyzCounts.Z}");
        sheet.Cell("A19").Value = "Неликвид, SKU";
        SetInteger(sheet.Cell("B19"), result.DeadStockCount);
        sheet.Cell("A20").Value = "Новинки, SKU";
        SetInteger(sheet.Cell("B20"), result.NewCount);

        if (!result.CogsComplete)
        {
            sheet.Cell("A22").Value =
                "Внимание: неполная себестоимость — часть единиц продана без COGS.";
            sheet.Cell("A22").Style.Font.Italic = true;
        }

        sheet.Columns(1, 2).AdjustToContents();
    }

    private static void WriteAssortmentSkuSheet(IXLWorksheet sheet, AssortmentMetricsResult result)
    {
        string[] headers =
        [
            "Маркетплейс",
            "SKU",
            "Название",
            "Категория",
            "GMV выкупленный, ₽",
            "COGS, ₽",
            "Валовая прибыль, ₽",
            "Маржинальность, %",
            "Доля GMV, %",
            "ABC выручка",
            "ABC прибыль",
            "XYZ",
            "CV %",
            "Остаток",
            "Неликвид",
            "Новинка",
        ];
        WriteHeaderRow(sheet, 1, headers);

        var row = 2;
        foreach (var sku in result.BySku)
        {
            sheet.Cell(row, 1).Value = MarketplaceLabel(sku.Marketplace);
            SetText(sheet.Cell(row, 2), sku.VendorCode);
            SetText(sheet.Cell(row, 3), sku.Title);
            SetText(sheet.Cell(row, 4), sku.Category);
            SetMoney(sheet.Cell(row, 5), sku.GmvBought);
            SetMoney(sheet.Cell(row, 6), sku.Cogs);
            SetMoney(sheet.Cell(row, 7), sku.GrossProfit);
            SetPercent(sheet.Cell(row, 8), sku.GrossMarginPercent);
            SetPercent(sheet.Cell(row, 9), sku.GmvSharePercent);
            sheet.Cell(row, 10).Value = sku.AbcRevenue.ToString();
            sheet.Cell(row, 11).Value = sku.AbcProfit.ToString();
            sheet.Cell(row, 12).Value = sku.Xyz.ToString();
            SetPercent(sheet.Cell(row, 13), sku.CoefficientOfVariationPercent);
            SetInteger(sheet.Cell(row, 14), sku.LatestStock);
            sheet.Cell(row, 15).Value = BoolLabel(sku.DeadStock);
            sheet.Cell(row, 16).Value = BoolLabel(sku.IsNew);
            row++;
        }

        sheet.Columns(1, headers.Length).AdjustToContents();
    }

    private static void WriteAssortmentDaySheet(IXLWorksheet sheet, AssortmentMetricsResult result)
    {
        string[] headers = ["Дата", "GMV выкупленный, ₽", "Валовая прибыль, ₽", "Единиц выкуплено"];
        WriteHeaderRow(sheet, 1, headers);

        var row = 2;
        foreach (var point in result.Series)
        {
            SetDate(sheet.Cell(row, 1), point.Date);
            SetMoney(sheet.Cell(row, 2), point.GmvBought);
            SetMoney(sheet.Cell(row, 3), point.GrossProfit);
            SetInteger(sheet.Cell(row, 4), point.UnitsBought);
            row++;
        }

        sheet.Columns(1, headers.Length).AdjustToContents();
    }

    private static void WriteStocksSheet(
        IXLWorksheet sheet,
        ReportDocument document,
        StocksMetricsResult result)
    {
        WriteDocumentHeader(sheet, "Стоки и OOS", document);
        sheet.Cell("A7").Value = "Показатель";
        sheet.Cell("B7").Value = "Значение";
        StyleHeader(sheet, 7, 2);

        sheet.Cell("A8").Value = "Остаток, ед.";
        SetInteger(sheet.Cell("B8"), result.TotalStockUnits);
        sheet.Cell("A9").Value = "Стоимость остатка, ₽";
        SetMoney(sheet.Cell("B9"), result.TotalStockValue);
        sheet.Cell("A10").Value = "Единиц без себестоимости";
        SetInteger(sheet.Cell("B10"), result.StockUnitsWithoutCost);
        sheet.Cell("A11").Value = "SKU";
        SetInteger(sheet.Cell("B11"), result.SkuCount);
        sheet.Cell("A12").Value = "SKU с нулевым остатком";
        SetInteger(sheet.Cell("B12"), result.ZeroStockSkuCount);
        sheet.Cell("A13").Value = "OOS-дни";
        SetInteger(sheet.Cell("B13"), result.TotalOosDays);
        sheet.Cell("A14").Value = "Упущенные продажи, ед.";
        SetMoney(sheet.Cell("B14"), result.LostSalesUnits);
        sheet.Cell("A15").Value = "Упущенные продажи, ₽";
        SetMoney(sheet.Cell("B15"), result.LostSalesEstimate);
        sheet.Cell("A16").Value = "Наблюдаемые дни";
        SetInteger(sheet.Cell("B16"), result.ObservedDays);
        sheet.Cell("A17").Value = "Последний снимок";
        if (result.LatestCapturedAt is { } capturedAt)
        {
            sheet.Cell("B17").Value =
                $"{capturedAt.ToOffset(MoscowTime.Offset).ToString(DateTimeFormat, CultureInfo.InvariantCulture)} МСК";
        }

        if (result.StockUnitsWithoutCost > 0)
        {
            sheet.Cell("A19").Value =
                "Внимание: неполная себестоимость — часть остатка без COGS.";
            sheet.Cell("A19").Style.Font.Italic = true;
        }

        sheet.Columns(1, 2).AdjustToContents();
    }

    private static void WriteWarehouseSheet(IXLWorksheet sheet, StocksMetricsResult result)
    {
        string[] headers =
        [
            "Склад",
            "Остаток, ед.",
            "SKU",
            "SKU с нулевым остатком",
            "OOS-дни",
            "Наблюдаемые дни",
        ];
        WriteHeaderRow(sheet, 1, headers);

        var row = 2;
        foreach (var warehouse in result.ByWarehouse)
        {
            SetText(sheet.Cell(row, 1), warehouse.WarehouseName);
            SetInteger(sheet.Cell(row, 2), warehouse.StockUnits);
            SetInteger(sheet.Cell(row, 3), warehouse.SkuCount);
            SetInteger(sheet.Cell(row, 4), warehouse.ZeroStockSkuCount);
            SetInteger(sheet.Cell(row, 5), warehouse.OosDays);
            SetInteger(sheet.Cell(row, 6), warehouse.ObservedDays);
            row++;
        }

        sheet.Columns(1, headers.Length).AdjustToContents();
    }

    private static void WriteStocksSkuSheet(IXLWorksheet sheet, StocksMetricsResult result)
    {
        string[] headers =
        [
            "Маркетплейс",
            "SKU",
            "Название",
            "Категория",
            "Остаток известен",
            "Остаток",
            "Дней запаса",
            "Оборачиваемость, дней",
            "OOS-дни",
            "Наблюдаемые дни",
            "Упущенные продажи, ед.",
            "Упущенные продажи, ₽",
            "Склады",
        ];
        WriteHeaderRow(sheet, 1, headers);

        var row = 2;
        foreach (var sku in result.BySku)
        {
            sheet.Cell(row, 1).Value = MarketplaceLabel(sku.Marketplace);
            SetText(sheet.Cell(row, 2), sku.VendorCode);
            SetText(sheet.Cell(row, 3), sku.Title);
            SetText(sheet.Cell(row, 4), sku.Category);
            sheet.Cell(row, 5).Value = BoolLabel(sku.StockKnown);
            SetInteger(sheet.Cell(row, 6), sku.CurrentStock);
            SetDecimal(sheet.Cell(row, 7), sku.DaysOfCover);
            SetDecimal(sheet.Cell(row, 8), sku.TurnoverDays);
            SetInteger(sheet.Cell(row, 9), sku.OosDays);
            SetInteger(sheet.Cell(row, 10), sku.ObservedDays);
            SetMoney(sheet.Cell(row, 11), sku.LostSalesUnits);
            SetMoney(sheet.Cell(row, 12), sku.LostSalesEstimate);
            SetText(
                sheet.Cell(row, 13),
                string.Join("; ", sku.Warehouses.Select(warehouse => $"{warehouse.WarehouseName}: {warehouse.Quantity}")));
            row++;
        }

        sheet.Columns(1, headers.Length).AdjustToContents();
    }

    private static void WriteStocksDaySheet(IXLWorksheet sheet, StocksMetricsResult result)
    {
        string[] headers = ["Дата", "Наблюдаем", "Остаток", "SKU с нулевым остатком"];
        WriteHeaderRow(sheet, 1, headers);

        var row = 2;
        foreach (var point in result.Series)
        {
            SetDate(sheet.Cell(row, 1), point.Date);
            sheet.Cell(row, 2).Value = BoolLabel(point.Observed);
            if (point.StockUnits is { } stockUnits)
            {
                SetInteger(sheet.Cell(row, 3), stockUnits);
            }

            if (point.OosSkuCount is { } oosSkuCount)
            {
                SetInteger(sheet.Cell(row, 4), oosSkuCount);
            }

            row++;
        }

        sheet.Columns(1, headers.Length).AdjustToContents();
    }

    private static void WriteAdsSheet(IXLWorksheet sheet, ReportDocument document, AdsMetricsResult result)
    {
        WriteDocumentHeader(sheet, "Реклама: ДРР и ROAS", document);
        sheet.Cell("A7").Value = "Показатель";
        sheet.Cell("B7").Value = "Текущий период";
        sheet.Cell("C7").Value = "Предыдущий период";
        StyleHeader(sheet, 7, 3);

        var current = result.Current;
        var previous = result.Previous;
        WriteIntegerRow(sheet, 8, "Показы", current.Impressions, previous.Impressions);
        WriteIntegerRow(sheet, 9, "Клики", current.Clicks, previous.Clicks);
        WritePercentRow(sheet, 10, "CTR %", current.CtrPercent, previous.CtrPercent);
        WriteDecimalRow(sheet, 11, "CPC ₽", current.Cpc, previous.Cpc);
        WriteMoneyRow(sheet, 12, "Расходы ₽", current.Spend, previous.Spend);
        WriteMoneyRow(
            sheet,
            13,
            "Атрибутированная выручка ₽",
            current.AttributedRevenue,
            previous.AttributedRevenue);
        WriteIntegerRow(sheet, 14, "Заказы", current.Orders, previous.Orders);
        WritePercentRow(sheet, 15, "ДРР %", current.DrrPercent, previous.DrrPercent);
        WriteDecimalRow(sheet, 16, "ROAS", current.Roas, previous.Roas);
        WriteMoneyRow(sheet, 17, "GMV выкупленный, ₽", result.GmvBought, result.PreviousGmvBought);

        sheet.Columns(1, 3).AdjustToContents();
    }

    private static void WriteCampaignSheet(IXLWorksheet sheet, AdsMetricsResult result)
    {
        string[] headers =
        [
            "Маркетплейс",
            "Кампания",
            "Название",
            "SKU",
            "Показы",
            "Клики",
            "CTR %",
            "CPC ₽",
            "Расходы ₽",
            "Атрибутированная выручка ₽",
            "Заказы",
            "ДРР %",
            "ROAS",
        ];
        WriteHeaderRow(sheet, 1, headers);

        var row = 2;
        foreach (var campaign in result.ByCampaign)
        {
            sheet.Cell(row, 1).Value = MarketplaceLabel(campaign.Marketplace);
            SetText(sheet.Cell(row, 2), campaign.CampaignId);
            SetText(sheet.Cell(row, 3), campaign.CampaignName);
            SetInteger(sheet.Cell(row, 4), campaign.SkuCount);
            SetInteger(sheet.Cell(row, 5), campaign.Impressions);
            SetInteger(sheet.Cell(row, 6), campaign.Clicks);
            SetPercent(sheet.Cell(row, 7), campaign.CtrPercent);
            SetDecimal(sheet.Cell(row, 8), campaign.Cpc);
            SetMoney(sheet.Cell(row, 9), campaign.Spend);
            SetMoney(sheet.Cell(row, 10), campaign.AttributedRevenue);
            SetInteger(sheet.Cell(row, 11), campaign.Orders);
            SetPercent(sheet.Cell(row, 12), campaign.DrrPercent);
            SetDecimal(sheet.Cell(row, 13), campaign.Roas);
            row++;
        }

        sheet.Columns(1, headers.Length).AdjustToContents();
    }

    private static void WriteAdsSkuSheet(IXLWorksheet sheet, AdsMetricsResult result)
    {
        string[] headers =
        [
            "Маркетплейс",
            "SKU",
            "Название",
            "Показы",
            "Клики",
            "CTR %",
            "CPC ₽",
            "Расходы ₽",
            "Атрибутированная выручка ₽",
            "Заказы",
            "ДРР %",
            "ROAS",
        ];
        WriteHeaderRow(sheet, 1, headers);

        var row = 2;
        foreach (var sku in result.BySku)
        {
            sheet.Cell(row, 1).Value = MarketplaceLabel(sku.Marketplace);
            SetText(sheet.Cell(row, 2), sku.VendorCode);
            SetText(sheet.Cell(row, 3), sku.Title);
            SetInteger(sheet.Cell(row, 4), sku.Impressions);
            SetInteger(sheet.Cell(row, 5), sku.Clicks);
            SetPercent(sheet.Cell(row, 6), sku.CtrPercent);
            SetDecimal(sheet.Cell(row, 7), sku.Cpc);
            SetMoney(sheet.Cell(row, 8), sku.Spend);
            SetMoney(sheet.Cell(row, 9), sku.AttributedRevenue);
            SetInteger(sheet.Cell(row, 10), sku.Orders);
            SetPercent(sheet.Cell(row, 11), sku.DrrPercent);
            SetDecimal(sheet.Cell(row, 12), sku.Roas);
            row++;
        }

        sheet.Columns(1, headers.Length).AdjustToContents();
    }

    private static void WriteAdsDaySheet(IXLWorksheet sheet, AdsMetricsResult result)
    {
        string[] headers =
        [
            "Дата",
            "Расходы ₽",
            "Атрибутированная выручка ₽",
            "Клики",
            "Показы",
            "Заказы",
        ];
        WriteHeaderRow(sheet, 1, headers);

        var row = 2;
        foreach (var point in result.Series)
        {
            SetDate(sheet.Cell(row, 1), point.Date);
            SetMoney(sheet.Cell(row, 2), point.Spend);
            SetMoney(sheet.Cell(row, 3), point.AttributedRevenue);
            SetInteger(sheet.Cell(row, 4), point.Clicks);
            SetInteger(sheet.Cell(row, 5), point.Impressions);
            SetInteger(sheet.Cell(row, 6), point.Orders);
            row++;
        }

        sheet.Columns(1, headers.Length).AdjustToContents();
    }

    private static void WriteSkuSheet(IXLWorksheet sheet, SummaryMetricsResult metrics)
    {
        string[] headers =
        [
            "Маркетплейс",
            "SKU",
            "Название",
            "Категория",
            "Заказано, ед.",
            "GMV заказанный, ₽",
            "Выкуплено, ед.",
            "GMV выкупленный, ₽",
            "Возвраты",
            "COGS, ₽",
            "Валовая прибыль, ₽",
            "Маржинальность, %",
            "Ед. без себестоимости",
        ];
        WriteHeaderRow(sheet, 1, headers);

        var row = 2;
        foreach (var sku in metrics.BySku)
        {
            var values = sku.Metrics;
            sheet.Cell(row, 1).Value = MarketplaceLabel(sku.Marketplace);
            SetText(sheet.Cell(row, 2), sku.VendorCode);
            SetText(sheet.Cell(row, 3), sku.Title);
            SetText(sheet.Cell(row, 4), sku.Category);
            SetInteger(sheet.Cell(row, 5), values.UnitsOrdered);
            SetMoney(sheet.Cell(row, 6), values.GmvOrdered);
            SetInteger(sheet.Cell(row, 7), values.UnitsBought);
            SetMoney(sheet.Cell(row, 8), values.GmvBought);
            SetInteger(sheet.Cell(row, 9), values.Returns);
            SetMoney(sheet.Cell(row, 10), values.Cogs);
            SetMoney(sheet.Cell(row, 11), values.GrossProfit);
            SetPercent(sheet.Cell(row, 12), values.GrossMarginPercent);
            SetInteger(sheet.Cell(row, 13), values.UnitsWithoutCost);
            row++;
        }

        sheet.Columns(1, headers.Length).AdjustToContents();
    }

    private static void WriteDaySheet(IXLWorksheet sheet, SummaryMetricsResult metrics)
    {
        string[] headers =
        [
            "Дата",
            "GMV заказанный, ₽",
            "GMV выкупленный, ₽",
            "Заказы",
            "Выкупы",
            "Отмены",
            "Возвраты",
            "COGS, ₽",
            "Валовая прибыль, ₽",
        ];
        WriteHeaderRow(sheet, 1, headers);

        var row = 2;
        foreach (var point in metrics.Series)
        {
            SetDate(sheet.Cell(row, 1), point.Date);
            SetMoney(sheet.Cell(row, 2), point.GmvOrdered);
            SetMoney(sheet.Cell(row, 3), point.GmvBought);
            SetInteger(sheet.Cell(row, 4), point.Orders);
            SetInteger(sheet.Cell(row, 5), point.Buyouts);
            SetInteger(sheet.Cell(row, 6), point.Cancellations);
            SetInteger(sheet.Cell(row, 7), point.Returns);
            SetMoney(sheet.Cell(row, 8), point.Cogs);
            SetMoney(sheet.Cell(row, 9), point.GrossProfit);
            row++;
        }

        sheet.Columns(1, headers.Length).AdjustToContents();
    }

    private static void WriteCategorySheet(IXLWorksheet sheet, SummaryMetricsResult metrics)
    {
        string[] headers =
        [
            "Категория",
            "GMV заказанный, ₽",
            "GMV выкупленный, ₽",
            "Заказы",
            "Выкупы",
            "COGS, ₽",
            "Валовая прибыль, ₽",
            "Маржинальность, %",
        ];
        WriteHeaderRow(sheet, 1, headers);

        var row = 2;
        foreach (var category in metrics.ByCategory)
        {
            var values = category.Metrics;
            SetText(sheet.Cell(row, 1), category.Category);
            SetMoney(sheet.Cell(row, 2), values.GmvOrdered);
            SetMoney(sheet.Cell(row, 3), values.GmvBought);
            SetInteger(sheet.Cell(row, 4), values.Orders);
            SetInteger(sheet.Cell(row, 5), values.Buyouts);
            SetMoney(sheet.Cell(row, 6), values.Cogs);
            SetMoney(sheet.Cell(row, 7), values.GrossProfit);
            SetPercent(sheet.Cell(row, 8), values.GrossMarginPercent);
            row++;
        }

        sheet.Columns(1, headers.Length).AdjustToContents();
    }

    private static void WriteDocumentHeader(IXLWorksheet sheet, string title, ReportDocument document)
    {
        sheet.Cell("A1").Value = title;
        sheet.Cell("A1").Style.Font.Bold = true;
        sheet.Cell("A1").Style.Font.FontSize = 14;
        sheet.Cell("A2").Value = "Период";
        sheet.Cell("B2").Value = $"{FormatDate(document.From)} – {FormatDate(document.To)}";
        sheet.Cell("A3").Value = "Маркетплейс";
        sheet.Cell("B3").Value = MarketplaceLabel(document.Marketplace);
        sheet.Cell("A4").Value = "Сформировано";
        sheet.Cell("B4").Value =
            $"{document.GeneratedAt.ToOffset(MoscowTime.Offset).ToString(DateTimeFormat, CultureInfo.InvariantCulture)} МСК";
        sheet.Cell("A5").Value = "Фильтры";
        sheet.Cell("B5").Value = FormatFilters(document.Filters);
    }

    private static string FormatFilters(ReportFilters filters)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(filters.Category))
        {
            parts.Add($"Категория: {filters.Category}");
        }

        if (!string.IsNullOrWhiteSpace(filters.Sku))
        {
            parts.Add($"SKU: {filters.Sku}");
        }

        if (!string.IsNullOrWhiteSpace(filters.Warehouse))
        {
            parts.Add($"Склад: {filters.Warehouse}");
        }

        if (!string.IsNullOrWhiteSpace(filters.Campaign))
        {
            parts.Add($"Кампания: {filters.Campaign}");
        }

        return parts.Count == 0 ? "—" : string.Join("; ", parts);
    }

    private static string FormatAbcCounts(AbcCounts counts)
        => string.Create(CultureInfo.InvariantCulture, $"{counts.A} / {counts.B} / {counts.C}");

    private static void WriteMoneyRow(
        IXLWorksheet sheet,
        int row,
        string label,
        decimal current,
        decimal previous)
    {
        sheet.Cell(row, 1).Value = label;
        SetMoney(sheet.Cell(row, 2), current);
        SetMoney(sheet.Cell(row, 3), previous);
    }

    private static void WriteIntegerRow(
        IXLWorksheet sheet,
        int row,
        string label,
        int current,
        int previous)
    {
        sheet.Cell(row, 1).Value = label;
        SetInteger(sheet.Cell(row, 2), current);
        SetInteger(sheet.Cell(row, 3), previous);
    }

    private static void WritePercentRow(
        IXLWorksheet sheet,
        int row,
        string label,
        decimal? current,
        decimal? previous)
    {
        sheet.Cell(row, 1).Value = label;
        SetPercent(sheet.Cell(row, 2), current);
        SetPercent(sheet.Cell(row, 3), previous);
    }

    private static void WriteDecimalRow(
        IXLWorksheet sheet,
        int row,
        string label,
        decimal? current,
        decimal? previous)
    {
        sheet.Cell(row, 1).Value = label;
        SetDecimal(sheet.Cell(row, 2), current);
        SetDecimal(sheet.Cell(row, 3), previous);
    }

    private static void WriteBoolRow(
        IXLWorksheet sheet,
        int row,
        string label,
        bool current,
        bool previous)
    {
        sheet.Cell(row, 1).Value = label;
        sheet.Cell(row, 2).Value = BoolLabel(current);
        sheet.Cell(row, 3).Value = BoolLabel(previous);
    }

    private static void WriteHeaderRow(IXLWorksheet sheet, int row, string[] headers)
    {
        for (var column = 0; column < headers.Length; column++)
        {
            sheet.Cell(row, column + 1).Value = headers[column];
        }

        StyleHeader(sheet, row, headers.Length);
    }

    private static void StyleHeader(IXLWorksheet sheet, int row, int columnCount)
    {
        sheet.Range(row, 1, row, columnCount).Style.Font.Bold = true;
    }

    private static void SetText(IXLCell cell, string? text)
    {
        if (!string.IsNullOrWhiteSpace(text))
        {
            cell.Value = text;
        }
    }

    private static void SetDate(IXLCell cell, DateOnly date)
    {
        cell.Value = date.ToDateTime(TimeOnly.MinValue);
        cell.Style.NumberFormat.Format = DateFormat;
    }

    private static void SetMoney(IXLCell cell, decimal value)
    {
        cell.Value = (double)value;
        cell.Style.NumberFormat.Format = MoneyFormat;
    }

    private static void SetInteger(IXLCell cell, int value)
    {
        cell.Value = value;
    }

    private static void SetPercent(IXLCell cell, decimal? value)
    {
        if (value is { } percent)
        {
            cell.Value = (double)percent;
            cell.Style.NumberFormat.Format = PercentFormat;
        }
    }

    private static void SetDecimal(IXLCell cell, decimal? value)
    {
        if (value is { } number)
        {
            cell.Value = (double)number;
            cell.Style.NumberFormat.Format = PercentFormat;
        }
    }

    private static string BoolLabel(bool value)
        => value ? "да" : "нет";

    private static string MarketplaceLabel(Marketplace? marketplace)
        => marketplace switch
        {
            null => "Все",
            Marketplace.Wb => "WB",
            Marketplace.Ozon => "Ozon",
            _ => throw new InvalidOperationException($"Unknown marketplace '{marketplace}'."),
        };

    private static string FormatDate(DateOnly date)
        => date.ToString(DateFormat, CultureInfo.InvariantCulture);
}
