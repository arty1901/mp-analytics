using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MpAnalytics.Ai;
using MpAnalytics.Ai.Tools;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Ai;
using MpAnalytics.Core.Analytics;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Core.Reports;
using MpAnalytics.UnitTests.Reports;

namespace MpAnalytics.UnitTests.Ai;

internal static class AiTestData
{
    public static readonly Guid WorkspaceId = Guid.Parse("00000000-0000-0000-0000-000000000777");
    public static readonly Guid UserId = Guid.Parse("00000000-0000-0000-0000-000000000123");
    public static readonly DateTimeOffset Now = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);
    public static readonly DateOnly From = new(2026, 12, 4);
    public static readonly DateOnly To = new(2026, 12, 10);
    public static readonly DateOnly PreviousFrom = new(2026, 11, 27);
    public static readonly DateOnly PreviousTo = new(2026, 12, 3);
    public static readonly Guid ProductA = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    public static readonly Guid ProductB = Guid.Parse("00000000-0000-0000-0000-0000000000b2");
}

internal sealed class AiTestHarness
{
    public AiTestHarness(
        IReviewInsightsRepository? reviewRepository = null,
        AiOptions? options = null)
    {
        Time = new FixedTimeProvider(AiTestData.Now);
        Options = options ?? new AiOptions
        {
            Enabled = true,
            Mode = AiOptions.MockMode,
        };
        MetricsRepository = new FakeMetricsRepository { Facts = BuildMetricsFacts() };
        StocksRepository = new FakeStocksRepository { Facts = BuildStocksFacts() };
        AdsRepository = new FakeAdsRepository { Facts = BuildAdsFacts() };
        FunnelRepository = new FakeFunnelRepository { Facts = BuildFunnelFacts() };
        ReviewRepository = reviewRepository ?? new MockReviewInsightsRepository(Time);
        Summary = new SummaryMetricsService(MetricsRepository);
        Stocks = new StocksMetricsService(StocksRepository);
        Ads = new AdsMetricsService(AdsRepository, MetricsRepository);
        Variance = new VarianceAnalysisService(MetricsRepository);
        Reviews = new ReviewInsightsService(ReviewRepository);
        Funnel = new FunnelMetricsService(FunnelRepository);
        Reports = new ReportService(
            ReportJobs,
            Storage,
            Enqueuer,
            new ReportOptions(),
            Time);
        Catalog = new AiToolCatalog(Summary, Stocks, Ads, Variance, Reviews, Funnel, Reports, Time);
    }

    public FixedTimeProvider Time { get; }

    public AiOptions Options { get; }

    public FakeMetricsRepository MetricsRepository { get; }

    public FakeStocksRepository StocksRepository { get; }

    public FakeAdsRepository AdsRepository { get; }

    public FakeFunnelRepository FunnelRepository { get; }

    public IReviewInsightsRepository ReviewRepository { get; }

    public FakeReportJobRepository ReportJobs { get; } = new();

    public FakeReportJobEnqueuer Enqueuer { get; } = new();

    public FakeFileStorage Storage { get; } = new();

    public FakeAiUsageRepository Usage { get; } = new();

    public FakeAiMessageRepository Messages { get; } = new();

    public AiAnswerCache Cache { get; } = new();

    public SummaryMetricsService Summary { get; }

    public StocksMetricsService Stocks { get; }

    public AdsMetricsService Ads { get; }

    public VarianceAnalysisService Variance { get; }

    public ReviewInsightsService Reviews { get; }

    public FunnelMetricsService Funnel { get; }

    public ReportService Reports { get; }

    public AiToolCatalog Catalog { get; }

    public AiToolSession CreateSession(
        Guid? userId = null,
        long? notifyChatId = null,
        DateOnly? from = null,
        DateOnly? to = null,
        Marketplace? marketplace = null)
        => Catalog.CreateSession(new AiSessionContext(
            AiTestData.WorkspaceId,
            userId ?? AiTestData.UserId,
            notifyChatId,
            from ?? AiTestData.From,
            to ?? AiTestData.To,
            marketplace));

