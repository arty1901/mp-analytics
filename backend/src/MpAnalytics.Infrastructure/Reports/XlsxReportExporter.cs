using System.Globalization;
using ClosedXML.Excel;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Analytics;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Core.Reports;

namespace MpAnalytics.Infrastructure.Reports;

public sealed class XlsxReportExporter : IReportExporter
{
    private const string MoneyFormat = "#,##0.00";
    private const string PercentFormat = "0.00";
    private const string DateFormat = "dd.MM.yyyy";
    private const string DateTimeFormat = "dd.MM.yyyy HH:mm";
    private const string SummaryNote =
        "Сводка P&L показывает валовую прибыль (GMV − COGS); комиссии, логистика и unit-экономика — в отчёте «Финансы».";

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
            case ReportJob.FunnelType:
                ExportFunnel(workbook, document);
                break;
            case ReportJob.ReviewsType:
                ExportReviews(workbook, document);
                break;
            case ReportJob.SearchType:
                ExportSearch(workbook, document);
                break;
            case ReportJob.FinanceType:
                ExportFinance(workbook, document);
                break;
            case ReportJob.SuppliesType:
                ExportSupplies(workbook, document);
                break;
            case ReportJob.PricesType:
                ExportPrices(workbook, document);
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

    private static void ExportFunnel(XLWorkbook workbook, ReportDocument document)
    {
        var result = document.Funnel
            ?? throw new InvalidOperationException("Funnel metrics are missing.");
        WriteFunnelSheet(workbook.Worksheets.Add("Воронка"), document, result);
        WriteFunnelSkuSheet(workbook.Worksheets.Add("По SKU"), result);
        WriteFunnelDaySheet(workbook.Worksheets.Add("По дням"), result);
    }

    private static void ExportReviews(XLWorkbook workbook, ReportDocument document)
    {
        var result = document.Reviews
            ?? throw new InvalidOperationException("Reviews metrics are missing.");
        WriteReviewsSheet(workbook.Worksheets.Add("Отзывы"), document, result);
        WriteReviewsThemesSheet(workbook.Worksheets.Add("Темы"), result);
        WriteReviewsSkuSheet(workbook.Worksheets.Add("По SKU"), result);
        WriteReviewsDaySheet(workbook.Worksheets.Add("По дням"), result);
        WriteReviewSamplesSheet(workbook.Worksheets.Add("Примеры"), result);
    }

    private static void ExportSearch(XLWorkbook workbook, ReportDocument document)
    {
        var result = document.Search
            ?? throw new InvalidOperationException("Search metrics are missing.");
        WriteSearchSheet(workbook.Worksheets.Add("Поиск"), document, result);
        WriteSearchQuerySheet(workbook.Worksheets.Add("Топ-запросы"), result);
        WriteSearchSkuSheet(workbook.Worksheets.Add("По SKU"), result);
        WriteSearchDaySheet(workbook.Worksheets.Add("По дням"), result);
    }

    private static void ExportFinance(XLWorkbook workbook, ReportDocument document)
    {
        var result = document.Finance
            ?? throw new InvalidOperationException("Finance metrics are missing.");
        WriteFinanceSheet(workbook.Worksheets.Add("Финансы"), document, result);
        WriteFinanceSkuSheet(workbook.Worksheets.Add("По SKU"), result);
        WriteFinanceOperationSheet(workbook.Worksheets.Add("Операции"), result);
        WriteFinanceDaySheet(workbook.Worksheets.Add("По дням"), result);
    }

    private static void ExportSupplies(XLWorkbook workbook, ReportDocument document)
    {
        var result = document.Supplies
            ?? throw new InvalidOperationException("Supplies metrics are missing.");
        WriteSuppliesSheet(workbook.Worksheets.Add("Поставки"), document, result);
        WriteSuppliesWarehouseSheet(workbook.Worksheets.Add("По складам"), result);
        WriteSuppliesListSheet(workbook.Worksheets.Add("Список поставок"), result);
        WriteSuppliesDaySheet(workbook.Worksheets.Add("По дням"), result);
    }

    private static void ExportPrices(XLWorkbook workbook, ReportDocument document)
    {
        var result = document.Prices
            ?? throw new InvalidOperationException("Prices metrics are missing.");
        WritePricesSheet(workbook.Worksheets.Add("Цены"), document, result);
        WritePricesProductSheet(workbook.Worksheets.Add("По SKU"), result);
        WritePricesDaySheet(workbook.Worksheets.Add("По дням"), result);
    }

    private static void WriteFunnelSheet(
        IXLWorksheet sheet,
        ReportDocument document,
        FunnelMetricsResult result)
    {
        WriteDocumentHeader(sheet, "Воронка продаж", document);
        sheet.Cell("A7").Value = "Показатель";
        sheet.Cell("B7").Value = "Текущий период";
        sheet.Cell("C7").Value = "Предыдущий период";
        StyleHeader(sheet, 7, 3);

        var current = result.Current;
        var previous = result.Previous;
        WriteIntegerRow(sheet, 8, "Просмотры", current.Views, previous.Views);
        WriteIntegerRow(sheet, 9, "Добавления в корзину", current.AddToCart, previous.AddToCart);
        WriteIntegerRow(sheet, 10, "Заказы", current.Orders, previous.Orders);
        WriteIntegerRow(sheet, 11, "Выкупы", current.Buyouts, previous.Buyouts);
        WritePercentRow(sheet, 12, "Просмотр → корзина, %", current.ViewToCartPercent, previous.ViewToCartPercent);
        WritePercentRow(sheet, 13, "Корзина → заказ, %", current.CartToOrderPercent, previous.CartToOrderPercent);
        WritePercentRow(sheet, 14, "Заказ → выкуп, %", current.OrderToBuyoutPercent, previous.OrderToBuyoutPercent);
        WritePercentRow(sheet, 15, "Сквозная конверсия, %", current.OverallConversionPercent, previous.OverallConversionPercent);

        sheet.Columns(1, 3).AdjustToContents();
    }

