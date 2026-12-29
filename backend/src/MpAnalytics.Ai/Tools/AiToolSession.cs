using System.Globalization;
using System.Text;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Ai;
using MpAnalytics.Core.Analytics;
using MpAnalytics.Core.Bot;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Core.Reports;

namespace MpAnalytics.Ai.Tools;

internal sealed class AiToolSession
{
    private readonly SummaryMetricsService summaryMetricsService;
    private readonly StocksMetricsService stocksMetricsService;
    private readonly AdsMetricsService adsMetricsService;
    private readonly VarianceAnalysisService varianceAnalysisService;
    private readonly ReviewInsightsService reviewInsightsService;
    private readonly FunnelMetricsService funnelMetricsService;
    private readonly ReportService reportService;
    private readonly TimeProvider timeProvider;
    private readonly AiSessionContext context;
    private readonly Dictionary<string, AiTool> tools;
    private readonly Dictionary<string, ReportJob> createdReports = new(StringComparer.Ordinal);

    public AiToolSession(
        SummaryMetricsService summaryMetricsService,
        StocksMetricsService stocksMetricsService,
        AdsMetricsService adsMetricsService,
        VarianceAnalysisService varianceAnalysisService,
        ReviewInsightsService reviewInsightsService,
        FunnelMetricsService funnelMetricsService,
        ReportService reportService,
        TimeProvider timeProvider,
        AiSessionContext context)
    {
        ArgumentNullException.ThrowIfNull(summaryMetricsService);
        ArgumentNullException.ThrowIfNull(stocksMetricsService);
        ArgumentNullException.ThrowIfNull(adsMetricsService);
        ArgumentNullException.ThrowIfNull(varianceAnalysisService);
        ArgumentNullException.ThrowIfNull(reviewInsightsService);
        ArgumentNullException.ThrowIfNull(funnelMetricsService);
        ArgumentNullException.ThrowIfNull(reportService);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(context);

        this.summaryMetricsService = summaryMetricsService;
        this.stocksMetricsService = stocksMetricsService;
        this.adsMetricsService = adsMetricsService;
        this.varianceAnalysisService = varianceAnalysisService;
        this.reviewInsightsService = reviewInsightsService;
        this.funnelMetricsService = funnelMetricsService;
        this.reportService = reportService;
        this.timeProvider = timeProvider;
        this.context = context;

        var list = new List<AiTool>
        {
            new(
                AiToolNames.GetKpi,
                "Детерминированная сводка ключевых KPI (GMV, прибыль, маржа, заказы, выкупы, COGS) за период и сравнение с прошлым периодом.",
                AiToolSchemas.GetKpi,
                GetKpiAsync),
            new(
                AiToolNames.GetSalesBySku,
                "Топ SKU по выручке, валовой прибыли или проданным единицам с маржой; поддерживает фильтры по категории и артикулу.",
                AiToolSchemas.GetSalesBySku,
                GetSalesBySkuAsync),
            new(
                AiToolNames.GetStockHealth,
                "Состояние остатков: дни запаса, оборачиваемость, OOS-дни, упущенные продажи и самые рискованные SKU.",
                AiToolSchemas.GetStockHealth,
                GetStockHealthAsync),
            new(
                AiToolNames.GetAdsEfficiency,
                "Эффективность рекламы: расходы, CTR, CPC, ДРР, ROAS, сравнение с прошлым периодом и топ кампаний или SKU.",
                AiToolSchemas.GetAdsEfficiency,
                GetAdsEfficiencyAsync),
            new(
                AiToolNames.ExplainVariance,
                "Детерминированная декомпозиция изменений: ΔGMV, Δприбыли, Δзаказов, вклад SKU/категорий/маркетплейсов, реклама и OOS-риски.",
                AiToolSchemas.ExplainVariance,
                ExplainVarianceAsync),
            new(
                AiToolNames.GetReviewsSummary,
                "Сводка отзывов: средний рейтинг, распределение оценок, позитив/негатив и очищенные примеры.",
                AiToolSchemas.GetReviewsSummary,
                GetReviewsSummaryAsync),
            new(
                AiToolNames.GetFunnel,
                "Воронка продаж: просмотры, корзина, заказы, выкупы и конверсии за период, сравнение с прошлым периодом и срез по SKU.",
                AiToolSchemas.GetFunnel,
                GetFunnelAsync),
            new(
                AiToolNames.GenerateReport,
                "Создаёт асинхронный XLSX-отчёт (summary, assortment, stocks, ads, funnel, reviews, search, finance, supplies, prices) за период для пользователя.",
                AiToolSchemas.GenerateReport,
                GenerateReportAsync),
        };
        tools = list.ToDictionary(tool => tool.Name, StringComparer.Ordinal);
        Tools = list;
    }

    public IReadOnlyList<AiTool> Tools { get; }

    public bool HasTool(string name) => tools.ContainsKey(name);

    public Task<AiToolResult> ExecuteAsync(
        string name,
        IEnumerable<KeyValuePair<string, object?>>? arguments,
        CancellationToken cancellationToken)
    {
        if (!tools.TryGetValue(name, out var tool))
        {
            return Task.FromResult(AiToolResult.Unavailable($"Инструмент '{name}' недоступен."));
        }

        return tool.ExecuteAsync(AiToolArguments.From(arguments), cancellationToken);
    }

    public async Task<(string Text, AiTable Table)> BuildFallbackKpiAsync(
        CancellationToken cancellationToken)
    {
        var summary = await summaryMetricsService.GetSummaryAsync(
            new MetricsQuery(context.From, context.To, context.Marketplace),
            cancellationToken);
        return (SummaryTextFormatter.Format(summary), BuildKpiTable(summary));
    }

    private static string MarketplaceKey(Marketplace? marketplace)
        => marketplace switch
        {
            Marketplace.Wb => "wb",
            Marketplace.Ozon => "ozon",
            null => "all",
            _ => "all",
        };

    private static bool ContainsIgnoreCase(string? source, string value)
        => source is not null && source.Contains(value, StringComparison.OrdinalIgnoreCase);

    private static string ReportStatusLabel(ReportStatus status)
        => status switch
        {
            ReportStatus.Queued => "В очереди",
            ReportStatus.Running => "Формируется",
            ReportStatus.Succeeded => "Готов",
            ReportStatus.Failed => "Ошибка",
            ReportStatus.Expired => "Истёк",
            _ => status.ToString(),
        };

    private static string ReportTypeLabel(string type)
        => type switch
        {
            ReportJob.SummaryType => "Сводка P&L",
            ReportJob.AssortmentType => "Ассортимент ABC/XYZ",
            ReportJob.StocksType => "Остатки",
            ReportJob.AdsType => "Реклама",
            ReportJob.FunnelType => "Воронка продаж",
            ReportJob.ReviewsType => "Отзывы и вопросы",
            ReportJob.SearchType => "Поисковые запросы",
            ReportJob.FinanceType => "Финансы и unit-экономика",
            ReportJob.SuppliesType => "Поставки и приёмка",
            ReportJob.PricesType => "Цены и конкуренты",
            _ => type,
        };

