using System.Text.Json;
using MpAnalytics.Ai.Tools;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Ai;
using MpAnalytics.Core.Analytics;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Core.Reports;

namespace MpAnalytics.UnitTests.Ai;

public sealed class AiToolSessionTests
{
    [Fact]
    public void Tools_ExposeEightExpectedNamesAndValidSchemas()
    {
        var session = new AiTestHarness().CreateSession();

        Assert.Equal(AiToolNames.All, session.Tools.Select(tool => tool.Name).ToArray());
        Assert.Equal(8, session.Tools.Count);
        foreach (var tool in session.Tools)
        {
            Assert.False(string.IsNullOrWhiteSpace(tool.Description));
            using var schema = JsonDocument.Parse(tool.JsonSchema.GetRawText());
            Assert.Equal("object", schema.RootElement.GetProperty("type").GetString());
            Assert.True(schema.RootElement.TryGetProperty("properties", out _));
        }
    }

    [Fact]
    public async Task ExecuteAsync_UnknownTool_ReturnsUnavailable()
    {
        var session = new AiTestHarness().CreateSession();

        var result = await session.ExecuteAsync("unknown_tool", arguments: null, CancellationToken.None);

        Assert.False(result.Available);
        Assert.Contains("недоступен", result.Summary, StringComparison.Ordinal);
        Assert.Null(result.Table);
    }

    [Fact]
    public async Task GetKpi_ReturnsSummaryTableAndCompactData()
    {
        var session = new AiTestHarness().CreateSession();

        var result = await session.ExecuteAsync(
            AiToolNames.GetKpi,
            Args(("marketplace", "ozon")),
            CancellationToken.None);

        Assert.True(result.Available);
        Assert.Contains("Сводка за 04.12.2026 – 10.12.2026 (Ozon)", result.Summary, StringComparison.Ordinal);
        Assert.Contains("GMV выкупленный 500,00 ₽", result.Summary, StringComparison.Ordinal);
        Assert.NotNull(result.Table);
        Assert.Equal(10, result.Table!.Rows.Count);
        var gmvRow = Assert.Single(
            result.Table.Rows,
            row => row["metric"] == "GMV выкупленный");
        Assert.Equal("500,00 ₽", gmvRow["current"]);
        Assert.Equal("600,00 ₽", gmvRow["previous"]);

        using var payload = JsonDocument.Parse(result.ToJson());
        Assert.True(payload.RootElement.GetProperty("available").GetBoolean());
        Assert.True(payload.RootElement.GetProperty("untrusted").GetBoolean());
        Assert.Equal("ozon", payload.RootElement.GetProperty("data").GetProperty("marketplace").GetString());
        Assert.Equal(
            500m,
            payload.RootElement.GetProperty("data").GetProperty("current").GetProperty("gmvBought").GetDecimal());
        Assert.Equal(
            "text",
            payload.RootElement.GetProperty("table").GetProperty("columns")[0].GetProperty("format").GetString());
    }

    [Fact]
    public async Task GetKpi_DaysAndJsonElementArguments_UseTodayMoscowAnchor()
    {
        var session = new AiTestHarness().CreateSession();
        using var document = JsonDocument.Parse("""{"days":"1","marketplace":"ozon"}""");
        var arguments = document.RootElement
            .EnumerateObject()
            .ToDictionary(
                property => property.Name,
                property => (object?)property.Value,
                StringComparer.Ordinal);

        var result = await session.ExecuteAsync(AiToolNames.GetKpi, arguments, CancellationToken.None);

        Assert.True(result.Available);
        Assert.Contains("10.12.2026 – 10.12.2026", result.Summary, StringComparison.Ordinal);
        using var payload = JsonDocument.Parse(result.ToJson());
        Assert.Equal("2026-12-10", payload.RootElement.GetProperty("data").GetProperty("from").GetString());
        Assert.Equal("2026-12-10", payload.RootElement.GetProperty("data").GetProperty("to").GetString());
        Assert.Equal(
            0m,
            payload.RootElement.GetProperty("data").GetProperty("current").GetProperty("gmvBought").GetDecimal());
    }