    private static void WriteFunnelSkuSheet(IXLWorksheet sheet, FunnelMetricsResult result)
    {
        string[] headers =
        [
            "Маркетплейс",
            "SKU",
            "Название",
            "Категория",
            "Просмотры",
            "Корзина",
            "Заказы",
            "Выкупы",
            "Просмотр → корзина, %",
            "Корзина → заказ, %",
            "Заказ → выкуп, %",
            "Сквозная конверсия, %",
        ];
        WriteHeaderRow(sheet, 1, headers);

        var row = 2;
        foreach (var sku in result.BySku)
        {
            sheet.Cell(row, 1).Value = MarketplaceLabel(sku.Marketplace);
            SetText(sheet.Cell(row, 2), sku.VendorCode);
            SetText(sheet.Cell(row, 3), sku.Title);
            SetText(sheet.Cell(row, 4), sku.Category);
            SetInteger(sheet.Cell(row, 5), sku.Metrics.Views);
            SetInteger(sheet.Cell(row, 6), sku.Metrics.AddToCart);
            SetInteger(sheet.Cell(row, 7), sku.Metrics.Orders);
            SetInteger(sheet.Cell(row, 8), sku.Metrics.Buyouts);
            SetPercent(sheet.Cell(row, 9), sku.Metrics.ViewToCartPercent);
            SetPercent(sheet.Cell(row, 10), sku.Metrics.CartToOrderPercent);
            SetPercent(sheet.Cell(row, 11), sku.Metrics.OrderToBuyoutPercent);
            SetPercent(sheet.Cell(row, 12), sku.Metrics.OverallConversionPercent);
            row++;
        }

        sheet.Columns(1, headers.Length).AdjustToContents();
    }

    private static void WriteFunnelDaySheet(IXLWorksheet sheet, FunnelMetricsResult result)
    {
        string[] headers = ["Дата", "Просмотры", "Корзина", "Заказы", "Выкупы"];
        WriteHeaderRow(sheet, 1, headers);

        var row = 2;
        foreach (var point in result.Series)
        {
            SetDate(sheet.Cell(row, 1), point.Date);
            SetInteger(sheet.Cell(row, 2), point.Views);
            SetInteger(sheet.Cell(row, 3), point.AddToCart);
            SetInteger(sheet.Cell(row, 4), point.Orders);
            SetInteger(sheet.Cell(row, 5), point.Buyouts);
            row++;
        }

        sheet.Columns(1, headers.Length).AdjustToContents();
    }

    private static void WriteReviewsSheet(
        IXLWorksheet sheet,
        ReportDocument document,
        ReviewsMetricsResult result)
    {
        WriteDocumentHeader(sheet, "Отзывы и вопросы", document);
        sheet.Cell("A7").Value = "Показатель";
        sheet.Cell("B7").Value = "Текущий период";
        sheet.Cell("C7").Value = "Предыдущий период";
        StyleHeader(sheet, 7, 3);

        var current = result.Current;
        var previous = result.Previous;
        WriteIntegerRow(sheet, 8, "Отзывов", current.ReviewCount, previous.ReviewCount);
        WriteDecimalRow(sheet, 9, "Средний рейтинг", current.AverageRating, previous.AverageRating);
        WriteIntegerRow(sheet, 10, "Позитивных (4–5★)", current.PositiveCount, previous.PositiveCount);
        WriteIntegerRow(sheet, 11, "Негативных (1–2★)", current.NegativeCount, previous.NegativeCount);
        WriteIntegerRow(sheet, 12, "Нейтральных", current.NeutralCount, previous.NeutralCount);
        WritePercentRow(sheet, 13, "Доля позитивных, %", current.PositivePercent, previous.PositivePercent);
        WritePercentRow(sheet, 14, "Доля негативных, %", current.NegativePercent, previous.NegativePercent);
        WritePercentRow(sheet, 15, "Доля ответов, %", current.ResponseRatePercent, previous.ResponseRatePercent);
        WriteDecimalRow(sheet, 16, "Среднее время ответа, ч", current.AverageResponseHours, previous.AverageResponseHours);
        WriteIntegerRow(sheet, 17, "Вопросов", current.QuestionCount, previous.QuestionCount);
        WriteIntegerRow(sheet, 18, "Отвечено вопросов", current.AnsweredQuestionCount, previous.AnsweredQuestionCount);
        WritePercentRow(
            sheet,
            19,
            "Доля отвеченных вопросов, %",
            current.QuestionAnswerRatePercent,
            previous.QuestionAnswerRatePercent);

        sheet.Cell("A21").Value = "Распределение оценок";
        sheet.Cell("A21").Style.Font.Bold = true;
        var distribution = result.Distribution;
        sheet.Cell("A22").Value = "5★";
        SetInteger(sheet.Cell("B22"), distribution.Five);
        sheet.Cell("A23").Value = "4★";
        SetInteger(sheet.Cell("B23"), distribution.Four);
        sheet.Cell("A24").Value = "3★";
        SetInteger(sheet.Cell("B24"), distribution.Three);
        sheet.Cell("A25").Value = "2★";
        SetInteger(sheet.Cell("B25"), distribution.Two);
        sheet.Cell("A26").Value = "1★";
        SetInteger(sheet.Cell("B26"), distribution.One);
        sheet.Columns(1, 3).AdjustToContents();
    }