    private (DateOnly From, DateOnly To) ResolvePeriod(AiToolArguments arguments)
    {
        if (arguments.GetInt("days") is not { } days)
        {
            return (context.From, context.To);
        }

        var clamped = Math.Clamp(days, 1, MetricsLimits.MaxPeriodDays);
        var today = MoscowTime.Today(timeProvider.GetUtcNow());
        return (today.AddDays(-(clamped - 1)), today);
    }

    private Marketplace? ResolveMarketplace(AiToolArguments arguments)
    {
        var raw = arguments.GetString("marketplace", 32);
        if (raw is null)
        {
            return context.Marketplace;
        }

        return raw.ToLowerInvariant() switch
        {
            "wb" or "wildberries" or "вб" => Marketplace.Wb,
            "ozon" or "озон" => Marketplace.Ozon,
            "all" or "both" or "any" or "все" => null,
            _ => context.Marketplace,
        };
    }

    private static int ResolveLimit(AiToolArguments arguments, int defaultLimit)
    {
        var limit = arguments.GetInt("limit");
        return Math.Clamp(limit ?? defaultLimit, 1, 20);
    }

    private async Task<AiToolResult> GetKpiAsync(
        AiToolArguments arguments,
        CancellationToken cancellationToken)
    {
        var (from, to) = ResolvePeriod(arguments);
        var marketplace = ResolveMarketplace(arguments);
        var summary = await summaryMetricsService.GetSummaryAsync(
            new MetricsQuery(from, to, marketplace),
            cancellationToken);
        var data = new
        {
            from,
            to,
            marketplace = MarketplaceKey(marketplace),
            current = summary.Current,
            previous = summary.Previous,
            byMarketplace = summary.ByMarketplace
                .Select(row => new
                {
                    marketplace = MarketplaceKey(row.Marketplace),
                    metrics = row.Metrics,
                })
                .ToList(),
        };
        return AiToolResult.Ok(BuildKpiSummary(summary), data, BuildKpiTable(summary));
    }

    private static string BuildKpiSummary(SummaryMetricsResult summary)
    {
        var current = summary.Current;
        var previous = summary.Previous;
        var builder = new StringBuilder();
        builder.Append("Сводка за ")
            .Append(AiFormat.Period(summary.From, summary.To))
            .Append(" (")
            .Append(AiFormat.MarketplaceLabel(summary.Marketplace))
            .Append("): GMV заказанный ")
            .Append(AiFormat.Money(current.GmvOrdered))
            .Append("; GMV выкупленный ")
            .Append(AiFormat.Money(current.GmvBought))
            .Append("; заказы ")
            .Append(AiFormat.Count(current.Orders))
            .Append("; выкупы ")
            .Append(AiFormat.Count(current.Buyouts))
            .Append("; отмены ")
            .Append(AiFormat.Count(current.Cancellations))
            .Append("; возвраты ")
            .Append(AiFormat.Count(current.Returns))
            .Append("; средний чек ")
            .Append(AiFormat.Money(current.AverageCheck))
            .Append("; COGS ")
            .Append(AiFormat.Money(current.Cogs))
            .Append("; валовая прибыль ")
            .Append(AiFormat.Money(current.GrossProfit))
            .Append(" (маржа ")
            .Append(AiFormat.Percent(current.GrossMarginPercent))
            .Append(')');
        if (current.UnitsWithoutCost > 0)
        {
            builder.Append("; единиц без себестоимости ")
                .Append(AiFormat.Count(current.UnitsWithoutCost));
        }

        builder.Append(". К прошлому периоду (")
            .Append(AiFormat.Period(summary.PreviousFrom, summary.PreviousTo))
            .Append("): GMV выкупленный ")
            .Append(AiFormat.SignedPercent(AiFormat.ChangePercent(current.GmvBought, previous.GmvBought)))
            .Append(", валовая прибыль ")
            .Append(AiFormat.SignedPercent(AiFormat.ChangePercent(current.GrossProfit, previous.GrossProfit)))
            .Append(", заказы ")
            .Append(AiFormat.SignedPercent(AiFormat.ChangePercent(current.Orders, previous.Orders)))
            .Append('.');
        if (summary.ByMarketplace.Count > 0)
        {
            builder.Append(" По маркетплейсам:");
            foreach (var row in summary.ByMarketplace)
            {
                builder.Append(' ')
                    .Append(AiFormat.MarketplaceShort(row.Marketplace))
                    .Append(" — GMV ")
                    .Append(AiFormat.Money(row.Metrics.GmvBought))
                    .Append(", прибыль ")
                    .Append(AiFormat.Money(row.Metrics.GrossProfit))
                    .Append(';');
            }

            builder.Length -= 1;
            builder.Append('.');
        }

        return builder.ToString();
    }

    private static AiTable BuildKpiTable(SummaryMetricsResult summary)
    {
        var current = summary.Current;
        var previous = summary.Previous;
        AiTableColumn[] columns =
        [
            new("metric", "Показатель", AiColumnFormat.Text),
            new("current", "Текущий период", AiColumnFormat.Text),
            new("previous", "Прошлый период", AiColumnFormat.Text),
        ];
        IReadOnlyDictionary<string, string>[] rows =
        [
            AiFormat.Row(("metric", "GMV заказанный"), ("current", AiFormat.Money(current.GmvOrdered)), ("previous", AiFormat.Money(previous.GmvOrdered))),
            AiFormat.Row(("metric", "GMV выкупленный"), ("current", AiFormat.Money(current.GmvBought)), ("previous", AiFormat.Money(previous.GmvBought))),
            AiFormat.Row(("metric", "Заказы"), ("current", AiFormat.Count(current.Orders)), ("previous", AiFormat.Count(previous.Orders))),
            AiFormat.Row(("metric", "Выкупы"), ("current", AiFormat.Count(current.Buyouts)), ("previous", AiFormat.Count(previous.Buyouts))),
            AiFormat.Row(("metric", "Отмены"), ("current", AiFormat.Count(current.Cancellations)), ("previous", AiFormat.Count(previous.Cancellations))),
            AiFormat.Row(("metric", "Возвраты"), ("current", AiFormat.Count(current.Returns)), ("previous", AiFormat.Count(previous.Returns))),
            AiFormat.Row(("metric", "Средний чек"), ("current", AiFormat.Money(current.AverageCheck)), ("previous", AiFormat.Money(previous.AverageCheck))),
            AiFormat.Row(("metric", "COGS"), ("current", AiFormat.Money(current.Cogs)), ("previous", AiFormat.Money(previous.Cogs))),
            AiFormat.Row(("metric", "Валовая прибыль"), ("current", AiFormat.Money(current.GrossProfit)), ("previous", AiFormat.Money(previous.GrossProfit))),
            AiFormat.Row(("metric", "Маржа"), ("current", AiFormat.Percent(current.GrossMarginPercent)), ("previous", AiFormat.Percent(previous.GrossMarginPercent))),
        ];
        return new AiTable(
            $"Ключевые KPI за {AiFormat.Period(summary.From, summary.To)}",
            columns,
            rows);
    }

