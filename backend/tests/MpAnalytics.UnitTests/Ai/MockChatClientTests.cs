using Microsoft.Extensions.AI;
using MpAnalytics.Ai;
using MpAnalytics.Ai.Tools;

namespace MpAnalytics.UnitTests.Ai;

public sealed class MockChatClientTests
{
    private static readonly string[] AllTools =
    [
        AiToolNames.GetKpi,
        AiToolNames.GetSalesBySku,
        AiToolNames.GetStockHealth,
        AiToolNames.GetAdsEfficiency,
        AiToolNames.ExplainVariance,
        AiToolNames.GetReviewsSummary,
        AiToolNames.GetFunnel,
        AiToolNames.GenerateReport,
    ];

    [Theory]
    [InlineData("Почему упала выручка за 30 дней по WB?", "explain_variance")]
    [InlineData("Топ-10 SKU по прибыли Ozon", "get_sales_by_sku")]
    [InlineData("Что с OOS и остатками?", "get_stock_health")]
    [InlineData("Оцени рекламу за неделю", "get_ads_efficiency")]
    [InlineData("Что пишут в отзывах?", "get_reviews_summary")]
    [InlineData("Покажи воронку продаж", "get_funnel")]
    [InlineData("Какой у меня GMV?", "get_kpi")]
    [InlineData("Сформируй отчёт по остаткам", "generate_report")]
    public async Task GetResponseAsync_SelectsToolByQuestionKeywords(
        string question,
        string expectedTool)
    {
        var client = new MockChatClient();
        var options = BuildOptions(AllTools);
        var messages = new[]
        {
            new ChatMessage(ChatRole.System, "system"),
            new ChatMessage(ChatRole.User, question),
        };

        var response = await client.GetResponseAsync(messages, options, CancellationToken.None);

        var call = Assert.Single(
            response.Messages.SelectMany(message => message.Contents).OfType<FunctionCallContent>());
        Assert.Equal(expectedTool, call.Name);
        Assert.Equal("mock-call-1", call.CallId);
        Assert.Equal(120, response.Usage?.InputTokenCount);
        Assert.Equal(30, response.Usage?.OutputTokenCount);
        Assert.Equal(150, response.Usage?.TotalTokenCount);
    }

    [Fact]
    public async Task GetResponseAsync_BuildsArgumentsFromQuestion()
    {
        var client = new MockChatClient();
        var options = BuildOptions(AllTools);
        var messages = new[]
        {
            new ChatMessage(ChatRole.User, "Топ-10 SKU по прибыли Ozon за 30 дней"),
        };

        var response = await client.GetResponseAsync(messages, options, CancellationToken.None);

        var call = Assert.Single(
            response.Messages.SelectMany(message => message.Contents).OfType<FunctionCallContent>());
        Assert.NotNull(call.Arguments);
        Assert.Equal("get_sales_by_sku", call.Name);
        Assert.Equal(30, call.Arguments!["days"]);
        Assert.Equal("ozon", call.Arguments["marketplace"]);
        Assert.Equal(10, call.Arguments["limit"]);
        Assert.Equal("gross_profit", call.Arguments["sort_by"]);
    }

    [Fact]
    public async Task GetResponseAsync_GenerateReportArgumentsIncludeType()
    {
        var client = new MockChatClient();
        var options = BuildOptions(AllTools);
        var messages = new[]
        {
            new ChatMessage(ChatRole.User, "Сформируй отчет по рекламе за 14 дней"),
        };

        var response = await client.GetResponseAsync(messages, options, CancellationToken.None);

        var call = Assert.Single(
            response.Messages.SelectMany(message => message.Contents).OfType<FunctionCallContent>());
        Assert.Equal("generate_report", call.Name);
        Assert.Equal("ads", call.Arguments!["type"]);
        Assert.Equal(14, call.Arguments["days"]);
    }