    private static void WriteReviewsThemesSheet(IXLWorksheet sheet, ReviewsMetricsResult result)
    {
        string[] headers = ["Тема", "Тип", "Количество", "Доля, %"];
        WriteHeaderRow(sheet, 1, headers);

        var row = 2;
        foreach (var theme in result.Themes)
        {
            SetText(sheet.Cell(row, 1), theme.Label);
            sheet.Cell(row, 2).Value = theme.Kind == "negative" ? "негатив" : "позитив";
            SetInteger(sheet.Cell(row, 3), theme.Count);
            SetPercent(sheet.Cell(row, 4), theme.SharePercent);
            row++;
        }

        sheet.Columns(1, headers.Length).AdjustToContents();
    }

    private static void WriteReviewsSkuSheet(IXLWorksheet sheet, ReviewsMetricsResult result)
    {
        string[] headers =
        [
            "Маркетплейс",
            "SKU",
            "Название",
            "Категория",
            "Отзывов",
            "Средний рейтинг",
            "Позитивных",
            "Негативных",
            "Доля ответов, %",
            "Вопросов",
            "Отвечено вопросов",
        ];
        WriteHeaderRow(sheet, 1, headers);

        var row = 2;
        foreach (var sku in result.BySku)
        {
            sheet.Cell(row, 1).Value = MarketplaceLabel(sku.Marketplace);
            SetText(sheet.Cell(row, 2), sku.VendorCode);
            SetText(sheet.Cell(row, 3), sku.Title);
            SetText(sheet.Cell(row, 4), sku.Category);
            SetInteger(sheet.Cell(row, 5), sku.ReviewCount);
            SetDecimal(sheet.Cell(row, 6), sku.AverageRating);
            SetInteger(sheet.Cell(row, 7), sku.PositiveCount);
            SetInteger(sheet.Cell(row, 8), sku.NegativeCount);
            SetPercent(sheet.Cell(row, 9), sku.ResponseRatePercent);
            SetInteger(sheet.Cell(row, 10), sku.QuestionCount);
            SetInteger(sheet.Cell(row, 11), sku.AnsweredQuestionCount);
            row++;
        }

        sheet.Columns(1, headers.Length).AdjustToContents();
    }

    private static void WriteReviewsDaySheet(IXLWorksheet sheet, ReviewsMetricsResult result)
    {
        string[] headers = ["Дата", "Отзывов", "Средний рейтинг", "Негативных", "Вопросов"];
        WriteHeaderRow(sheet, 1, headers);

        var row = 2;
        foreach (var point in result.Series)
        {
            SetDate(sheet.Cell(row, 1), point.Date);
            SetInteger(sheet.Cell(row, 2), point.ReviewCount);
            SetDecimal(sheet.Cell(row, 3), point.AverageRating);
            SetInteger(sheet.Cell(row, 4), point.NegativeCount);
            SetInteger(sheet.Cell(row, 5), point.QuestionCount);
            row++;
        }

        sheet.Columns(1, headers.Length).AdjustToContents();
    }

    private static void WriteReviewSamplesSheet(IXLWorksheet sheet, ReviewsMetricsResult result)
    {
        string[] headers =
        [
            "Дата",
            "Маркетплейс",
            "SKU",
            "Товар",
            "Оценка",
            "Отзыв",
            "Ответили",
        ];
        WriteHeaderRow(sheet, 1, headers);

        var row = 2;
        foreach (var sample in result.RecentSamples)
        {
            SetDateTime(sheet.Cell(row, 1), sample.CreatedAt);
            sheet.Cell(row, 2).Value = MarketplaceLabel(sample.Marketplace);
            SetText(sheet.Cell(row, 3), sample.VendorCode);
            SetText(sheet.Cell(row, 4), sample.ProductTitle);
            SetInteger(sheet.Cell(row, 5), sample.Rating);
            SetText(sheet.Cell(row, 6), sample.Snippet);
            sheet.Cell(row, 7).Value = BoolLabel(sample.Responded);
            row++;
        }

        sheet.Columns(1, headers.Length).AdjustToContents();
    }

    private static void WriteSearchSheet(
        IXLWorksheet sheet,
        ReportDocument document,
        SearchMetricsResult result)
    {
        WriteDocumentHeader(sheet, "Поисковые запросы и позиции", document);
        sheet.Cell("A7").Value = "Показатель";
        sheet.Cell("B7").Value = "Текущий период";
        sheet.Cell("C7").Value = "Предыдущий период";
        StyleHeader(sheet, 7, 3);

        var current = result.Current;
        var previous = result.Previous;
        WriteIntegerRow(sheet, 8, "Уникальных запросов", current.UniqueQueries, previous.UniqueQueries);
        WriteIntegerRow(sheet, 9, "Показы", current.Impressions, previous.Impressions);
        WriteIntegerRow(sheet, 10, "Клики", current.Clicks, previous.Clicks);
        WriteIntegerRow(sheet, 11, "Заказы", current.Orders, previous.Orders);
        WriteMoneyRow(sheet, 12, "Выручка, ₽", current.Revenue, previous.Revenue);
        WritePercentRow(sheet, 13, "CTR, %", current.CtrPercent, previous.CtrPercent);
        WritePercentRow(sheet, 14, "Клик → заказ, %", current.ClickToOrderPercent, previous.ClickToOrderPercent);
        WritePercentRow(sheet, 15, "Доля заказов из поиска, %", current.OrderSharePercent, previous.OrderSharePercent);
        WriteDecimalRow(sheet, 16, "Средняя позиция", current.AveragePosition, previous.AveragePosition);
        sheet.Columns(1, 3).AdjustToContents();
    }