    private async Task<AiToolResult> GetSalesBySkuAsync(
        AiToolArguments arguments,
        CancellationToken cancellationToken)
    {
        var (from, to) = ResolvePeriod(arguments);
        var marketplace = ResolveMarketplace(arguments);
        var category = arguments.GetString("category", ReportJob.MaxCategoryLength);
        var sku = arguments.GetString("sku", ReportJob.MaxSkuLength);
        var limit = ResolveLimit(arguments, 10);
        var sortBy = (arguments.GetString("sort_by", 32) ?? "gmv_bought").ToLowerInvariant();
        if (sortBy is not ("gmv_bought" or "gross_profit" or "units_bought"))
        {
            sortBy = "gmv_bought";
        }

        var summary = await summaryMetricsService.GetSummaryAsync(
            new MetricsQuery(from, to, marketplace),
            cancellationToken);
        IEnumerable<SkuMetricsRow> filtered = summary.BySku;
        if (category is not null)
        {
            filtered = filtered.Where(row =>
                string.Equals(row.Category?.Trim(), category, StringComparison.OrdinalIgnoreCase));
        }

        if (sku is not null)
        {
            filtered = filtered.Where(row =>
                ContainsIgnoreCase(row.VendorCode, sku) || ContainsIgnoreCase(row.Title, sku));
        }

        IOrderedEnumerable<SkuMetricsRow> ordered = sortBy switch
        {
            "gross_profit" => filtered.OrderByDescending(row => row.Metrics.GrossProfit),
            "units_bought" => filtered.OrderByDescending(row => row.Metrics.UnitsBought),
            _ => filtered.OrderByDescending(row => row.Metrics.GmvBought),
        };
        var selected = ordered
            .ThenByDescending(row => row.Metrics.GmvBought)
            .ThenBy(row => row.VendorCode ?? row.Title ?? string.Empty, StringComparer.Ordinal)
            .ThenBy(row => row.ProductId)
            .Take(limit)
            .ToList();
        var dataRows = selected
            .Select(row => new
            {
                productId = row.ProductId,
                marketplace = MarketplaceKey(row.Marketplace),
                vendorCode = row.VendorCode,
                title = row.Title,
                category = row.Category,
                gmvBought = row.Metrics.GmvBought,
                cogs = row.Metrics.Cogs,
                grossProfit = row.Metrics.GrossProfit,
                grossMarginPercent = row.Metrics.GrossMarginPercent,
                unitsBought = row.Metrics.UnitsBought,
                unitsWithoutCost = row.Metrics.UnitsWithoutCost,
                cogsComplete = row.Metrics.CogsComplete,
            })
            .ToList();
        if (selected.Count == 0)
        {
            return AiToolResult.Unavailable(
                $"За период {AiFormat.Period(from, to)} ({AiFormat.MarketplaceLabel(marketplace)}) не найдено продаж по выбранным фильтрам.",
                new
                {
                    from,
                    to,
                    marketplace = MarketplaceKey(marketplace),
                    category,
                    sku,
                    sortBy,
                    rows = Array.Empty<object>(),
                });
        }

        var sortLabel = sortBy switch
        {
            "gross_profit" => "по валовой прибыли",
            "units_bought" => "по проданным единицам",
            _ => "по выкупленному GMV",
        };
        var builder = new StringBuilder();
        builder.Append("Топ SKU за ")
            .Append(AiFormat.Period(from, to))
            .Append(" (")
            .Append(AiFormat.MarketplaceLabel(marketplace))
            .Append(", ")
            .Append(sortLabel)
            .Append("): ");
        var shown = Math.Min(selected.Count, 5);
        for (var index = 0; index < shown; index++)
        {
            var row = selected[index];
            builder.Append(index + 1)
                .Append(") ")
                .Append(AiFormat.SkuLabel(row.VendorCode, row.Title, row.ProductId))
                .Append(" — GMV ")
                .Append(AiFormat.Money(row.Metrics.GmvBought))
                .Append(", прибыль ")
                .Append(AiFormat.Money(row.Metrics.GrossProfit))
                .Append(", маржа ")
                .Append(AiFormat.Percent(row.Metrics.GrossMarginPercent))
                .Append(", единиц ")
                .Append(AiFormat.Count(row.Metrics.UnitsBought))
                .Append("; ");
        }

        builder.Length -= 2;
        if (selected.Count > shown)
        {
            builder.Append("; и ещё ").Append(selected.Count - shown).Append(" SKU в таблице.");
        }
        else
        {
            builder.Append('.');
        }

        AiTableColumn[] columns =
        [
            new("sku", "SKU", AiColumnFormat.Text),
            new("title", "Название", AiColumnFormat.Text),
            new("marketplace", "МП", AiColumnFormat.Text),
            new("gmvBought", "GMV выкупленный", AiColumnFormat.Money),
            new("grossProfit", "Валовая прибыль", AiColumnFormat.Money),
            new("grossMarginPercent", "Маржа", AiColumnFormat.Percent),
            new("unitsBought", "Единиц", AiColumnFormat.Count),
        ];
        var tableRows = selected
            .Select(row => AiFormat.Row(
                ("sku", row.VendorCode ?? "—"),
                ("title", row.Title ?? "—"),
                ("marketplace", AiFormat.MarketplaceShort(row.Marketplace)),
                ("gmvBought", AiFormat.Money(row.Metrics.GmvBought)),
                ("grossProfit", AiFormat.Money(row.Metrics.GrossProfit)),
                ("grossMarginPercent", AiFormat.Percent(row.Metrics.GrossMarginPercent)),
                ("unitsBought", AiFormat.Count(row.Metrics.UnitsBought))))
            .ToList();
        var table = new AiTable(
            $"Топ SKU за {AiFormat.Period(from, to)} ({AiFormat.MarketplaceLabel(marketplace)})",
            columns,
            tableRows);
        return AiToolResult.Ok(
            builder.ToString(),
            new
            {
                from,
                to,
                marketplace = MarketplaceKey(marketplace),
                category,
                sku,
                sortBy,
                rows = dataRows,
            },
            table);
    }