    public static AiAskCommand Command(
        string question,
        string? context = null,
        Marketplace? marketplace = null,
        DateOnly? from = null,
        DateOnly? to = null,
        long? notifyChatId = null)
        => new(
            AiTestData.WorkspaceId,
            AiTestData.UserId,
            question,
            context,
            from ?? AiTestData.From,
            to ?? AiTestData.To,
            marketplace,
            notifyChatId);

    public AiAssistant CreateAssistant(
        IChatClient chatClient,
        ILogger<AiAssistant>? logger = null)
        => new(
            chatClient,
            Catalog,
            Cache,
            Usage,
            Messages,
            Variance,
            Ads,
            Stocks,
            Funnel,
            Reviews,
            Microsoft.Extensions.Options.Options.Create(Options),
            Time,
            logger ?? NullLogger<AiAssistant>.Instance);

    public async Task<SummaryMetricsResult> GetSummaryAsync(
        Marketplace? marketplace = null,
        DateOnly? from = null,
        DateOnly? to = null)
        => await Summary.GetSummaryAsync(
            new MetricsQuery(from ?? AiTestData.From, to ?? AiTestData.To, marketplace),
            CancellationToken.None);

    private static FunnelFacts BuildFunnelFacts()
        => new(
        [
            new FunnelFact(
                new DateOnly(2026, 12, 5),
                Marketplace.Wb,
                AiTestData.ProductA,
                "wb-ext-a",
                "WB-A",
                "Куртка зимняя",
                "Одежда",
                1000,
                200,
                50,
                40),
            new FunnelFact(
                new DateOnly(2026, 12, 6),
                Marketplace.Ozon,
                AiTestData.ProductB,
                "ozon-ext-b",
                "OZ-B",
                "Кружка керамическая",
                "Посуда",
                500,
                50,
                20,
                15),
            new FunnelFact(
                new DateOnly(2026, 11, 29),
                Marketplace.Wb,
                AiTestData.ProductA,
                "wb-ext-a",
                "WB-A",
                "Куртка зимняя",
                "Одежда",
                400,
                80,
                20,
                10),
        ]);