    private static void WriteSearchQuerySheet(IXLWorksheet sheet, SearchMetricsResult result)
    {
        string[] headers =
        [
            "Запрос",
            "Показы",
            "Клики",
            "Заказы",
            "Выручка, ₽",
            "CTR, %",
            "Клик → заказ, %",
            "Средняя позиция",
        ];
        WriteHeaderRow(sheet, 1, headers);

        var row = 2;
        foreach (var query in result.TopQueries)
        {
            SetText(sheet.Cell(row, 1), query.QueryText);
            SetInteger(sheet.Cell(row, 2), query.Impressions);
            SetInteger(sheet.Cell(row, 3), query.Clicks);
            SetInteger(sheet.Cell(row, 4), query.Orders);
            SetMoney(sheet.Cell(row, 5), query.Revenue);
            SetPercent(sheet.Cell(row, 6), query.CtrPercent);
            SetPercent(sheet.Cell(row, 7), query.ClickToOrderPercent);
            SetDecimal(sheet.Cell(row, 8), query.AveragePosition);
            row++;
        }

        sheet.Columns(1, headers.Length).AdjustToContents();
    }

    private static void WriteSearchSkuSheet(IXLWorksheet sheet, SearchMetricsResult result)
    {
        string[] headers =
        [
            "Маркетплейс",
            "SKU",
            "Название",
            "Категория",
            "Уникальных запросов",
            "Показы",
            "Клики",
            "Заказы",
            "Выручка, ₽",
            "CTR, %",
            "Клик → заказ, %",
            "Доля заказов из поиска, %",
            "Средняя позиция",
        ];
        WriteHeaderRow(sheet, 1, headers);

        var row = 2;
        foreach (var sku in result.BySku)
        {
            var metrics = sku.Metrics;
            sheet.Cell(row, 1).Value = MarketplaceLabel(sku.Marketplace);
            SetText(sheet.Cell(row, 2), sku.VendorCode);
            SetText(sheet.Cell(row, 3), sku.Title);
            SetText(sheet.Cell(row, 4), sku.Category);
            SetInteger(sheet.Cell(row, 5), metrics.UniqueQueries);
            SetInteger(sheet.Cell(row, 6), metrics.Impressions);
            SetInteger(sheet.Cell(row, 7), metrics.Clicks);
            SetInteger(sheet.Cell(row, 8), metrics.Orders);
            SetMoney(sheet.Cell(row, 9), metrics.Revenue);
            SetPercent(sheet.Cell(row, 10), metrics.CtrPercent);
            SetPercent(sheet.Cell(row, 11), metrics.ClickToOrderPercent);
            SetPercent(sheet.Cell(row, 12), metrics.OrderSharePercent);
            SetDecimal(sheet.Cell(row, 13), metrics.AveragePosition);
            row++;
        }

        sheet.Columns(1, headers.Length).AdjustToContents();
    }

    private static void WriteSearchDaySheet(IXLWorksheet sheet, SearchMetricsResult result)
    {
        string[] headers = ["Дата", "Показы", "Клики", "Заказы", "Выручка, ₽"];
        WriteHeaderRow(sheet, 1, headers);

        var row = 2;
        foreach (var point in result.Series)
        {
            SetDate(sheet.Cell(row, 1), point.Date);
            SetInteger(sheet.Cell(row, 2), point.Impressions);
            SetInteger(sheet.Cell(row, 3), point.Clicks);
            SetInteger(sheet.Cell(row, 4), point.Orders);
            SetMoney(sheet.Cell(row, 5), point.Revenue);
            row++;
        }

        sheet.Columns(1, headers.Length).AdjustToContents();
    }