    private async Task<AiToolResult> GetStockHealthAsync(
        AiToolArguments arguments,
        CancellationToken cancellationToken)
    {
        var (from, to) = ResolvePeriod(arguments);
        var marketplace = ResolveMarketplace(arguments);
        var category = arguments.GetString("category", ReportJob.MaxCategoryLength);
        var sku = arguments.GetString("sku", ReportJob.MaxSkuLength);
        var warehouse = arguments.GetString("warehouse", ReportJob.MaxWarehouseLength);
        var limit = ResolveLimit(arguments, 10);
        var result = await stocksMetricsService.GetAsync(
            new StocksQuery(from, to, marketplace, category, sku, warehouse),
            cancellationToken);
        if (result.BySku.Count == 0)
        {
            return AiToolResult.Unavailable(
                $"За период {AiFormat.Period(from, to)} ({AiFormat.MarketplaceLabel(marketplace)}) нет данных по остаткам.",
                new
                {
                    from,
                    to,
                    marketplace = MarketplaceKey(marketplace),
                    category,
                    sku,
                    warehouse,
                    rows = Array.Empty<object>(),
                });
        }

        var risky = result.BySku
            .OrderByDescending(row => row.LostSalesEstimate)
            .ThenByDescending(row => row.OosDays)
            .ThenBy(row => row.DaysOfCover ?? decimal.MaxValue)
            .ThenBy(row => row.VendorCode ?? row.Title ?? string.Empty, StringComparer.Ordinal)
            .Take(limit)
            .ToList();
        var builder = new StringBuilder();
        builder.Append("Остатки за ")
            .Append(AiFormat.Period(from, to))
            .Append(" (")
            .Append(AiFormat.MarketplaceLabel(marketplace))
            .Append("): всего ")
            .Append(AiFormat.Count(result.TotalStockUnits))
            .Append(" ед. стоимостью ")
            .Append(AiFormat.Money(result.TotalStockValue))
            .Append("; SKU ")
            .Append(AiFormat.Count(result.SkuCount))
            .Append(", без остатка ")
            .Append(AiFormat.Count(result.ZeroStockSkuCount))
            .Append("; OOS-дней ")
            .Append(AiFormat.Count(result.TotalOosDays))
            .Append("; упущенные продажи ")
            .Append(AiFormat.Number(result.LostSalesUnits))
            .Append(" ед. / ")
            .Append(AiFormat.Money(result.LostSalesEstimate))
            .Append(". Рискованные SKU: ");
        var shown = Math.Min(risky.Count, 3);
        for (var index = 0; index < shown; index++)
        {
            var row = risky[index];
            builder.Append(index + 1)
                .Append(") ")
                .Append(AiFormat.SkuLabel(row.VendorCode, row.Title, row.ProductId))
                .Append(" — остаток ")
                .Append(AiFormat.Count(row.CurrentStock))
                .Append(", дней запаса ")
                .Append(AiFormat.Number(row.DaysOfCover))
                .Append(", OOS ")
                .Append(AiFormat.Count(row.OosDays))
                .Append(" дн., упущено ")
                .Append(AiFormat.Money(row.LostSalesEstimate))
                .Append("; ");
        }

        builder.Length -= 2;
        builder.Append('.');

        AiTableColumn[] columns =
        [
            new("sku", "SKU", AiColumnFormat.Text),
            new("title", "Название", AiColumnFormat.Text),
            new("marketplace", "МП", AiColumnFormat.Text),
            new("currentStock", "Остаток", AiColumnFormat.Count),
            new("daysOfCover", "Дней запаса", AiColumnFormat.Number),
            new("turnoverDays", "Оборачиваемость, дн.", AiColumnFormat.Number),
            new("oosDays", "OOS-дни", AiColumnFormat.Count),
            new("lostSalesEstimate", "Упущенные продажи", AiColumnFormat.Money),
        ];
        var tableRows = risky
            .Select(row => AiFormat.Row(
                ("sku", row.VendorCode ?? "—"),
                ("title", row.Title ?? "—"),
                ("marketplace", AiFormat.MarketplaceShort(row.Marketplace)),
                ("currentStock", AiFormat.Count(row.CurrentStock)),
                ("daysOfCover", AiFormat.Number(row.DaysOfCover)),
                ("turnoverDays", AiFormat.Number(row.TurnoverDays)),
                ("oosDays", AiFormat.Count(row.OosDays)),
                ("lostSalesEstimate", AiFormat.Money(row.LostSalesEstimate))))
            .ToList();
        var table = new AiTable(
            $"Рискованные SKU по остаткам за {AiFormat.Period(from, to)}",
            columns,
            tableRows);
        return AiToolResult.Ok(
            builder.ToString(),
            new
            {
                from,
                to,
                marketplace = MarketplaceKey(marketplace),
                category,
                sku,
                warehouse,
                totals = new
                {
                    totalStockUnits = result.TotalStockUnits,
                    totalStockValue = result.TotalStockValue,
                    skuCount = result.SkuCount,
                    zeroStockSkuCount = result.ZeroStockSkuCount,
                    totalOosDays = result.TotalOosDays,
                    lostSalesUnits = result.LostSalesUnits,
                    lostSalesEstimate = result.LostSalesEstimate,
                },
                rows = risky
                    .Select(row => new
                    {
                        productId = row.ProductId,
                        marketplace = MarketplaceKey(row.Marketplace),
                        vendorCode = row.VendorCode,
                        title = row.Title,
                        category = row.Category,
                        currentStock = row.CurrentStock,
                        daysOfCover = row.DaysOfCover,
                        turnoverDays = row.TurnoverDays,
                        oosDays = row.OosDays,
                        lostSalesUnits = row.LostSalesUnits,
                        lostSalesEstimate = row.LostSalesEstimate,
                    })
                    .ToList(),
            },
            table);
    }