    private static MetricsFacts BuildMetricsFacts()
    {
        ProductFact[] products =
        [
            new(AiTestData.ProductA, Marketplace.Wb, "wb-ext-a", "WB-A", "Куртка зимняя", "Одежда"),
            new(AiTestData.ProductB, Marketplace.Ozon, "ozon-ext-b", "OZ-B", "Кружка керамическая", "Посуда"),
        ];
        OrderLineFact[] orders =
        [
            new(
                new DateTimeOffset(2026, 12, 5, 10, 0, 0, TimeSpan.Zero),
                1000m,
                1,
                false,
                "wb-1",
                Marketplace.Wb,
                AiTestData.ProductA,
                "WB-A"),
            new(
                new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero),
                800m,
                1,
                false,
                "wb-0",
                Marketplace.Wb,
                AiTestData.ProductA,
                "WB-A"),
            new(
                new DateTimeOffset(2026, 12, 6, 10, 0, 0, TimeSpan.Zero),
                500m,
                1,
                false,
                "oz-1",
                Marketplace.Ozon,
                AiTestData.ProductB,
                "OZ-B"),
            new(
                new DateTimeOffset(2026, 12, 1, 11, 0, 0, TimeSpan.Zero),
                600m,
                1,
                false,
                "oz-0",
                Marketplace.Ozon,
                AiTestData.ProductB,
                "OZ-B"),
        ];
        SaleLineFact[] sales =
        [
            new(
                new DateTimeOffset(2026, 12, 5, 11, 0, 0, TimeSpan.Zero),
                1000m,
                1,
                false,
                Marketplace.Wb,
                AiTestData.ProductA,
                "WB-A"),
            new(
                new DateTimeOffset(2026, 12, 1, 11, 0, 0, TimeSpan.Zero),
                800m,
                1,
                false,
                Marketplace.Wb,
                AiTestData.ProductA,
                "WB-A"),
            new(
                new DateTimeOffset(2026, 12, 6, 11, 0, 0, TimeSpan.Zero),
                500m,
                2,
                false,
                Marketplace.Ozon,
                AiTestData.ProductB,
                "OZ-B"),
            new(
                new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero),
                600m,
                2,
                false,
                Marketplace.Ozon,
                AiTestData.ProductB,
                "OZ-B"),
        ];
        CostFact[] costs =
        [
            new("WB-A", new DateOnly(2026, 11, 1), 400m, 0m, 0m),
            new("OZ-B", new DateOnly(2026, 11, 1), 50m, 0m, 0m),
        ];
        return new MetricsFacts(orders, sales, products, costs);
    }

    private static StocksFacts BuildStocksFacts()
    {
        StocksProductFact[] products =
        [
            new(AiTestData.ProductA, Marketplace.Wb, "WB-A", "Куртка зимняя", "Одежда"),
            new(AiTestData.ProductB, Marketplace.Ozon, "OZ-B", "Кружка керамическая", "Посуда"),
        ];
        StocksSaleFact[] sales =
        [
            new(
                new DateTimeOffset(2026, 12, 5, 11, 0, 0, TimeSpan.Zero),
                1000m,
                1,
                false,
                Marketplace.Wb,
                AiTestData.ProductA,
                "WB-A"),
            new(
                new DateTimeOffset(2026, 12, 6, 11, 0, 0, TimeSpan.Zero),
                500m,
                2,
                false,
                Marketplace.Ozon,
                AiTestData.ProductB,
                "OZ-B"),
        ];
        CostFact[] costs =
        [
            new("WB-A", new DateOnly(2026, 11, 1), 400m, 0m, 0m),
            new("OZ-B", new DateOnly(2026, 11, 1), 50m, 0m, 0m),
        ];
        var daily = new List<StockDayFact>();
        for (var day = AiTestData.From; day <= AiTestData.To; day = day.AddDays(1))
        {
            var capturedAt = new DateTimeOffset(day.ToDateTime(new TimeOnly(9, 0)), TimeSpan.Zero);
            daily.Add(new StockDayFact(AiTestData.ProductA, "Коледино", day, 12, capturedAt));
            daily.Add(new StockDayFact(AiTestData.ProductB, "Хоругвино", day, 0, capturedAt));
        }

        StockLatestFact[] latest =
        [
            new(
                AiTestData.ProductA,
                "Коледино",
                12,
                new DateTimeOffset(2026, 12, 10, 8, 0, 0, TimeSpan.Zero)),
            new(
                AiTestData.ProductB,
                "Хоругвино",
                0,
                new DateTimeOffset(2026, 12, 10, 8, 0, 0, TimeSpan.Zero)),
        ];
        return new StocksFacts(products, sales, costs, daily, latest);
    }

    private static AdsFacts BuildAdsFacts()
    {
        AdStatFact[] rows =
        [
            new(
                new DateOnly(2026, 12, 5),
                Marketplace.Wb,
                "cmp-1",
                "Кампания WB",
                AiTestData.ProductA,
                "WB-A",
                "Куртка зимняя",
                "Одежда",
                1000,
                50,
                300m,
                900m,
                2),
            new(
                new DateOnly(2026, 12, 1),
                Marketplace.Wb,
                "cmp-1",
                "Кампания WB",
                AiTestData.ProductA,
                "WB-A",
                "Куртка зимняя",
                "Одежда",
                800,
                30,
                200m,
                600m,
                1),
            new(
                new DateOnly(2026, 12, 6),
                Marketplace.Ozon,
                "cmp-2",
                "Кампания Ozon",
                AiTestData.ProductB,
                "OZ-B",
                "Кружка керамическая",
                "Посуда",
                500,
                10,
                100m,
                200m,
                1),
        ];
        return new AdsFacts(rows);
    }
}

internal sealed class FakeAiUsageRepository : IAiUsageRepository
{
    public int QuestionCount { get; private set; }

    public int ConsumeCalls { get; private set; }

    public Guid? LastWorkspaceId { get; private set; }

    public Guid? LastUserId { get; private set; }

    public DateOnly? LastDay { get; private set; }

    public List<(Guid WorkspaceId, Guid UserId, DateOnly Day, long PromptTokens, long CompletionTokens)> TokenAdds { get; } = [];

    public bool FailTokenAdds { get; set; }