    private static void WriteFinanceSheet(
        IXLWorksheet sheet,
        ReportDocument document,
        FinanceMetricsResult result)
    {
        WriteDocumentHeader(sheet, "Финансы, сверка и unit-экономика", document);
        sheet.Cell("A7").Value = "Показатель";
        sheet.Cell("B7").Value = "Текущий период";
        sheet.Cell("C7").Value = "Предыдущий период";
        StyleHeader(sheet, 7, 3);

        var current = result.Current;
        var previous = result.Previous;
        WriteMoneyRow(sheet, 8, "Выручка по операциям, ₽", current.Revenue, previous.Revenue);
        WriteMoneyRow(sheet, 9, "Комиссия, ₽", current.Commission, previous.Commission);
        WriteMoneyRow(sheet, 10, "Логистика, ₽", current.Logistics, previous.Logistics);
        WriteMoneyRow(sheet, 11, "Хранение, ₽", current.Storage, previous.Storage);
        WriteMoneyRow(sheet, 12, "Эквайринг, ₽", current.Acquiring, previous.Acquiring);
        WriteMoneyRow(sheet, 13, "Штрафы, ₽", current.Penalties, previous.Penalties);
        WriteMoneyRow(sheet, 14, "Удержания, ₽", current.Deductions, previous.Deductions);
        WriteMoneyRow(sheet, 15, "Прочие удержания, ₽", current.OtherDeductions, previous.OtherDeductions);
        WriteMoneyRow(sheet, 16, "Всего удержаний, ₽", current.TotalDeductions, previous.TotalDeductions);
        WriteMoneyRow(sheet, 17, "Net revenue, ₽", current.NetRevenue, previous.NetRevenue);
        WriteMoneyRow(sheet, 18, "Выплаты, ₽", current.Payouts, previous.Payouts);
        WriteMoneyRow(sheet, 19, "COGS, ₽", current.Cogs, previous.Cogs);
        WriteMoneyRow(sheet, 20, "Реклама, ₽", current.Ads, previous.Ads);
        WriteMoneyRow(sheet, 21, "Contribution margin, ₽", current.ContributionMargin, previous.ContributionMargin);
        WritePercentRow(
            sheet,
            22,
            "Маржа contribution, %",
            current.ContributionMarginPercent,
            previous.ContributionMarginPercent);
        WriteIntegerRow(sheet, 23, "Операций", current.OperationsCount, previous.OperationsCount);

        sheet.Cell("A25").Value = "Сверка";
        sheet.Cell("A25").Style.Font.Bold = true;
        sheet.Cell("A26").Value = "Показатель";
        sheet.Cell("B26").Value = "Текущий период";
        sheet.Cell("C26").Value = "Предыдущий период";
        StyleHeader(sheet, 26, 3);
        var reconciliation = result.Reconciliation;
        var previousReconciliation = result.PreviousReconciliation;
        WriteIntegerRow(sheet, 27, "Заказы, шт.", reconciliation.OrdersCount, previousReconciliation.OrdersCount);
        WriteMoneyRow(sheet, 28, "GMV заказов, ₽", reconciliation.OrdersGmv, previousReconciliation.OrdersGmv);
        WriteIntegerRow(sheet, 29, "Выкупы, шт.", reconciliation.Buyouts, previousReconciliation.Buyouts);
        WriteMoneyRow(sheet, 30, "GMV выкупов (продаж), ₽", reconciliation.SalesGmv, previousReconciliation.SalesGmv);
        WriteMoneyRow(sheet, 31, "Финансовые продажи, ₽", reconciliation.FinanceRevenue, previousReconciliation.FinanceRevenue);
        WriteMoneyRow(sheet, 32, "Расхождение, ₽", reconciliation.Difference, previousReconciliation.Difference);
        WritePercentRow(sheet, 33, "Расхождение, %", reconciliation.DifferencePercent, previousReconciliation.DifferencePercent);
        sheet.Cell("A34").Value = "Статус";
        sheet.Cell("B34").Value = ReconciliationStatusLabel(reconciliation.Status);
        sheet.Cell("C34").Value = ReconciliationStatusLabel(previousReconciliation.Status);

        sheet.Cell("A36").Value = "Операции по типам";
        sheet.Cell("A36").Style.Font.Bold = true;
        sheet.Cell("A37").Value = "Тип операции";
        sheet.Cell("B37").Value = "Количество";
        sheet.Cell("C37").Value = "Сумма, ₽";
        StyleHeader(sheet, 37, 3);
        var row = 38;
        foreach (var operationType in result.ByOperationType)
        {
            SetText(sheet.Cell(row, 1), operationType.Label);
            SetInteger(sheet.Cell(row, 2), operationType.Count);
            SetMoney(sheet.Cell(row, 3), operationType.Amount);
            row++;
        }

        sheet.Columns(1, 3).AdjustToContents();
    }

    private static void WriteFinanceSkuSheet(IXLWorksheet sheet, FinanceMetricsResult result)
    {
        string[] headers =
        [
            "Маркетплейс",
            "SKU",
            "Название",
            "Категория",
            "Выручка, ₽",
            "Комиссия, ₽",
            "Логистика, ₽",
            "Хранение, ₽",
            "Эквайринг, ₽",
            "Штрафы, ₽",
            "Удержания, ₽",
            "Прочие удержания, ₽",
            "Всего удержаний, ₽",
            "Net revenue, ₽",
            "COGS, ₽",
            "Реклама, ₽",
            "Contribution margin, ₽",
            "Маржа contribution, %",
            "Выкуплено, ед.",
            "Ед. без COGS",
            "Contribution на ед., ₽",
        ];
        WriteHeaderRow(sheet, 1, headers);

        var row = 2;
        foreach (var sku in result.BySku)
        {
            sheet.Cell(row, 1).Value = MarketplaceLabel(sku.Marketplace);
            SetText(sheet.Cell(row, 2), sku.VendorCode);
            SetText(sheet.Cell(row, 3), sku.Title);
            SetText(sheet.Cell(row, 4), sku.Category);
            SetMoney(sheet.Cell(row, 5), sku.Revenue);
            SetMoney(sheet.Cell(row, 6), sku.Commission);
            SetMoney(sheet.Cell(row, 7), sku.Logistics);
            SetMoney(sheet.Cell(row, 8), sku.Storage);
            SetMoney(sheet.Cell(row, 9), sku.Acquiring);
            SetMoney(sheet.Cell(row, 10), sku.Penalties);
            SetMoney(sheet.Cell(row, 11), sku.Deductions);
            SetMoney(sheet.Cell(row, 12), sku.OtherDeductions);
            SetMoney(sheet.Cell(row, 13), sku.TotalDeductions);
            SetMoney(sheet.Cell(row, 14), sku.NetRevenue);
            SetMoney(sheet.Cell(row, 15), sku.Cogs);
            SetMoney(sheet.Cell(row, 16), sku.Ads);
            SetMoney(sheet.Cell(row, 17), sku.ContributionMargin);
            SetPercent(sheet.Cell(row, 18), sku.ContributionMarginPercent);
            SetInteger(sheet.Cell(row, 19), sku.UnitsBought);
            SetInteger(sheet.Cell(row, 20), sku.UnitsWithoutCost);
            SetNullableMoney(sheet.Cell(row, 21), sku.ContributionPerUnit);
            row++;
        }

        sheet.Columns(1, headers.Length).AdjustToContents();
    }

