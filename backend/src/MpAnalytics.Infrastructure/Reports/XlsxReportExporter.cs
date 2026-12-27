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
    private const string UnavailableNote =
        "Комиссия, логистика, хранение, эквайринг и реклама не синхронизированы — нет данных (см. docs/metrics.md).";

    public byte[] Export(ReportDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        using var workbook = new XLWorkbook();
        workbook.Properties.Title = "MP Analytics report";
        workbook.Properties.Author = "MP Analytics";

        WriteSummarySheet(workbook.Worksheets.Add("Сводка"), document);
        WriteSkuSheet(workbook.Worksheets.Add("По SKU"), document.Metrics);
        WriteDaySheet(workbook.Worksheets.Add("По дням"), document.Metrics);
        WriteCategorySheet(workbook.Worksheets.Add("По категориям"), document.Metrics);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static void WriteSummarySheet(IXLWorksheet sheet, ReportDocument document)
    {
        var metrics = document.Metrics;
        sheet.Cell("A1").Value = "Сводка P&L";
        sheet.Cell("A1").Style.Font.Bold = true;
        sheet.Cell("A1").Style.Font.FontSize = 14;

        sheet.Cell("A2").Value = "Период";
        sheet.Cell("B2").Value = $"{FormatDate(document.From)} – {FormatDate(document.To)}";
        sheet.Cell("A3").Value = "Маркетплейс";
        sheet.Cell("B3").Value = MarketplaceLabel(document.Marketplace);
        sheet.Cell("A4").Value = "Сформировано";
        sheet.Cell("B4").Value =
            $"{document.GeneratedAt.ToOffset(MoscowTime.Offset).ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture)} МСК";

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
            var dateCell = sheet.Cell(row, 1);
            dateCell.Value = point.Date.ToDateTime(TimeOnly.MinValue);
            dateCell.Style.NumberFormat.Format = DateFormat;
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

    private static void WriteBoolRow(
        IXLWorksheet sheet,
        int row,
        string label,
        bool current,
        bool previous)
    {
        sheet.Cell(row, 1).Value = label;
        sheet.Cell(row, 2).Value = current ? "да" : "нет";
        sheet.Cell(row, 3).Value = previous ? "да" : "нет";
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