    private async Task<AiToolResult> GetAdsEfficiencyAsync(
        AiToolArguments arguments,
        CancellationToken cancellationToken)
    {
        var (from, to) = ResolvePeriod(arguments);
        var marketplace = ResolveMarketplace(arguments);
        var category = arguments.GetString("category", ReportJob.MaxCategoryLength);
        var sku = arguments.GetString("sku", ReportJob.MaxSkuLength);
        var campaign = arguments.GetString("campaign", ReportJob.MaxCampaignLength);
        var groupBy = (arguments.GetString("group_by", 32) ?? "campaign").ToLowerInvariant();
        if (groupBy != "sku")
        {
            groupBy = "campaign";
        }

        var limit = ResolveLimit(arguments, 10);
        var result = await adsMetricsService.GetAsync(
            new AdsQuery(from, to, marketplace, category, sku, campaign),
            cancellationToken);
        var hasData = result.Current.Impressions > 0
            || result.Current.Clicks > 0
            || result.Current.Spend > 0m
            || result.Current.AttributedRevenue > 0m
            || result.Current.Orders > 0;
        if (!hasData)
        {
            return AiToolResult.Unavailable(
                $"Данных по рекламе за {AiFormat.Period(from, to)} ({AiFormat.MarketplaceLabel(marketplace)}) нет.",
                new
                {
                    from,
                    to,
                    marketplace = MarketplaceKey(marketplace),
                    groupBy,
                    current = result.Current,
                    previous = result.Previous,
                    rows = Array.Empty<object>(),
                });
        }

        var allRows = groupBy == "sku"
            ? result.BySku
                .Select(row => new AdRow(
                    row.ProductId.ToString(),
                    AiFormat.SkuLabel(row.VendorCode, row.Title, row.ProductId),
                    row.Marketplace,
                    row.Impressions,
                    row.Clicks,
                    row.Spend,
                    row.AttributedRevenue,
                    row.Orders,
                    row.CtrPercent,
                    row.Cpc,
                    row.DrrPercent,
                    row.Roas))
                .ToList()
            : result.ByCampaign
                .Select(row => new AdRow(
                    row.CampaignId,
                    row.CampaignName ?? row.CampaignId,
                    row.Marketplace,
                    row.Impressions,
                    row.Clicks,
                    row.Spend,
                    row.AttributedRevenue,
                    row.Orders,
                    row.CtrPercent,
                    row.Cpc,
                    row.DrrPercent,
                    row.Roas))
                .ToList();
        var selected = allRows
            .OrderByDescending(row => row.Spend)
            .ThenByDescending(row => row.AttributedRevenue)
            .ThenBy(row => row.Name, StringComparer.Ordinal)
            .Take(limit)
            .ToList();
        var summary = BuildAdsSummary(from, to, marketplace, groupBy, result, selected);

        AiTable? table = null;
        if (selected.Count > 0)
        {
            AiTableColumn[] columns =
            [
                new("name", groupBy == "sku" ? "SKU" : "Кампания", AiColumnFormat.Text),
                new("marketplace", "МП", AiColumnFormat.Text),
                new("spend", "Расход", AiColumnFormat.Money),
                new("impressions", "Показы", AiColumnFormat.Count),
                new("clicks", "Клики", AiColumnFormat.Count),
                new("ctrPercent", "CTR", AiColumnFormat.Percent),
                new("cpc", "CPC", AiColumnFormat.Money),
                new("drrPercent", "ДРР", AiColumnFormat.Percent),
                new("roas", "ROAS", AiColumnFormat.Number),
                new("orders", "Заказы", AiColumnFormat.Count),
            ];
            var tableRows = selected
                .Select(row => AiFormat.Row(
                    ("name", row.Name),
                    ("marketplace", AiFormat.MarketplaceShort(row.Marketplace)),
                    ("spend", AiFormat.Money(row.Spend)),
                    ("impressions", AiFormat.Count(row.Impressions)),
                    ("clicks", AiFormat.Count(row.Clicks)),
                    ("ctrPercent", AiFormat.Percent(row.CtrPercent)),
                    ("cpc", AiFormat.Money(row.Cpc ?? 0m)),
                    ("drrPercent", AiFormat.Percent(row.DrrPercent)),
                    ("roas", AiFormat.Number(row.Roas)),
                    ("orders", AiFormat.Count(row.Orders))))
                .ToList();
            table = new AiTable(
                $"Реклама: топ {(groupBy == "sku" ? "SKU" : "кампаний")} за {AiFormat.Period(from, to)}",
                columns,
                tableRows);
        }

        return AiToolResult.Ok(
            summary,
            new
            {
                from,
                to,
                marketplace = MarketplaceKey(marketplace),
                groupBy,
                current = result.Current,
                previous = result.Previous,
                gmvBought = result.GmvBought,
                previousGmvBought = result.PreviousGmvBought,
                rows = selected
                    .Select(row => new
                    {
                        key = row.Key,
                        name = row.Name,
                        marketplace = MarketplaceKey(row.Marketplace),
                        impressions = row.Impressions,
                        clicks = row.Clicks,
                        spend = row.Spend,
                        attributedRevenue = row.AttributedRevenue,
                        orders = row.Orders,
                        ctrPercent = row.CtrPercent,
                        cpc = row.Cpc,
                        drrPercent = row.DrrPercent,
                        roas = row.Roas,
                    })
                    .ToList(),
            },
            table);
    }

    private static string BuildAdsSummary(
        DateOnly from,
        DateOnly to,
        Marketplace? marketplace,
        string groupBy,
        AdsMetricsResult result,
        IReadOnlyList<AdRow> selected)
    {
        var current = result.Current;
        var previous = result.Previous;
        var builder = new StringBuilder();
        builder.Append("Реклама за ")
            .Append(AiFormat.Period(from, to))
            .Append(" (")
            .Append(AiFormat.MarketplaceLabel(marketplace))
            .Append("): расход ")
            .Append(AiFormat.Money(current.Spend))
            .Append("; атрибутированная выручка ")
            .Append(AiFormat.Money(current.AttributedRevenue))
            .Append("; показы ")
            .Append(AiFormat.Count(current.Impressions))
            .Append("; клики ")
            .Append(AiFormat.Count(current.Clicks))
            .Append("; CTR ")
            .Append(AiFormat.Percent(current.CtrPercent))
            .Append("; CPC ")
            .Append(AiFormat.Money(current.Cpc ?? 0m))
            .Append("; ДРР ")
            .Append(AiFormat.Percent(current.DrrPercent))
            .Append("; ROAS ")
            .Append(AiFormat.Number(current.Roas))
            .Append("; заказы ")
            .Append(AiFormat.Count(current.Orders))
            .Append(". К прошлому периоду: расход ")
            .Append(AiFormat.SignedPercent(AiFormat.ChangePercent(current.Spend, previous.Spend)))
            .Append(", ДРР ")
            .Append(AiFormat.SignedPp(AiFormat.PpDelta(current.DrrPercent, previous.DrrPercent)))
            .Append('.');
        if (selected.Count > 0)
        {
            builder.Append(" Топ ")
                .Append(groupBy == "sku" ? "SKU" : "кампаний")
                .Append(": ");
            var shown = Math.Min(selected.Count, 5);
            for (var index = 0; index < shown; index++)
            {
                var row = selected[index];
                builder.Append(index + 1)
                    .Append(") ")
                    .Append(row.Name)
                    .Append(" — расход ")
                    .Append(AiFormat.Money(row.Spend))
                    .Append(", ДРР ")
                    .Append(AiFormat.Percent(row.DrrPercent))
                    .Append(", ROAS ")
                    .Append(AiFormat.Number(row.Roas))
                    .Append("; ");
            }

            builder.Length -= 2;
            builder.Append('.');
        }

        return builder.ToString();
    }