    private static void WriteFinanceOperationSheet(IXLWorksheet sheet, FinanceMetricsResult result)
    {
        string[] headers =
        [
            "Дата",
            "Маркетплейс",
            "Тип",
            "Подпись типа",
            "Заказ",
            "SKU",
            "Сумма, ₽",
        ];
        WriteHeaderRow(sheet, 1, headers);

        var row = 2;
        foreach (var operation in result.Operations)
        {
            SetDateTime(sheet.Cell(row, 1), operation.OperationDate);
            sheet.Cell(row, 2).Value = MarketplaceLabel(operation.Marketplace);
            SetText(sheet.Cell(row, 3), operation.OperationType);
            SetText(sheet.Cell(row, 4), operation.OperationTypeLabel);
            SetText(sheet.Cell(row, 5), operation.OrderNumber);
            SetText(sheet.Cell(row, 6), operation.VendorCode);
            SetMoney(sheet.Cell(row, 7), operation.Amount);
            row++;
        }

        sheet.Columns(1, headers.Length).AdjustToContents();
    }

    private static void WriteFinanceDaySheet(IXLWorksheet sheet, FinanceMetricsResult result)
    {
        string[] headers =
        [
            "Дата",
            "Выручка, ₽",
            "Удержания, ₽",
            "Net revenue, ₽",
            "COGS, ₽",
            "Реклама, ₽",
            "Contribution margin, ₽",
            "Операций",
        ];
        WriteHeaderRow(sheet, 1, headers);

        var row = 2;
        foreach (var point in result.Series)
        {
            SetDate(sheet.Cell(row, 1), point.Date);
            SetMoney(sheet.Cell(row, 2), point.Revenue);
            SetMoney(sheet.Cell(row, 3), point.TotalDeductions);
            SetMoney(sheet.Cell(row, 4), point.NetRevenue);
            SetMoney(sheet.Cell(row, 5), point.Cogs);
            SetMoney(sheet.Cell(row, 6), point.Ads);
            SetMoney(sheet.Cell(row, 7), point.ContributionMargin);
            SetInteger(sheet.Cell(row, 8), point.OperationsCount);
            row++;
        }

        sheet.Columns(1, headers.Length).AdjustToContents();
    }

    private static void WriteSuppliesSheet(
        IXLWorksheet sheet,
        ReportDocument document,
        SuppliesMetricsResult result)
    {
        WriteDocumentHeader(sheet, "Поставки и приёмка", document);
        sheet.Cell("A7").Value = "Показатель";
        sheet.Cell("B7").Value = "Текущий период";
        sheet.Cell("C7").Value = "Предыдущий период";
        StyleHeader(sheet, 7, 3);

        var current = result.Current;
        var previous = result.Previous;
        WriteIntegerRow(sheet, 8, "Поставок", current.SupplyCount, previous.SupplyCount);
        WriteIntegerRow(sheet, 9, "Запланировано, ед.", current.PlannedUnits, previous.PlannedUnits);
        WriteIntegerRow(sheet, 10, "Принято, ед.", current.AcceptedUnits, previous.AcceptedUnits);
        WriteIntegerRow(sheet, 11, "Брак, ед.", current.RejectedUnits, previous.RejectedUnits);
        WriteIntegerRow(sheet, 12, "Расхождение, ед.", current.DiscrepancyUnits, previous.DiscrepancyUnits);
        WriteIntegerRow(sheet, 13, "Принято поставок", current.AcceptedSupplyCount, previous.AcceptedSupplyCount);
        WriteIntegerRow(sheet, 14, "Принято в срок", current.OnTimeSupplyCount, previous.OnTimeSupplyCount);
        WritePercentRow(sheet, 15, "Доля приёмки, %", current.AcceptanceRatePercent, previous.AcceptanceRatePercent);
        WritePercentRow(sheet, 16, "Приёмка в срок, %", current.OnTimePercent, previous.OnTimePercent);
        WriteDecimalRow(
            sheet,
            17,
            "Среднее время приёмки, дней",
            current.AverageAcceptanceDays,
            previous.AverageAcceptanceDays);

        sheet.Cell("A19").Value = "По статусам";
        sheet.Cell("A19").Style.Font.Bold = true;
        sheet.Cell("A20").Value = "Статус";
        sheet.Cell("B20").Value = "Количество";
        sheet.Cell("C20").Value = "План, ед.";
        sheet.Cell("D20").Value = "Принято, ед.";
        sheet.Cell("E20").Value = "Брак, ед.";
        StyleHeader(sheet, 20, 5);
        var row = 21;
        foreach (var status in result.ByStatus)
        {
            SetText(sheet.Cell(row, 1), status.Label);
            SetInteger(sheet.Cell(row, 2), status.Count);
            SetInteger(sheet.Cell(row, 3), status.PlannedUnits);
            SetInteger(sheet.Cell(row, 4), status.AcceptedUnits);
            SetInteger(sheet.Cell(row, 5), status.RejectedUnits);
            row++;
        }

        sheet.Columns(1, 5).AdjustToContents();
    }