    public Task<AiUsageConsumeResult> TryConsumeQuestionAsync(
        Guid workspaceId,
        Guid userId,
        DateOnly day,
        int dailyLimit,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ConsumeCalls++;
        LastWorkspaceId = workspaceId;
        LastUserId = userId;
        LastDay = day;
        if (QuestionCount >= dailyLimit)
        {
            return Task.FromResult(new AiUsageConsumeResult(false, dailyLimit, dailyLimit));
        }

        QuestionCount++;
        return Task.FromResult(new AiUsageConsumeResult(true, QuestionCount, dailyLimit));
    }

    public Task AddTokensAsync(
        Guid workspaceId,
        Guid userId,
        DateOnly day,
        long promptTokens,
        long completionTokens,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (FailTokenAdds)
        {
            throw new InvalidOperationException("token increment failed");
        }

        TokenAdds.Add((workspaceId, userId, day, promptTokens, completionTokens));
        return Task.CompletedTask;
    }
}

internal sealed class FakeAiMessageRepository : IAiMessageRepository
{
    public List<AiMessage> Messages { get; } = [];

    public bool Fail { get; set; }

    public Task AddAsync(AiMessage message, CancellationToken cancellationToken)
    {
        if (Fail)
        {
            throw new InvalidOperationException("journal write failed");
        }

        Messages.Add(message);
        return Task.CompletedTask;
    }
}

internal sealed class ScriptedChatClient : IChatClient
{
    private readonly Queue<Func<CancellationToken, Task<ChatResponse>>> script = new();

    public ScriptedChatClient(params ChatResponse[] responses)
    {
        foreach (var response in responses)
        {
            script.Enqueue(_ => Task.FromResult(response));
        }
    }

    public List<IReadOnlyList<ChatMessage>> Requests { get; } = [];

    public List<ChatOptions?> RequestOptions { get; } = [];

    public int Calls => Requests.Count;

    public ScriptedChatClient EnqueueFailure(Exception exception)
    {
        script.Enqueue(_ => Task.FromException<ChatResponse>(exception));
        return this;
    }

    public ScriptedChatClient EnqueueAsync(Func<CancellationToken, Task<ChatResponse>> action)
    {
        script.Enqueue(action);
        return this;
    }

    public async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(messages);
        cancellationToken.ThrowIfCancellationRequested();
        Requests.Add(messages.ToList());
        RequestOptions.Add(options);
        if (script.Count == 0)
        {
            throw new InvalidOperationException("No scripted AI response was configured.");
        }

        var next = script.Dequeue();
        return await next(cancellationToken);
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options,
        CancellationToken cancellationToken)
        => throw new NotSupportedException();

    public object? GetService(Type serviceType, object? serviceKey = null)
        => serviceType.IsInstanceOfType(this) ? this : null;

    public void Dispose()
    {
    }
}

internal static class ChatResponses
{
    public static ChatResponse ToolCall(
        string name,
        IReadOnlyDictionary<string, object?>? arguments = null,
        int promptTokens = 100,
        int completionTokens = 20,
        string callId = "call-1")
    {
        var payload = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (arguments is not null)
        {
            foreach (var pair in arguments)
            {
                payload[pair.Key] = pair.Value;
            }
        }

        var call = new FunctionCallContent(callId, name, payload);
        var message = new ChatMessage(ChatRole.Assistant, [call]);
        return new ChatResponse(message)
        {
            Usage = CreateUsage(promptTokens, completionTokens),
        };
    }

    public static ChatResponse Text(
        string text,
        int promptTokens = 80,
        int completionTokens = 20)
        => new(new ChatMessage(ChatRole.Assistant, text))
        {
            Usage = CreateUsage(promptTokens, completionTokens),
        };

    private static UsageDetails CreateUsage(int promptTokens, int completionTokens)
        => new()
        {
            InputTokenCount = promptTokens,
            OutputTokenCount = completionTokens,
            TotalTokenCount = promptTokens + completionTokens,
        };
}

internal sealed class RecordingLogger<T> : ILogger<T>
{
    public List<string> Messages { get; } = [];

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull
        => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        Messages.Add($"{eventId.Id}:{formatter(state, exception)}");
    }
}