    private async Task<AiToolResult> ExplainVarianceAsync(
        AiToolArguments arguments,
        CancellationToken cancellationToken)
    {
        var (from, to) = ResolvePeriod(arguments);
        var marketplace = ResolveMarketplace(arguments);
        var variance = await varianceAnalysisService.GetAsync(
            new VarianceQuery(from, to, marketplace),
            cancellationToken);
        var ads = await adsMetricsService.GetAsync(
            new AdsQuery(from, to, marketplace, null, null, null),
            cancellationToken);
        var stocks = await stocksMetricsService.GetAsync(
            new StocksQuery(from, to, marketplace, null, null, null),
            cancellationToken);
        var hasData = variance.Current.GmvOrdered != 0m
            || variance.Current.GmvBought != 0m
            || variance.Current.Orders != 0
            || variance.Previous.GmvOrdered != 0m
            || variance.Previous.GmvBought != 0m
            || variance.Previous.Orders != 0;
        if (!hasData)
        {
            return AiToolResult.Unavailable(
                $"Недостаточно данных для анализа изменений за {AiFormat.Period(from, to)} ({AiFormat.MarketplaceLabel(marketplace)}): продаж нет ни в текущем, ни в предыдущем периоде.",
                new
                {
                    from,
                    to,
                    previousFrom = variance.PreviousFrom,
                    previousTo = variance.PreviousTo,
                    marketplace = MarketplaceKey(marketplace),
                });
        }

        var summary = BuildVarianceSummary(variance, ads, stocks);
        var tableRows = new List<IReadOnlyDictionary<string, string>>();
        foreach (var row in variance.BySku.Take(5))
        {
            tableRows.Add(BuildContributorRow("SKU: " + row.Label, row));
        }

        foreach (var row in variance.ByCategory.Take(3))
        {
            tableRows.Add(BuildContributorRow("Категория: " + row.Label, row));
        }

        foreach (var row in variance.ByMarketplace)
        {
            tableRows.Add(BuildContributorRow("МП: " + row.Label, row));
        }

        AiTableColumn[] columns =
        [
            new("driver", "Драйвер", AiColumnFormat.Text),
            new("gmvCurrent", "GMV тек.", AiColumnFormat.Money),
            new("gmvPrevious", "GMV прошл.", AiColumnFormat.Money),
            new("gmvDelta", "ΔGMV", AiColumnFormat.Money),
            new("profitDelta", "ΔПрибыль", AiColumnFormat.Money),
        ];
        var table = new AiTable(
            $"Декомпозиция изменений за {AiFormat.Period(from, to)}",
            columns,
            tableRows);
        return AiToolResult.Ok(
            summary,
            new
            {
                from,
                to,
                previousFrom = variance.PreviousFrom,
                previousTo = variance.PreviousTo,
                marketplace = MarketplaceKey(marketplace),
                current = variance.Current,
                previous = variance.Previous,
                delta = variance.Delta,
                byMarketplace = variance.ByMarketplace.Select(ToPayload).ToList(),
                byCategory = variance.ByCategory.Take(10).Select(ToPayload).ToList(),
                bySku = variance.BySku.Take(10).Select(ToPayload).ToList(),
                ads = new
                {
                    current = ads.Current,
                    previous = ads.Previous,
                },
                stocks = new
                {
                    totalStockUnits = stocks.TotalStockUnits,
                    zeroStockSkuCount = stocks.ZeroStockSkuCount,
                    totalOosDays = stocks.TotalOosDays,
                    lostSalesUnits = stocks.LostSalesUnits,
                    lostSalesEstimate = stocks.LostSalesEstimate,
                },
            },
            table);
    }

    private static string BuildVarianceSummary(
        VarianceAnalysisResult variance,
        AdsMetricsResult ads,
        StocksMetricsResult stocks)
    {
        var current = variance.Current;
        var previous = variance.Previous;
        var delta = variance.Delta;
        var builder = new StringBuilder();
        builder.Append("Изменение за ")
            .Append(AiFormat.Period(variance.From, variance.To))
            .Append(" к ")
            .Append(AiFormat.Period(variance.PreviousFrom, variance.PreviousTo))
            .Append(" (")
            .Append(AiFormat.MarketplaceLabel(variance.Marketplace))
            .Append("): GMV заказанный ")
            .Append(AiFormat.Money(current.GmvOrdered))
            .Append(" (Δ ")
            .Append(AiFormat.SignedMoney(delta.GmvOrderedDelta))
            .Append("); GMV выкупленный ")
            .Append(AiFormat.Money(current.GmvBought))
            .Append(" (Δ ")
            .Append(AiFormat.SignedMoney(delta.GmvBoughtDelta))
            .Append("); валовая прибыль ")
            .Append(AiFormat.Money(current.GrossProfit))
            .Append(" (Δ ")
            .Append(AiFormat.SignedMoney(delta.GrossProfitDelta))
            .Append("); маржа ")
            .Append(AiFormat.Percent(current.GrossMarginPercent))
            .Append(" (Δ ")
            .Append(AiFormat.SignedPp(delta.GrossMarginDeltaPp))
            .Append("); заказы ")
            .Append(AiFormat.Count(current.Orders))
            .Append(" (Δ ")
            .Append(AiFormat.SignedCount(delta.OrdersDelta))
            .Append("); выкупы ")
            .Append(AiFormat.Count(current.Buyouts))
            .Append(" (Δ ")
            .Append(AiFormat.SignedCount(current.Buyouts - previous.Buyouts))
            .Append(").");

        var drivers = new List<string>();
        foreach (var row in variance.BySku.Take(3))
        {
            drivers.Add(
                $"SKU {row.Label} (ΔGMV {AiFormat.SignedMoney(row.GmvBoughtDelta)}, Δприбыль {AiFormat.SignedMoney(row.GrossProfitDelta)})");
        }

        foreach (var row in variance.ByCategory.Take(2))
        {
            drivers.Add($"категория {row.Label} (ΔGMV {AiFormat.SignedMoney(row.GmvBoughtDelta)})");
        }

        foreach (var row in variance.ByMarketplace)
        {
            drivers.Add($"МП {row.Label} (ΔGMV {AiFormat.SignedMoney(row.GmvBoughtDelta)})");
        }

        if (drivers.Count > 0)
        {
            builder.Append(" Основные драйверы: ")
                .Append(string.Join("; ", drivers))
                .Append('.');
        }

        if (ads.Current.Impressions > 0
            || ads.Current.Spend > 0m
            || ads.Current.AttributedRevenue > 0m
            || ads.Previous.Spend > 0m)
        {
            builder.Append(" Реклама: расход ")
                .Append(AiFormat.Money(ads.Current.Spend))
                .Append(" (Δ ")
                .Append(AiFormat.SignedPercent(AiFormat.ChangePercent(ads.Current.Spend, ads.Previous.Spend)))
                .Append("), ДРР ")
                .Append(AiFormat.Percent(ads.Current.DrrPercent))
                .Append(" (Δ ")
                .Append(AiFormat.SignedPp(AiFormat.PpDelta(ads.Current.DrrPercent, ads.Previous.DrrPercent)))
                .Append(").");
        }
        else
        {
            builder.Append(" Реклама: данных за период нет.");
        }

        builder.Append(" Стоки: OOS-дней ")
            .Append(AiFormat.Count(stocks.TotalOosDays))
            .Append(", упущенные продажи ")
            .Append(AiFormat.Money(stocks.LostSalesEstimate))
            .Append(" (")
            .Append(AiFormat.Number(stocks.LostSalesUnits))
            .Append(" ед.), SKU без остатка ")
            .Append(AiFormat.Count(stocks.ZeroStockSkuCount))
            .Append('.');
        return builder.ToString();
    }