    [Theory]
    [InlineData("Сформируй отчёт по воронке продаж", "funnel")]
    [InlineData("Сформируй отчёт по отзывам", "reviews")]
    [InlineData("Сформируй отчёт по поисковым запросам", "search")]
    [InlineData("Сформируй отчёт по финансам", "finance")]
    [InlineData("Сформируй отчёт по поставкам", "supplies")]
    [InlineData("Сформируй отчёт по ценам конкурентов", "prices")]
    public async Task GetResponseAsync_GenerateReportArgumentsDetectSprint7Types(
        string question,
        string expectedType)
    {
        var client = new MockChatClient();

        var response = await client.GetResponseAsync(
            [new ChatMessage(ChatRole.User, question)],
            BuildOptions(AllTools),
            CancellationToken.None);

        var call = Assert.Single(
            response.Messages.SelectMany(message => message.Contents).OfType<FunctionCallContent>());
        Assert.Equal("generate_report", call.Name);
        Assert.Equal(expectedType, call.Arguments!["type"]);
    }

    [Fact]
    public async Task GetResponseAsync_AfterToolResult_ReturnsDeterministicSummary()
    {
        var client = new MockChatClient();
        var resultJson = """{"available":true,"summary":"GMV выкупленный 1 500,00 ₽"}""";
        var messages = new[]
        {
            new ChatMessage(ChatRole.User, "Какой GMV?"),
            new ChatMessage(
                ChatRole.Tool,
                [new FunctionResultContent("mock-call-1", resultJson)]),
        };

        var response = await client.GetResponseAsync(messages, BuildOptions(AllTools), CancellationToken.None);

        Assert.Equal("GMV выкупленный 1 500,00 ₽", response.Text);
        Assert.Equal(80, response.Usage?.InputTokenCount);
        Assert.Equal(100, response.Usage?.TotalTokenCount);
    }

    [Fact]
    public async Task GetResponseAsync_JsonFacts_ReturnsSummaryForWeeklyInsights()
    {
        var client = new MockChatClient();
        var messages = new[]
        {
            new ChatMessage(ChatRole.System, "system"),
            new ChatMessage(ChatRole.User, """{"period":{"from":"2026-12-04"},"summary":"Инсайт недели"}"""),
        };

        var response = await client.GetResponseAsync(messages, options: null, CancellationToken.None);

        Assert.Equal("Инсайт недели", response.Text);
        Assert.Equal(80, response.Usage?.InputTokenCount);
    }

    [Fact]
    public async Task GetResponseAsync_InvalidJsonOrMissingTools_ReturnsSafeText()
    {
        var client = new MockChatClient();

        var invalidJson = await client.GetResponseAsync(
            [new ChatMessage(ChatRole.User, "{not-json")],
            options: null,
            CancellationToken.None);
        var noTools = await client.GetResponseAsync(
            [new ChatMessage(ChatRole.User, "Какой GMV?")],
            new ChatOptions(),
            CancellationToken.None);

        Assert.Equal("Инсайт сформирован по детерминированным данным.", invalidJson.Text);
        Assert.Equal(
            "Я могу отвечать на вопросы по данным сводки, стоков, рекламы и отзывов.",
            noTools.Text);
    }

    [Fact]
    public async Task GetResponseAsync_ToolResultWithoutSummary_ReturnsGenericText()
    {
        var client = new MockChatClient();
        var messages = new[]
        {
            new ChatMessage(
                ChatRole.Tool,
                [new FunctionResultContent("call", """{"available":false,"summary":""}""")]),
        };

        var response = await client.GetResponseAsync(messages, BuildOptions(AllTools), CancellationToken.None);

        Assert.Equal("Готово. Данные рассчитаны детерминированным слоем.", response.Text);
    }

    [Fact]
    public void GetStreamingResponseAsync_IsNotSupported()
    {
        var client = new MockChatClient();

        Assert.Throws<NotSupportedException>(() =>
        {
            _ = client.GetStreamingResponseAsync([], options: null, CancellationToken.None);
        });
        Assert.Same(client, client.GetService(typeof(IChatClient)));
        client.Dispose();
    }

    private static ChatOptions BuildOptions(IEnumerable<string> names)
        => new()
        {
            Tools = names
                .Select(name => (AITool)new AiTool(
                    name,
                    "description",
                    """{"type":"object"}""",
                    (_, _) => Task.FromResult(AiToolResult.Ok("ok", null))))
                .ToList(),
        };
}