    private static void WriteSuppliesWarehouseSheet(IXLWorksheet sheet, SuppliesMetricsResult result)
    {
        string[] headers =
        [
            "Склад",
            "Поставок",
            "План, ед.",
            "Принято, ед.",
            "Брак, ед.",
            "Доля приёмки, %",
        ];
        WriteHeaderRow(sheet, 1, headers);

        var row = 2;
        foreach (var warehouse in result.ByWarehouse)
        {
            SetText(sheet.Cell(row, 1), warehouse.WarehouseName);
            SetInteger(sheet.Cell(row, 2), warehouse.SupplyCount);
            SetInteger(sheet.Cell(row, 3), warehouse.PlannedUnits);
            SetInteger(sheet.Cell(row, 4), warehouse.AcceptedUnits);
            SetInteger(sheet.Cell(row, 5), warehouse.RejectedUnits);
            SetPercent(sheet.Cell(row, 6), warehouse.AcceptanceRatePercent);
            row++;
        }

        sheet.Columns(1, headers.Length).AdjustToContents();
    }

    private static void WriteSuppliesListSheet(IXLWorksheet sheet, SuppliesMetricsResult result)
    {
        string[] headers =
        [
            "Маркетплейс",
            "Номер",
            "Статус",
            "Склад",
            "План",
            "Отгрузка",
            "Приёмка",
            "План, ед.",
            "Принято, ед.",
            "Брак, ед.",
            "Расхождение, ед.",
            "В срок",
        ];
        WriteHeaderRow(sheet, 1, headers);

        var row = 2;
        foreach (var supply in result.Supplies)
        {
            sheet.Cell(row, 1).Value = MarketplaceLabel(supply.Marketplace);
            SetText(sheet.Cell(row, 2), supply.Number);
            SetText(sheet.Cell(row, 3), supply.StatusLabel);
            SetText(sheet.Cell(row, 4), supply.WarehouseName);
            sheet.Cell(row, 5).Value = FormatMoscowDateTime(supply.PlannedAt);
            sheet.Cell(row, 6).Value = FormatMoscowDateTime(supply.ShippedAt);
            sheet.Cell(row, 7).Value = FormatMoscowDateTime(supply.AcceptedAt);
            SetInteger(sheet.Cell(row, 8), supply.PlannedUnits);
            SetInteger(sheet.Cell(row, 9), supply.AcceptedUnits);
            SetInteger(sheet.Cell(row, 10), supply.RejectedUnits);
            SetInteger(sheet.Cell(row, 11), supply.DiscrepancyUnits);
            sheet.Cell(row, 12).Value = NullableBoolLabel(supply.OnTime);
            row++;
        }

        sheet.Columns(1, headers.Length).AdjustToContents();
    }

    private static void WriteSuppliesDaySheet(IXLWorksheet sheet, SuppliesMetricsResult result)
    {
        string[] headers = ["Дата", "Поставок", "План, ед.", "Принято, ед.", "Брак, ед."];
        WriteHeaderRow(sheet, 1, headers);

        var row = 2;
        foreach (var point in result.Series)
        {
            SetDate(sheet.Cell(row, 1), point.Date);
            SetInteger(sheet.Cell(row, 2), point.SupplyCount);
            SetInteger(sheet.Cell(row, 3), point.PlannedUnits);
            SetInteger(sheet.Cell(row, 4), point.AcceptedUnits);
            SetInteger(sheet.Cell(row, 5), point.RejectedUnits);
            row++;
        }

        sheet.Columns(1, headers.Length).AdjustToContents();
    }

    private static void WritePricesSheet(
        IXLWorksheet sheet,
        ReportDocument document,
        PricesMetricsResult result)
    {
        WriteDocumentHeader(sheet, "Цены и конкуренты", document);
        sheet.Cell("A7").Value = "Показатель";
        sheet.Cell("B7").Value = "Значение";
        StyleHeader(sheet, 7, 2);

        var totals = result.Totals;
        sheet.Cell("A8").Value = "Товаров";
        SetInteger(sheet.Cell("B8"), totals.ProductsCount);
        sheet.Cell("A9").Value = "С данными конкурентов";
        SetInteger(sheet.Cell("B9"), totals.ProductsWithCompetitorData);
        sheet.Cell("A10").Value = "С собственной ценой";
        SetInteger(sheet.Cell("B10"), totals.ProductsWithOwnPrice);
        sheet.Cell("A11").Value = "Средняя собственная цена, ₽";
        SetNullableMoney(sheet.Cell("B11"), totals.AverageOwnPrice);
        sheet.Cell("A12").Value = "Средняя скидка, %";
        SetPercent(sheet.Cell("B12"), totals.AverageDiscountPercent);
        sheet.Cell("A13").Value = "Средняя цена конкурентов, ₽";
        SetNullableMoney(sheet.Cell("B13"), totals.AverageCompetitorPrice);
        sheet.Cell("A14").Value = "Средний индекс цен, %";
        SetPercent(sheet.Cell("B14"), totals.AveragePriceIndexPercent);
        sheet.Cell("A15").Value = "Дешевле конкурентов";
        SetInteger(sheet.Cell("B15"), totals.CheaperCount);
        sheet.Cell("A16").Value = "На уровне конкурентов";
        SetInteger(sheet.Cell("B16"), totals.EqualCount);
        sheet.Cell("A17").Value = "Дороже конкурентов";
        SetInteger(sheet.Cell("B17"), totals.MoreExpensiveCount);
        if (!result.CompetitorDataAvailable)
        {
            sheet.Cell("A19").Value =
                "Данные конкурентов недоступны для выбранного маркетплейса или периода.";
            sheet.Cell("A19").Style.Font.Italic = true;
        }

        sheet.Columns(1, 2).AdjustToContents();
    }