    private static IReadOnlyDictionary<string, string> BuildContributorRow(
        string label,
        VarianceContributor row)
        => AiFormat.Row(
            ("driver", label),
            ("gmvCurrent", AiFormat.Money(row.GmvBoughtCurrent)),
            ("gmvPrevious", AiFormat.Money(row.GmvBoughtPrevious)),
            ("gmvDelta", AiFormat.SignedMoney(row.GmvBoughtDelta)),
            ("profitDelta", AiFormat.SignedMoney(row.GrossProfitDelta)));

    private static ContributorPayload ToPayload(VarianceContributor row)
        => new(
            row.ProductId,
            row.Key,
            row.Label,
            row.Marketplace is { } marketplace ? MarketplaceKey(marketplace) : null,
            row.Category,
            row.GmvBoughtCurrent,
            row.GmvBoughtPrevious,
            row.GmvBoughtDelta,
            row.GrossProfitCurrent,
            row.GrossProfitPrevious,
            row.GrossProfitDelta);

    private async Task<AiToolResult> GetReviewsSummaryAsync(
        AiToolArguments arguments,
        CancellationToken cancellationToken)
    {
        var (from, to) = ResolvePeriod(arguments);
        var marketplace = ResolveMarketplace(arguments);
        var limit = ResolveLimit(arguments, 5);
        var result = await reviewInsightsService.GetAsync(
            new ReviewInsightsQuery(from, to, marketplace),
            cancellationToken);
        if (!result.Available)
        {
            return AiToolResult.Unavailable(
                $"Данных по отзывам за {AiFormat.Period(from, to)} ({AiFormat.MarketplaceLabel(marketplace)}) нет.",
                new
                {
                    from,
                    to,
                    marketplace = MarketplaceKey(marketplace),
                });
        }

        var selected = result.Samples
            .OrderBy(sample => sample.Rating <= 3 ? 0 : 1)
            .Take(limit)
            .ToList();
        var distribution = result.Distribution;
        var builder = new StringBuilder();
        builder.Append("Отзывы за ")
            .Append(AiFormat.Period(result.From, result.To))
            .Append(" (")
            .Append(AiFormat.MarketplaceLabel(result.Marketplace))
            .Append("): всего ")
            .Append(AiFormat.Count(result.TotalCount))
            .Append(", средний рейтинг ")
            .Append(AiFormat.Number(result.AverageRating))
            .Append("; 5★ ")
            .Append(AiFormat.Count(distribution.Five))
            .Append(", 4★ ")
            .Append(AiFormat.Count(distribution.Four))
            .Append(", 3★ ")
            .Append(AiFormat.Count(distribution.Three))
            .Append(", 2★ ")
            .Append(AiFormat.Count(distribution.Two))
            .Append(", 1★ ")
            .Append(AiFormat.Count(distribution.One))
            .Append("; позитивных ")
            .Append(AiFormat.Count(result.PositiveCount))
            .Append(", нейтральных ")
            .Append(AiFormat.Count(result.NeutralCount))
            .Append(", негативных ")
            .Append(AiFormat.Count(result.NegativeCount))
            .Append('.');

        AiTable? table = null;
        if (selected.Count > 0)
        {
            AiTableColumn[] columns =
            [
                new("marketplace", "МП", AiColumnFormat.Text),
                new("sku", "SKU", AiColumnFormat.Text),
                new("rating", "Оценка", AiColumnFormat.Count),
                new("snippet", "Фрагмент", AiColumnFormat.Text),
            ];
            var rows = selected
                .Select(sample => AiFormat.Row(
                    ("marketplace", AiFormat.MarketplaceShort(sample.Marketplace)),
                    ("sku", sample.VendorCode ?? "—"),
                    ("rating", sample.Rating.ToString(CultureInfo.InvariantCulture)),
                    ("snippet", sample.Snippet)))
                .ToList();
            table = new AiTable("Примеры отзывов", columns, rows);
        }

        return AiToolResult.Ok(
            builder.ToString(),
            new
            {
                from = result.From,
                to = result.To,
                marketplace = MarketplaceKey(result.Marketplace),
                totalCount = result.TotalCount,
                averageRating = result.AverageRating,
                distribution = result.Distribution,
                positiveCount = result.PositiveCount,
                neutralCount = result.NeutralCount,
                negativeCount = result.NegativeCount,
                samples = selected
                    .Select(sample => new
                    {
                        reviewId = sample.ReviewId,
                        marketplace = MarketplaceKey(sample.Marketplace),
                        vendorCode = sample.VendorCode,
                        rating = sample.Rating,
                        snippet = sample.Snippet,
                    })
                    .ToList(),
            },
            table);
    }