    [Fact]
    public async Task GetSalesBySku_FiltersByCategoryAndSku()
    {
        var session = new AiTestHarness().CreateSession();

        var byCategory = await session.ExecuteAsync(
            AiToolNames.GetSalesBySku,
            Args(("category", "одежда")),
            CancellationToken.None);
        var bySku = await session.ExecuteAsync(
            AiToolNames.GetSalesBySku,
            Args(("sku", "кружк")),
            CancellationToken.None);

        Assert.True(byCategory.Available);
        var categoryRow = Assert.Single(byCategory.Table!.Rows);
        Assert.Equal("WB-A", categoryRow["sku"]);
        Assert.Equal("1 000,00 ₽", categoryRow["gmvBought"]);
        Assert.Equal("600,00 ₽", categoryRow["grossProfit"]);

        Assert.True(bySku.Available);
        var skuRow = Assert.Single(bySku.Table!.Rows);
        Assert.Equal("OZ-B", skuRow["sku"]);
        Assert.Equal("500,00 ₽", skuRow["gmvBought"]);
        Assert.Equal("2", skuRow["unitsBought"]);
        Assert.Contains("OZ-B — Кружка керамическая", bySku.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSalesBySku_SortsAndLimits()
    {
        var session = new AiTestHarness().CreateSession();

        var byUnits = await session.ExecuteAsync(
            AiToolNames.GetSalesBySku,
            Args(("sort_by", "units_bought"), ("limit", 1)),
            CancellationToken.None);
        var byProfit = await session.ExecuteAsync(
            AiToolNames.GetSalesBySku,
            Args(("sort_by", "gross_profit"), ("limit", "1")),
            CancellationToken.None);

        Assert.Equal("OZ-B", Assert.Single(byUnits.Table!.Rows)["sku"]);
        Assert.Equal("WB-A", Assert.Single(byProfit.Table!.Rows)["sku"]);
        Assert.Contains("по валовой прибыли", byProfit.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSalesBySku_NoMatches_ReturnsUnavailable()
    {
        var session = new AiTestHarness().CreateSession();

        var result = await session.ExecuteAsync(
            AiToolNames.GetSalesBySku,
            Args(("category", "Несуществующая")),
            CancellationToken.None);

        Assert.False(result.Available);
        Assert.Null(result.Table);
        Assert.Contains("не найдено продаж", result.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetStockHealth_ReturnsRiskRowsFiltersAndHonestUnavailable()
    {
        var harness = new AiTestHarness();
        var session = harness.CreateSession();

        var result = await session.ExecuteAsync(AiToolNames.GetStockHealth, Args(), CancellationToken.None);
        var filtered = await session.ExecuteAsync(
            AiToolNames.GetStockHealth,
            Args(("marketplace", "ozon"), ("limit", 1)),
            CancellationToken.None);

        Assert.True(result.Available);
        Assert.Contains("Остатки за 04.12.2026 – 10.12.2026", result.Summary, StringComparison.Ordinal);
        Assert.Contains("OOS-дней", result.Summary, StringComparison.Ordinal);
        Assert.Contains(result.Table!.Rows, row => row["sku"] == "OZ-B");
        Assert.Single(filtered.Table!.Rows);
        Assert.Equal("OZ-B", filtered.Table.Rows[0]["sku"]);
        Assert.Equal("0", filtered.Table.Rows[0]["currentStock"]);

        harness.StocksRepository.Facts = new StocksFacts([], [], [], [], []);
        var empty = await session.ExecuteAsync(AiToolNames.GetStockHealth, Args(), CancellationToken.None);
        Assert.False(empty.Available);
        Assert.Null(empty.Table);
        Assert.Contains("нет данных по остаткам", empty.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetAdsEfficiency_GroupsCampaignsOrSkusAndHandlesMissingData()
    {
        var harness = new AiTestHarness();
        var session = harness.CreateSession();

        var campaigns = await session.ExecuteAsync(
            AiToolNames.GetAdsEfficiency,
            Args(),
            CancellationToken.None);
        var skus = await session.ExecuteAsync(
            AiToolNames.GetAdsEfficiency,
            Args(("group_by", "sku"), ("marketplace", "wb")),
            CancellationToken.None);

        Assert.True(campaigns.Available);
        Assert.Equal(2, campaigns.Table!.Rows.Count);
        Assert.Equal("Кампания WB", campaigns.Table.Rows[0]["name"]);
        Assert.Contains("ДРР", campaigns.Summary, StringComparison.Ordinal);
        Assert.Contains("ROAS", campaigns.Summary, StringComparison.Ordinal);

        Assert.True(skus.Available);
        var skuRow = Assert.Single(skus.Table!.Rows);
        Assert.Equal("WB-A — Куртка зимняя", skuRow["name"]);
        Assert.Equal("300,00 ₽", skuRow["spend"]);

        harness.AdsRepository.Facts = new AdsFacts([]);
        var empty = await session.ExecuteAsync(AiToolNames.GetAdsEfficiency, Args(), CancellationToken.None);
        Assert.False(empty.Available);
        Assert.Contains("Данных по рекламе", empty.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExplainVariance_ReturnsDeterministicDecompositionWithAdsAndStocksFacts()
    {
        var session = new AiTestHarness().CreateSession();

        var result = await session.ExecuteAsync(AiToolNames.ExplainVariance, Args(), CancellationToken.None);

        Assert.True(result.Available);
        Assert.Contains("Изменение за 04.12.2026 – 10.12.2026 к 27.11.2026 – 03.12.2026", result.Summary, StringComparison.Ordinal);
        Assert.Contains("GMV выкупленный 1 500,00 ₽ (Δ +100,00 ₽)", result.Summary, StringComparison.Ordinal);
        Assert.Contains("валовая прибыль 1 000,00 ₽ (Δ +100,00 ₽)", result.Summary, StringComparison.Ordinal);
        Assert.Contains("Реклама: расход 400,00 ₽", result.Summary, StringComparison.Ordinal);
        Assert.Contains("Стоки: OOS-дней", result.Summary, StringComparison.Ordinal);
        Assert.Contains(result.Table!.Rows, row => row["driver"] == "SKU: WB-A");
        Assert.Contains(result.Table.Rows, row => row["driver"] == "Категория: Одежда");
        Assert.Contains(result.Table.Rows, row => row["driver"] == "МП: WB");
        Assert.Contains(result.Table.Rows, row => row["driver"] == "МП: Ozon");

        using var payload = JsonDocument.Parse(result.ToJson());
        var data = payload.RootElement.GetProperty("data");
        Assert.Equal(100m, data.GetProperty("delta").GetProperty("gmvBoughtDelta").GetDecimal());
        Assert.Equal(100m, data.GetProperty("delta").GetProperty("grossProfitDelta").GetDecimal());
        Assert.Equal(400m, data.GetProperty("ads").GetProperty("current").GetProperty("spend").GetDecimal());
        Assert.True(data.GetProperty("stocks").GetProperty("totalOosDays").GetInt32() > 0);
    }

    [Fact]
    public async Task ExplainVariance_NoSalesInEitherPeriod_ReturnsUnavailable()
    {
        var harness = new AiTestHarness();
        harness.MetricsRepository.Facts = new MetricsFacts([], [], [], []);
        var session = harness.CreateSession();

        var result = await session.ExecuteAsync(AiToolNames.ExplainVariance, Args(), CancellationToken.None);

        Assert.False(result.Available);
        Assert.Null(result.Table);
        Assert.Contains("Недостаточно данных", result.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetReviewsSummary_SanitizesSamplesAndReportsStats()
    {
        var harness = new AiTestHarness();
        var session = harness.CreateSession();

        var result = await session.ExecuteAsync(
            AiToolNames.GetReviewsSummary,
            Args(("days", 30), ("limit", 20)),
            CancellationToken.None);

        Assert.True(result.Available);
        Assert.Contains("всего 30", result.Summary, StringComparison.Ordinal);
        Assert.Contains("средний рейтинг", result.Summary, StringComparison.Ordinal);
        Assert.NotNull(result.Table);
        Assert.Equal(20, result.Table!.Rows.Count);
        var snippets = result.Table.Rows.Select(row => row["snippet"]).ToList();
        Assert.Contains(snippets, snippet => snippet.Contains("Поддержка", StringComparison.Ordinal));
        Assert.DoesNotContain(snippets, snippet => snippet.Contains('@'));
        Assert.DoesNotContain(snippets, snippet => snippet.Contains("http", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(snippets, snippet => snippet.Contains("example.test", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(snippets, snippet => snippet.Contains("999", StringComparison.Ordinal));
        Assert.DoesNotContain(snippets, snippet => snippet.Contains("000-00", StringComparison.Ordinal));

        using var payload = JsonDocument.Parse(result.ToJson());
        var samples = payload.RootElement.GetProperty("data").GetProperty("samples");
        Assert.Equal(20, samples.GetArrayLength());
        foreach (var sample in samples.EnumerateArray())
        {
            var snippet = sample.GetProperty("snippet").GetString() ?? string.Empty;
            Assert.DoesNotContain("@", snippet);
            Assert.DoesNotContain("http", snippet, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("example.test", snippet, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task MockReviewRepository_IsDeterministicAndContainsSyntheticContactsForSanitizer()
    {
        var repository = new MockReviewInsightsRepository(new FixedTimeProvider(AiTestData.Now));
        var query = new ReviewInsightsQuery(AiTestData.From, AiTestData.To, Marketplace: null);

        var items = await repository.GetAsync(query, CancellationToken.None);

        Assert.Equal(30, items.Count);
        Assert.Contains(items, item => item.Marketplace == Marketplace.Wb);
        Assert.Contains(items, item => item.Marketplace == Marketplace.Ozon);
        for (var rating = 1; rating <= 5; rating++)
        {
            Assert.Contains(items, item => item.Rating == rating);
        }

        Assert.Contains(items, item => item.Text!.Contains("seller@example.test", StringComparison.Ordinal));
        Assert.Contains(items, item => item.Text!.Contains("@demo_shop", StringComparison.Ordinal));
        Assert.Contains(items, item => item.Text!.Contains("https://example.test", StringComparison.Ordinal));
        Assert.Equal(
            items.Select(item => item.Id),
            (await repository.GetAsync(query, CancellationToken.None)).Select(item => item.Id));
    }

    [Fact]
    public async Task GetReviewsSummary_EmptyRepository_ReturnsUnavailable()
    {
        var harness = new AiTestHarness(new EmptyReviewInsightsRepository());
        var session = harness.CreateSession();

        var result = await session.ExecuteAsync(AiToolNames.GetReviewsSummary, Args(), CancellationToken.None);

        Assert.False(result.Available);
        Assert.Null(result.Table);
        Assert.Contains("Данных по отзывам", result.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetFunnel_ReturnsRealMetricsTableAndHonestUnavailable()
    {
        var harness = new AiTestHarness();
        var session = harness.CreateSession();

        var result = await session.ExecuteAsync(
            AiToolNames.GetFunnel,
            Args(("marketplace", "wb"), ("limit", 5)),
            CancellationToken.None);

        Assert.True(result.Available);
        Assert.Contains("Воронка за 04.12.2026 – 10.12.2026 (WB)", result.Summary, StringComparison.Ordinal);
        Assert.Contains("просмотры 1 000", result.Summary, StringComparison.Ordinal);
        Assert.Contains("сквозная конверсия 4,00%", result.Summary, StringComparison.Ordinal);
        var row = Assert.Single(result.Table!.Rows);
        Assert.Equal("WB-A", row["sku"]);
        Assert.Equal("1 000", row["views"]);
        Assert.Equal("40", row["buyouts"]);
        Assert.Equal("4,00%", row["overallConversionPercent"]);
        using var payload = JsonDocument.Parse(result.ToJson());
        var data = payload.RootElement.GetProperty("data");
        Assert.Equal("wb", data.GetProperty("marketplace").GetString());
        Assert.Equal(1000, data.GetProperty("current").GetProperty("views").GetInt32());
        Assert.Equal(400, data.GetProperty("previous").GetProperty("views").GetInt32());
        Assert.Equal("WB-A", data.GetProperty("rows")[0].GetProperty("vendorCode").GetString());

        harness.FunnelRepository.Facts = new FunnelFacts([]);
        var empty = await session.ExecuteAsync(
            AiToolNames.GetFunnel,
            Args(("days", 14), ("marketplace", "wb")),
            CancellationToken.None);
        Assert.False(empty.Available);
        Assert.Null(empty.Table);
        Assert.Contains("Данных по воронке продаж", empty.Summary, StringComparison.Ordinal);
        Assert.Contains("27.11.2026 – 10.12.2026", empty.Summary, StringComparison.Ordinal);
        using var emptyPayload = JsonDocument.Parse(empty.ToJson());
        Assert.Equal(
            "wb",
            emptyPayload.RootElement.GetProperty("data").GetProperty("marketplace").GetString());
    }

    [Fact]
    public async Task GenerateReport_CreatesOncePerQuestionAndDoesNotExposeChatId()
    {
        const long chatId = 987_654_321;
        var harness = new AiTestHarness();
        var session = harness.CreateSession(notifyChatId: chatId);

        var first = await session.ExecuteAsync(
            AiToolNames.GenerateReport,
            Args(("type", "stocks"), ("days", 7), ("marketplace", "ozon")),
            CancellationToken.None);
        var second = await session.ExecuteAsync(
            AiToolNames.GenerateReport,
            Args(("type", "stocks"), ("days", 7), ("marketplace", "ozon")),
            CancellationToken.None);

        Assert.True(first.Available);
        Assert.Contains("Отчёт «Остатки»", first.Summary, StringComparison.Ordinal);
        Assert.Contains("придёт в этот чат", first.Summary, StringComparison.Ordinal);
        Assert.Single(harness.ReportJobs.Jobs);
        Assert.Single(harness.Enqueuer.Enqueued);
        var job = harness.ReportJobs.Jobs[0];
        Assert.Equal(ReportJob.StocksType, job.Type);
        Assert.Equal(Marketplace.Ozon, job.Marketplace);
        Assert.Equal(AiTestData.From, job.PeriodFrom);
        Assert.Equal(AiTestData.To, job.PeriodTo);
        Assert.Equal(AiTestData.UserId, job.RequestedBy);
        Assert.Equal(chatId, job.NotifyChatId);
        Assert.Equal("Созданный отчёт", first.Table!.Title);

        Assert.True(second.Available);
        Assert.Contains("уже создан в этом вопросе", second.Summary, StringComparison.Ordinal);
        Assert.Single(harness.ReportJobs.Jobs);
        Assert.Single(harness.Enqueuer.Enqueued);
        Assert.DoesNotContain(chatId.ToString(System.Globalization.CultureInfo.InvariantCulture), first.ToJson(), StringComparison.Ordinal);
        Assert.DoesNotContain(chatId.ToString(System.Globalization.CultureInfo.InvariantCulture), second.ToJson(), StringComparison.Ordinal);

        using var firstPayload = JsonDocument.Parse(first.ToJson());
        using var secondPayload = JsonDocument.Parse(second.ToJson());
        Assert.Equal(
            job.Id.ToString(),
            firstPayload.RootElement.GetProperty("data").GetProperty("reportId").GetString());
        Assert.False(firstPayload.RootElement.GetProperty("data").GetProperty("duplicate").GetBoolean());
        Assert.True(secondPayload.RootElement.GetProperty("data").GetProperty("duplicate").GetBoolean());
    }

    [Fact]
    public async Task GenerateReport_WithoutChatIdMentionsReportsSection()
    {
        var harness = new AiTestHarness();
        var session = harness.CreateSession();

        var result = await session.ExecuteAsync(
            AiToolNames.GenerateReport,
            Args(("type", "summary")),
            CancellationToken.None);

        Assert.True(result.Available);
        Assert.Contains("разделе «Отчёты»", result.Summary, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ReportJob.FunnelType, "Воронка продаж")]
    [InlineData(ReportJob.ReviewsType, "Отзывы и вопросы")]
    [InlineData(ReportJob.SearchType, "Поисковые запросы")]
    [InlineData(ReportJob.FinanceType, "Финансы и unit-экономика")]
    [InlineData(ReportJob.SuppliesType, "Поставки и приёмка")]
    [InlineData(ReportJob.PricesType, "Цены и конкуренты")]
    public async Task GenerateReport_Sprint7Types_CreateJobsWithLabels(string type, string label)
    {
        var harness = new AiTestHarness();
        var session = harness.CreateSession();

        var result = await session.ExecuteAsync(
            AiToolNames.GenerateReport,
            Args(("type", type)),
            CancellationToken.None);

        Assert.True(result.Available);
        Assert.Contains($"Отчёт «{label}»", result.Summary, StringComparison.Ordinal);
        var job = Assert.Single(harness.ReportJobs.Jobs);
        Assert.Equal(type, job.Type);
        Assert.Contains(type, ReportJob.SupportedTypes);
    }

    [Fact]
    public async Task GenerateReport_InvalidTypeAndQueueUnavailable_ReturnUnavailable()
    {
        var harness = new AiTestHarness();
        var session = harness.CreateSession();

        var invalidType = await session.ExecuteAsync(
            AiToolNames.GenerateReport,
            Args(("type", "unknown")),
            CancellationToken.None);
        Assert.False(invalidType.Available);
        Assert.Empty(harness.ReportJobs.Jobs);

        harness.Enqueuer.Accept = false;
        var queueUnavailable = await session.ExecuteAsync(
            AiToolNames.GenerateReport,
            Args(("type", "summary")),
            CancellationToken.None);
        Assert.False(queueUnavailable.Available);
        Assert.Null(queueUnavailable.Table);
        Assert.Contains("очередь отчётов переполнена", queueUnavailable.Summary, StringComparison.Ordinal);
        Assert.Equal(ReportStatus.Failed, Assert.Single(harness.ReportJobs.Jobs).Status);
    }

    private static Dictionary<string, object?> Args(params (string Key, object? Value)[] values)
    {
        var arguments = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (key, value) in values)
        {
            arguments[key] = value;
        }

        return arguments;
    }
}