    private static void WritePricesProductSheet(IXLWorksheet sheet, PricesMetricsResult result)
    {
        string[] headers =
        [
            "Маркетплейс",
            "SKU",
            "Название",
            "Категория",
            "Собственная цена, ₽",
            "Цена до скидки, ₽",
            "Скидка, %",
            "Мин. конкурент, ₽",
            "Средняя конкурента, ₽",
            "Макс. конкурент, ₽",
            "Самый дешёвый конкурент",
            "Индекс цен, %",
            "Статус",
            "Конкурентов",
        ];
        WriteHeaderRow(sheet, 1, headers);

        var row = 2;
        foreach (var product in result.Products)
        {
            sheet.Cell(row, 1).Value = MarketplaceLabel(product.Marketplace);
            SetText(sheet.Cell(row, 2), product.VendorCode);
            SetText(sheet.Cell(row, 3), product.Title);
            SetText(sheet.Cell(row, 4), product.Category);
            SetNullableMoney(sheet.Cell(row, 5), product.OwnPrice);
            SetNullableMoney(sheet.Cell(row, 6), product.PriceBeforeDiscount);
            SetPercent(sheet.Cell(row, 7), product.DiscountPercent);
            SetNullableMoney(sheet.Cell(row, 8), product.CompetitorMinPrice);
            SetNullableMoney(sheet.Cell(row, 9), product.CompetitorAveragePrice);
            SetNullableMoney(sheet.Cell(row, 10), product.CompetitorMaxPrice);
            SetText(sheet.Cell(row, 11), product.CheapestCompetitorName);
            SetPercent(sheet.Cell(row, 12), product.PriceIndexPercent);
            sheet.Cell(row, 13).Value = PriceStatusLabel(product.Status);
            SetInteger(sheet.Cell(row, 14), product.CompetitorCount);
            row++;
        }

        sheet.Columns(1, headers.Length).AdjustToContents();
    }

    private static void WritePricesDaySheet(IXLWorksheet sheet, PricesMetricsResult result)
    {
        string[] headers =
        [
            "Дата",
            "Средняя собственная цена, ₽",
            "Средняя цена конкурентов, ₽",
            "Товаров",
        ];
        WriteHeaderRow(sheet, 1, headers);

        var row = 2;
        foreach (var point in result.Series)
        {
            SetDate(sheet.Cell(row, 1), point.Date);
            SetNullableMoney(sheet.Cell(row, 2), point.AverageOwnPrice);
            SetNullableMoney(sheet.Cell(row, 3), point.AverageCompetitorPrice);
            SetInteger(sheet.Cell(row, 4), point.ProductsCount);
            row++;
        }

        sheet.Columns(1, headers.Length).AdjustToContents();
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
        sheet.Cell(row + 1, 1).Value = SummaryNote;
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

    private static void SetDateTime(IXLCell cell, DateTimeOffset value)
    {
        cell.Value = value.ToOffset(MoscowTime.Offset).DateTime;
        cell.Style.NumberFormat.Format = DateTimeFormat;
    }

    private static void SetMoney(IXLCell cell, decimal value)
    {
        cell.Value = (double)value;
        cell.Style.NumberFormat.Format = MoneyFormat;
    }

    private static void SetNullableMoney(IXLCell cell, decimal? value)
    {
        if (value is { } amount)
        {
            cell.Value = (double)amount;
            cell.Style.NumberFormat.Format = MoneyFormat;
        }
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

    private static string NullableBoolLabel(bool? value)
        => value is { } flag ? BoolLabel(flag) : "—";

    private static string FormatMoscowDateTime(DateTimeOffset? value)
        => value is { } timestamp
            ? timestamp.ToOffset(MoscowTime.Offset).ToString(DateTimeFormat, CultureInfo.InvariantCulture)
            : "—";

    private static string ReconciliationStatusLabel(string status)
        => status switch
        {
            FinanceReconciliationStatus.Matched => "сверено",
            FinanceReconciliationStatus.Mismatch => "есть расхождения",
            FinanceReconciliationStatus.Unavailable => "нет данных",
            _ => status,
        };

    private static string PriceStatusLabel(string status)
        => status switch
        {
            PriceStatuses.Cheaper => "дешевле",
            PriceStatuses.Equal => "на уровне",
            PriceStatuses.MoreExpensive => "дороже",
            PriceStatuses.NoData => "нет данных",
            _ => status,
        };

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