    private async Task<AiToolResult> GetFunnelAsync(
        AiToolArguments arguments,
        CancellationToken cancellationToken)
    {
        var (from, to) = ResolvePeriod(arguments);
        var marketplace = ResolveMarketplace(arguments);
        var category = arguments.GetString("category", ReportJob.MaxCategoryLength);
        var sku = arguments.GetString("sku", ReportJob.MaxSkuLength);
        var limit = ResolveLimit(arguments, 10);
        var result = await funnelMetricsService.GetAsync(
            new FunnelQuery(from, to, marketplace, category, sku),
            cancellationToken);
        var current = result.Current;
        var hasData = current.Views > 0
            || current.AddToCart > 0
            || current.Orders > 0
            || current.Buyouts > 0
            || result.BySku.Count > 0;
        if (!hasData)
        {
            return AiToolResult.Unavailable(
                $"Данных по воронке продаж за {AiFormat.Period(from, to)} ({AiFormat.MarketplaceLabel(marketplace)}) нет.",
                new
                {
                    from,
                    to,
                    marketplace = MarketplaceKey(marketplace),
                    category,
                    sku,
                });
        }

        var previous = result.Previous;
        var builder = new StringBuilder();
        builder.Append("Воронка за ")
            .Append(AiFormat.Period(from, to))
            .Append(" (")
            .Append(AiFormat.MarketplaceLabel(marketplace))
            .Append("): просмотры ")
            .Append(AiFormat.Count(current.Views))
            .Append(", корзина ")
            .Append(AiFormat.Count(current.AddToCart))
            .Append(" (")
            .Append(AiFormat.Percent(current.ViewToCartPercent))
            .Append("), заказы ")
            .Append(AiFormat.Count(current.Orders))
            .Append(" (")
            .Append(AiFormat.Percent(current.CartToOrderPercent))
            .Append("), выкупы ")
            .Append(AiFormat.Count(current.Buyouts))
            .Append(" (")
            .Append(AiFormat.Percent(current.OrderToBuyoutPercent))
            .Append("); сквозная конверсия ")
            .Append(AiFormat.Percent(current.OverallConversionPercent))
            .Append(". Предыдущий период: просмотры ")
            .Append(AiFormat.Count(previous.Views))
            .Append(", заказы ")
            .Append(AiFormat.Count(previous.Orders))
            .Append(", выкупы ")
            .Append(AiFormat.Count(previous.Buyouts))
            .Append(", сквозная ")
            .Append(AiFormat.Percent(previous.OverallConversionPercent))
            .Append('.');
        var rows = result.BySku.Take(limit).ToList();
        AiTable? table = null;
        if (rows.Count > 0)
        {
            AiTableColumn[] columns =
            [
                new("sku", "SKU", AiColumnFormat.Text),
                new("title", "Название", AiColumnFormat.Text),
                new("marketplace", "МП", AiColumnFormat.Text),
                new("views", "Просмотры", AiColumnFormat.Count),
                new("addToCart", "Корзина", AiColumnFormat.Count),
                new("orders", "Заказы", AiColumnFormat.Count),
                new("buyouts", "Выкупы", AiColumnFormat.Count),
                new("overallConversionPercent", "Сквозная конверсия", AiColumnFormat.Percent),
            ];
            var tableRows = rows
                .Select(row => AiFormat.Row(
                    ("sku", row.VendorCode ?? "—"),
                    ("title", row.Title ?? "—"),
                    ("marketplace", AiFormat.MarketplaceShort(row.Marketplace)),
                    ("views", AiFormat.Count(row.Metrics.Views)),
                    ("addToCart", AiFormat.Count(row.Metrics.AddToCart)),
                    ("orders", AiFormat.Count(row.Metrics.Orders)),
                    ("buyouts", AiFormat.Count(row.Metrics.Buyouts)),
                    ("overallConversionPercent", AiFormat.Percent(row.Metrics.OverallConversionPercent))))
                .ToList();
            table = new AiTable(
                $"Воронка продаж за {AiFormat.Period(from, to)} ({AiFormat.MarketplaceLabel(marketplace)})",
                columns,
                tableRows);
        }

        return AiToolResult.Ok(
            builder.ToString(),
            new
            {
                from,
                to,
                marketplace = MarketplaceKey(marketplace),
                category,
                sku,
                current,
                previous,
                rows = rows
                    .Select(row => new
                    {
                        productId = row.ProductId,
                        marketplace = MarketplaceKey(row.Marketplace),
                        productExternalId = row.ProductExternalId,
                        vendorCode = row.VendorCode,
                        title = row.Title,
                        category = row.Category,
                        views = row.Metrics.Views,
                        addToCart = row.Metrics.AddToCart,
                        orders = row.Metrics.Orders,
                        buyouts = row.Metrics.Buyouts,
                        viewToCartPercent = row.Metrics.ViewToCartPercent,
                        cartToOrderPercent = row.Metrics.CartToOrderPercent,
                        orderToBuyoutPercent = row.Metrics.OrderToBuyoutPercent,
                        overallConversionPercent = row.Metrics.OverallConversionPercent,
                    })
                    .ToList(),
            },
            table);
    }

    private async Task<AiToolResult> GenerateReportAsync(
        AiToolArguments arguments,
        CancellationToken cancellationToken)
    {
        var rawType = arguments.GetString("type", 32);
        var type = string.IsNullOrWhiteSpace(rawType)
            ? ReportJob.SummaryType
            : rawType.Trim().ToLowerInvariant();
        if (!ReportJob.IsSupportedType(type))
        {
            return AiToolResult.Unavailable(
                $"Неизвестный тип отчёта. Доступны: {string.Join(", ", ReportJob.SupportedTypes)}.",
                new { type });
        }

        var (from, to) = ResolvePeriod(arguments);
        var marketplace = ResolveMarketplace(arguments);
        var key = string.Join(
            '|',
            type,
            MarketplaceKey(marketplace),
            from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            to.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        if (createdReports.TryGetValue(key, out var existing))
        {
            return BuildReportCreatedResult(existing, type, duplicate: true);
        }

        var result = await reportService.CreateAsync(
            new ReportCreateRequest(
                type,
                marketplace,
                from,
                to,
                context.UserId,
                context.NotifyChatId,
                AuditSource: "ai",
                WorkspaceId: context.WorkspaceId),
            cancellationToken);
        if (result.Status == ReportCreateStatus.Created && result.Job is not null)
        {
            createdReports[key] = result.Job;
            return BuildReportCreatedResult(result.Job, type, duplicate: false);
        }

        if (result.Status == ReportCreateStatus.QueueUnavailable)
        {
            return AiToolResult.Unavailable(
                "Не удалось создать отчёт: очередь отчётов переполнена. Попробуйте позже.",
                new
                {
                    type,
                    from,
                    to,
                    marketplace = MarketplaceKey(marketplace),
                    status = "queue_unavailable",
                });
        }

        return AiToolResult.Unavailable(
            "Не удалось создать отчёт: проверьте тип, период и фильтры.",
            new
            {
                type,
                from,
                to,
                marketplace = MarketplaceKey(marketplace),
                status = result.Status.ToString().ToLowerInvariant(),
            });
    }

    private AiToolResult BuildReportCreatedResult(ReportJob job, string type, bool duplicate)
    {
        var typeLabel = ReportTypeLabel(type);
        var period = AiFormat.Period(job.PeriodFrom, job.PeriodTo);
        var status = ReportStatusLabel(job.Status);
        var delivery = context.NotifyChatId is not null
            ? "Файл придёт в этот чат после формирования."
            : "Скачать можно в разделе «Отчёты» после формирования.";
        var summary = duplicate
            ? $"Отчёт «{typeLabel}» за {period} уже создан в этом вопросе (ID {job.Id})."
            : $"Отчёт «{typeLabel}» за {period} создан (ID {job.Id}). {delivery}";
        AiTableColumn[] columns =
        [
            new("type", "Тип", AiColumnFormat.Text),
            new("period", "Период", AiColumnFormat.Text),
            new("id", "ID", AiColumnFormat.Text),
            new("status", "Статус", AiColumnFormat.Text),
        ];
        IReadOnlyDictionary<string, string>[] rows =
        [
            AiFormat.Row(
                ("type", typeLabel),
                ("period", period),
                ("id", job.Id.ToString()),
                ("status", status)),
        ];
        var table = new AiTable("Созданный отчёт", columns, rows);
        return AiToolResult.Ok(
            summary,
            new
            {
                reportId = job.Id,
                type,
                status = job.Status.ToString().ToLowerInvariant(),
                from = job.PeriodFrom,
                to = job.PeriodTo,
                marketplace = MarketplaceKey(job.Marketplace),
                duplicate,
            },
            table);
    }

    private sealed record AdRow(
        string Key,
        string Name,
        Marketplace Marketplace,
        int Impressions,
        int Clicks,
        decimal Spend,
        decimal AttributedRevenue,
        int Orders,
        decimal? CtrPercent,
        decimal? Cpc,
        decimal? DrrPercent,
        decimal? Roas);

    private sealed record ContributorPayload(
        Guid? ProductId,
        string Key,
        string Label,
        string? Marketplace,
        string? Category,
        decimal GmvBoughtCurrent,
        decimal GmvBoughtPrevious,
        decimal GmvBoughtDelta,
        decimal GrossProfitCurrent,
        decimal GrossProfitPrevious,
        decimal GrossProfitDelta);
}
