using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Alerts;
using MpAnalytics.Core.Analytics;
using MpAnalytics.Core.Auth;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Core.Sync;
using MpAnalytics.Core.Workspaces;
using MpAnalytics.UnitTests.Bot;

namespace MpAnalytics.UnitTests.Alerts;

public sealed class AlertServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly CurrentDay = new(2026, 12, 22);
    private static readonly Guid ProductA = Guid.CreateVersion7();

    [Fact]
    public async Task CheckAsync_TriggersAllAlertTypesDeliversAndRespectsCooldown()
    {
        var harness = AlertHarness.Create(Now, ProductA);
        await harness.SeedAllTypesAsync();
        harness.Allowlist.ActiveRecipients.AddRange(
        [
            AllowedUser.Create("user1", 111, Now),
            AllowedUser.Create("user2", 222, Now),
        ]);

        var summary = await harness.Service.CheckAsync(CancellationToken.None);

        Assert.Equal(9, summary.RulesChecked);
        Assert.Equal(9, summary.Triggered);
        Assert.Equal(9, summary.Delivered);
        Assert.Equal(0, summary.Skipped);
        Assert.Equal(0, summary.Errors);
        Assert.Equal(9, summary.Events.Count);
        Assert.Equal(18, harness.Messenger.Messages.Count);
        Assert.All(summary.Events, alertEvent =>
        {
            Assert.NotNull(alertEvent.DeliveredAt);
            Assert.Null(alertEvent.DeliveryError);
            Assert.NotNull(alertEvent.RuleId);
            Assert.False(string.IsNullOrWhiteSpace(alertEvent.Title));
            Assert.False(string.IsNullOrWhiteSpace(alertEvent.Message));
        });
        Assert.Contains(summary.Events, item => item.Title.Contains("OOS", StringComparison.Ordinal));
        Assert.Contains(summary.Events, item => item.Title == "Падение продаж");
        Assert.Contains(summary.Events, item => item.Title == "Падение выручки");
        Assert.Contains(summary.Events, item => item.Title == "Высокий ДРР");
        Assert.Contains(summary.Events, item => item.Title == "Низкий рейтинг");
        Assert.Contains(summary.Events, item => item.Title == "Рост возвратов");
        Assert.Contains(summary.Events, item => item.Title == "Штрафы и удержания");
        Assert.Contains(summary.Events, item => item.Title == "Ошибка синхронизации");
        Assert.Contains(summary.Events, item => item.Title == "Цена ниже порога");
        Assert.Contains(summary.Events, item =>
            item.Type == AlertRuleTypes.PriceLow && item.TriggerValue == 450m);
        Assert.Contains(summary.Events, item =>
            item.Type == AlertRuleTypes.RatingLow && item.TriggerValue == 1.5m);
        Assert.Contains(summary.Events, item =>
            item.Type == AlertRuleTypes.Fine
            && item.TriggerValue == 200m
            && item.Severity == "critical");
        Assert.Contains(summary.Events, item =>
            item.Type == AlertRuleTypes.SyncFailure
            && item.Severity == "critical");
        Assert.All(
            summary.Events.Where(item => item.Type is not (AlertRuleTypes.Fine or AlertRuleTypes.SyncFailure)),
            item => Assert.Equal("warning", item.Severity));
        Assert.Equal(2, harness.SyncRuns.FailedCount);
        Assert.Equal(MoscowTime.DayStartUtc(new DateOnly(2026, 12, 21)), harness.SyncRuns.LastSince);

        var immediate = await harness.Service.CheckAsync(CancellationToken.None);
        Assert.Equal(0, immediate.Triggered);
        Assert.Equal(9, immediate.Skipped);
        Assert.Equal(18, harness.Messenger.Messages.Count);

        harness.Time.Now = Now.AddMinutes(61);
        var afterCooldown = await harness.Service.CheckAsync(CancellationToken.None);
        Assert.Equal(9, afterCooldown.Triggered);
        Assert.Equal(9, afterCooldown.Delivered);
        Assert.Equal(36, harness.Messenger.Messages.Count);
        Assert.Equal(18, harness.Repository.Events.Count);
    }

    [Fact]
    public async Task CheckAsync_NoRecipientsOrDeliveryFailuresMarksEventWithoutStopping()
    {
        var harness = AlertHarness.Create(Now, ProductA);
        var created = await harness.Service.CreateRuleAsync(
            new AlertRuleInput(
                AlertRuleTypes.Oos,
                "OOS",
                Marketplace.Wb,
                IsEnabled: true,
                Threshold: 2m,
                WindowDays: 7,
                CooldownMinutes: 0,
                ChatId: null),
            actorUserId: null,
            CancellationToken.None);

        var noRecipients = await harness.Service.CheckAsync(CancellationToken.None);

        Assert.Equal(AlertRuleSaveStatus.Created, created.Status);
        Assert.Equal(1, noRecipients.Triggered);
        Assert.Equal(0, noRecipients.Delivered);
        var eventWithoutRecipient = Assert.Single(noRecipients.Events);
        Assert.Null(eventWithoutRecipient.DeliveredAt);
        Assert.Equal("Нет получателей Telegram", eventWithoutRecipient.DeliveryError);
        Assert.Empty(harness.Messenger.Messages);

        harness.Allowlist.ActiveRecipients.AddRange(
        [
            AllowedUser.Create("user1", 111, Now),
            AllowedUser.Create("user2", 222, Now),
        ]);
        harness.Messenger.FailingChatIds.Add(111);
        var partial = await harness.Service.CheckAsync(CancellationToken.None);

        Assert.Equal(1, partial.Delivered);
        Assert.Equal(222, harness.Messenger.Messages[^1].ChatId);
        Assert.NotNull(partial.Events[0].DeliveredAt);

        harness.Messenger.FailingChatIds.Add(222);
        var failed = await harness.Service.CheckAsync(CancellationToken.None);
        Assert.Equal(0, failed.Delivered);
        Assert.Equal("Не удалось доставить в Telegram", failed.Events[0].DeliveryError);
    }

    [Fact]
    public async Task CheckAsync_WhenRuleEvaluationFails_CountsErrorAndContinues()
    {
        var harness = AlertHarness.Create(Now, ProductA);
        harness.SyncRuns.ThrowOnCount = true;
        var syncRule = await harness.Service.CreateRuleAsync(
            Input(type: AlertRuleTypes.SyncFailure, threshold: 2m),
            null,
            CancellationToken.None);
        var priceRule = await harness.Service.CreateRuleAsync(
            Input(type: AlertRuleTypes.PriceLow, threshold: 500m),
            null,
            CancellationToken.None);
        Assert.Equal(AlertRuleSaveStatus.Created, syncRule.Status);
        Assert.Equal(AlertRuleSaveStatus.Created, priceRule.Status);

        var summary = await harness.Service.CheckAsync(CancellationToken.None);

        Assert.Equal(2, summary.RulesChecked);
        Assert.Equal(1, summary.Errors);
        Assert.Equal(1, summary.Triggered);
        var alertEvent = Assert.Single(summary.Events);
        Assert.Equal(AlertRuleTypes.PriceLow, alertEvent.Type);
    }

    [Fact]
    public async Task CheckAsync_WhenSavingTriggerFails_DoesNotDeliverAlert()
    {
        var harness = AlertHarness.Create(Now, ProductA);
        harness.Allowlist.ActiveRecipients.Add(AllowedUser.Create("user1", 111, Now));
        var created = await harness.Service.CreateRuleAsync(
            Input(type: AlertRuleTypes.Oos, threshold: 2m, chatId: 111),
            null,
            CancellationToken.None);
        Assert.Equal(AlertRuleSaveStatus.Created, created.Status);
        harness.Repository.SaveException = new InvalidOperationException("save failed");

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Service.CheckAsync(CancellationToken.None));

        Assert.Empty(harness.Messenger.Messages);
        Assert.Null(Assert.Single(harness.Repository.Events).DeliveredAt);
    }

    [Fact]
    public async Task RuleCrud_ValidatesInputAndSupportsCreateUpdateDelete()
    {
        var harness = AlertHarness.Create(Now, ProductA);
        harness.Allowlist.ActiveRecipients.Add(AllowedUser.Create("recipient", 777, Now));
        var invalidType = await harness.Service.CreateRuleAsync(
            Input(type: "unknown"),
            null,
            CancellationToken.None);
        var invalidThreshold = await harness.Service.CreateRuleAsync(
            Input(type: AlertRuleTypes.Oos, threshold: 0m),
            null,
            CancellationToken.None);
        var invalidWindow = await harness.Service.CreateRuleAsync(
            Input(type: AlertRuleTypes.Oos, windowDays: 0),
            null,
            CancellationToken.None);
        var invalidCooldown = await harness.Service.CreateRuleAsync(
            Input(type: AlertRuleTypes.Oos, cooldownMinutes: AlertRule.MaxCooldownMinutes + 1),
            null,
            CancellationToken.None);
        var invalidChat = await harness.Service.CreateRuleAsync(
            Input(type: AlertRuleTypes.Oos, chatId: 0),
            null,
            CancellationToken.None);

        Assert.Equal(AlertRuleSaveStatus.Invalid, invalidType.Status);
        Assert.Equal(AlertRuleSaveStatus.Invalid, invalidThreshold.Status);
        Assert.Equal(AlertRuleSaveStatus.Invalid, invalidWindow.Status);
        Assert.Equal(AlertRuleSaveStatus.Invalid, invalidCooldown.Status);
        Assert.Equal(AlertRuleSaveStatus.Invalid, invalidChat.Status);
        Assert.Empty(harness.Repository.Rules);

        var created = await harness.Service.CreateRuleAsync(
            Input(type: AlertRuleTypes.SalesDrop, name: null, marketplace: Marketplace.Wb, threshold: 15m),
            Guid.CreateVersion7(),
            CancellationToken.None);
        Assert.Equal(AlertRuleSaveStatus.Created, created.Status);
        var rule = created.Rule!;
        Assert.Equal("Падение продаж", rule.Name);
        Assert.Equal(Marketplace.Wb, rule.Marketplace);
        Assert.Equal(15m, rule.Threshold);
        Assert.Equal(7, rule.WindowDays);
        Assert.Equal(60, rule.CooldownMinutes);
        Assert.NotNull(rule.CreatedBy);

        var updated = await harness.Service.UpdateRuleAsync(
            rule.Id,
            Input(
                type: AlertRuleTypes.SalesDrop,
                name: "  Мои продажи ",
                marketplace: Marketplace.Ozon,
                isEnabled: false,
                threshold: 25.5m,
                windowDays: 14,
                cooldownMinutes: 0,
                chatId: 777),
            CancellationToken.None);
        Assert.Equal(AlertRuleSaveStatus.Updated, updated.Status);
        Assert.Equal("Мои продажи", rule.Name);
        Assert.Equal(Marketplace.Ozon, rule.Marketplace);
        Assert.False(rule.IsEnabled);
        Assert.Equal(25.5m, rule.Threshold);
        Assert.Equal(14, rule.WindowDays);
        Assert.Equal(0, rule.CooldownMinutes);
        Assert.Equal(777, rule.ChatId);

        var updatedWithoutType = await harness.Service.UpdateRuleAsync(
            rule.Id,
            Input(type: null, name: "Продажи без типа", isEnabled: false, threshold: 30m),
            CancellationToken.None);
        Assert.Equal(AlertRuleSaveStatus.Updated, updatedWithoutType.Status);
        Assert.Equal(AlertRuleTypes.SalesDrop, rule.Type);
        Assert.Equal("Продажи без типа", rule.Name);
        Assert.Equal(30m, rule.Threshold);

        var updatedMissing = await harness.Service.UpdateRuleAsync(
            Guid.CreateVersion7(),
            Input(type: AlertRuleTypes.SalesDrop),
            CancellationToken.None);
        Assert.Equal(AlertRuleSaveStatus.NotFound, updatedMissing.Status);

        var disabledCheck = await harness.Service.CheckAsync(CancellationToken.None);
        Assert.Equal(1, disabledCheck.Skipped);
        Assert.Equal(0, disabledCheck.Triggered);

        var rules = await harness.Service.ListRulesAsync(CancellationToken.None);
        Assert.Single(rules);
        Assert.True(await harness.Service.DeleteRuleAsync(rule.Id, CancellationToken.None));
        Assert.False(await harness.Service.DeleteRuleAsync(rule.Id, CancellationToken.None));
        Assert.Empty(await harness.Service.ListRulesAsync(CancellationToken.None));
    }

    [Fact]
    public async Task RuleCrud_RejectsChatIdOutsideActiveAllowlist()
    {
        var harness = AlertHarness.Create(Now, ProductA);
        harness.Allowlist.ActiveRecipients.Add(AllowedUser.Create("inactive", 888, Now, isActive: false));

        var unknown = await harness.Service.CreateRuleAsync(
            Input(type: AlertRuleTypes.Oos, chatId: 999),
            null,
            CancellationToken.None);
        var inactive = await harness.Service.CreateRuleAsync(
            Input(type: AlertRuleTypes.Oos, chatId: 888),
            null,
            CancellationToken.None);
        var allowedHarness = AlertHarness.Create(Now, ProductA);
        var unknownUpdate = await allowedHarness.Service.CreateRuleAsync(
            Input(type: AlertRuleTypes.Oos, chatId: 999),
            null,
            CancellationToken.None);

        Assert.Equal(AlertRuleSaveStatus.Invalid, unknown.Status);
        Assert.Equal("Получатель не найден среди активных участников рабочего пространства", unknown.Error);
        Assert.Equal(AlertRuleSaveStatus.Invalid, inactive.Status);
        Assert.Equal(AlertRuleSaveStatus.Invalid, unknownUpdate.Status);
        Assert.Empty(harness.Repository.Rules);
        Assert.Empty(allowedHarness.Repository.Rules);
    }

    [Fact]
    public async Task UpdateRuleAsync_DifferentType_RejectsAndKeepsOriginalRule()
    {
        var harness = AlertHarness.Create(Now, ProductA);
        var created = await harness.Service.CreateRuleAsync(
            Input(type: AlertRuleTypes.SalesDrop, threshold: 15m),
            null,
            CancellationToken.None);
        var rule = created.Rule!;

        var updated = await harness.Service.UpdateRuleAsync(
            rule.Id,
            Input(type: AlertRuleTypes.Oos, threshold: 2m),
            CancellationToken.None);

        Assert.Equal(AlertRuleSaveStatus.Invalid, updated.Status);
        Assert.Equal(AlertRuleTypes.SalesDrop, rule.Type);
        Assert.Equal(15m, rule.Threshold);
    }

    [Fact]
    public async Task AlertCheckRunner_RejectsOverlappingRunUntilReleased()
    {
        var harness = AlertHarness.Create(Now, ProductA);
        using var gate = new AlertCheckGate();
        var runner = new AlertCheckRunner(harness.Service, gate, harness.Time);

        Assert.True(gate.TryEnter());
        var rejected = await runner.TryCheckAsync(CancellationToken.None);
        Assert.False(rejected.Started);
        Assert.Null(rejected.Summary);
        gate.Exit();

        var started = await runner.TryCheckAsync(CancellationToken.None);
        Assert.True(started.Started);
        Assert.NotNull(started.Summary);
        Assert.Equal(0, started.Summary!.RulesChecked);
        Assert.Equal(Now, started.CheckedAt);

        var again = await runner.TryCheckAsync(CancellationToken.None);
        Assert.True(again.Started);
    }

    private static AlertRuleInput Input(
        string? type = AlertRuleTypes.Oos,
        string? name = null,
        Marketplace? marketplace = null,
        bool isEnabled = true,
        decimal threshold = 2m,
        int windowDays = 7,
        int cooldownMinutes = 60,
        long? chatId = null)
        => new(type, name, marketplace, isEnabled, threshold, windowDays, cooldownMinutes, chatId);

    internal sealed class AlertHarness
    {
        private AlertHarness(DateTimeOffset now, Guid productId)
        {
            Time = new FixedTimeProvider(now);
            ProductId = productId;
            Metrics = new FakeMetricsRepository(BuildMetricsFacts(productId));
            Stocks = new FakeStocksRepository(BuildStocksFacts(productId));
            Ads = new FakeAdsRepository(BuildAdsFacts(productId));
            Reviews = new FakeReviewsRepository(BuildReviewsFacts(productId));
            Finance = new FakeFinanceRepository(BuildFinanceFacts(productId));
            Prices = new FakePricesRepository(BuildPricesFacts(productId));
            Summary = new SummaryMetricsService(Metrics);
            StocksService = new StocksMetricsService(Stocks);
            AdsService = new AdsMetricsService(Ads, Metrics);
            ReviewsService = new ReviewsMetricsService(Reviews);
            FinanceService = new FinanceMetricsService(Finance, Metrics, Ads);
            PricesService = new PricesMetricsService(Prices);
            SyncRuns = new FakeSyncRunRepository { FailedCount = 2 };
            WorkspaceContext = new WorkspaceContext();
            WorkspaceContext.EnterSystem(WorkspaceId);
            Service = new AlertService(
                Repository,
                Allowlist,
                Messenger,
                Summary,
                StocksService,
                AdsService,
                ReviewsService,
                FinanceService,
                PricesService,
                SyncRuns,
                WorkspaceContext,
                Time);
        }

        public static readonly Guid WorkspaceId = Guid.Parse("018f6b8e-2f5b-7c34-9c2e-2d3c4b5a6978");

        public Guid ProductId { get; }

        public WorkspaceContext WorkspaceContext { get; }

        public FixedTimeProvider Time { get; }

        public FakeAlertRepository Repository { get; } = new();

        public FakeAllowlistRepository Allowlist { get; } = new();

        public FakeTelegramMessenger Messenger { get; } = new();

        public AlertService Service { get; }

        public FakeMetricsRepository Metrics { get; }

        public FakeStocksRepository Stocks { get; }

        public FakeAdsRepository Ads { get; }

        public FakeReviewsRepository Reviews { get; }

        public FakeFinanceRepository Finance { get; }

        public FakePricesRepository Prices { get; }

        public SummaryMetricsService Summary { get; }

        public StocksMetricsService StocksService { get; }

        public AdsMetricsService AdsService { get; }

        public ReviewsMetricsService ReviewsService { get; }

        public FinanceMetricsService FinanceService { get; }

        public PricesMetricsService PricesService { get; }

        public FakeSyncRunRepository SyncRuns { get; }

        public static AlertHarness Create(DateTimeOffset now, Guid productId)
            => new(now, productId);

        public async Task SeedAllTypesAsync()
        {
            var inputs = new[]
            {
                new AlertRuleInput(AlertRuleTypes.Oos, null, null, true, 2m, 7, 60, null),
                new AlertRuleInput(AlertRuleTypes.SalesDrop, null, null, true, 20m, 7, 60, null),
                new AlertRuleInput(AlertRuleTypes.RevenueDrop, null, null, true, 20m, 7, 60, null),
                new AlertRuleInput(AlertRuleTypes.DrrHigh, null, null, true, 25m, 7, 60, null),
                new AlertRuleInput(AlertRuleTypes.RatingLow, null, null, true, 3.5m, 7, 60, null),
                new AlertRuleInput(AlertRuleTypes.ReturnsGrowth, null, null, true, 50m, 7, 60, null),
                new AlertRuleInput(AlertRuleTypes.Fine, null, null, true, 100m, 7, 60, null),
                new AlertRuleInput(AlertRuleTypes.SyncFailure, null, null, true, 2m, 7, 60, null),
                new AlertRuleInput(AlertRuleTypes.PriceLow, null, null, true, 500m, 7, 60, null),
            };
            foreach (var input in inputs)
            {
                var result = await Service.CreateRuleAsync(input, null, CancellationToken.None);
                Assert.Equal(AlertRuleSaveStatus.Created, result.Status);
            }
        }
    }

    private static MetricsFacts BuildMetricsFacts(Guid productId)
    {
        ProductFact[] products =
        [
            new(productId, Marketplace.Wb, "wb-1", "WB-A", "Куртка", "Одежда"),
        ];
        OrderLineFact[] orders =
        [
            new(Time(CurrentDay, 10), 500m, 1, false, "o1", Marketplace.Wb, productId, "WB-A"),
            new(Time(new DateOnly(2026, 12, 16), 10), 1000m, 1, false, "p1", Marketplace.Wb, productId, "WB-A"),
        ];
        SaleLineFact[] sales =
        [
            new(Time(CurrentDay, 10), 500m, 1, false, Marketplace.Wb, productId, "WB-A"),
            new(Time(new DateOnly(2026, 12, 23), 10), -200m, -1, true, Marketplace.Wb, productId, "WB-A"),
            new(Time(new DateOnly(2026, 12, 24), 10), -200m, -1, true, Marketplace.Wb, productId, "WB-A"),
            new(Time(new DateOnly(2026, 12, 16), 10), 1000m, 2, false, Marketplace.Wb, productId, "WB-A"),
            new(Time(new DateOnly(2026, 12, 17), 10), -100m, -1, true, Marketplace.Wb, productId, "WB-A"),
        ];
        CostFact[] costs =
        [
            new("WB-A", new DateOnly(2026, 11, 1), 400m, 0m, 0m),
        ];
        return new MetricsFacts(orders, sales, products, costs);
    }

    private static StocksFacts BuildStocksFacts(Guid productId)
    {
        var day22 = new DateOnly(2026, 12, 22);
        var day23 = new DateOnly(2026, 12, 23);
        var day24 = new DateOnly(2026, 12, 24);
        StockDayFact[] daily =
        [
            new(productId, "Коледино", day22, 0, Time(day22, 10)),
            new(productId, "Коледино", day23, 0, Time(day23, 10)),
            new(productId, "Коледино", day24, 0, Time(day24, 10)),
        ];
        return new StocksFacts(
            [new StocksProductFact(productId, Marketplace.Wb, "WB-A", "Куртка", "Одежда")],
            [],
            [],
            daily,
            []);
    }

    private static AdsFacts BuildAdsFacts(Guid productId)
        => new(
        [
            new AdStatFact(
                CurrentDay,
                Marketplace.Wb,
                "c1",
                "Кампания",
                productId,
                "WB-A",
                "Куртка",
                "Одежда",
                1000,
                100,
                200m,
                0m,
                1),
        ]);

    private static ReviewsFacts BuildReviewsFacts(Guid productId)
        => new(
        [
            new ReviewFact(
                productId,
                Marketplace.Wb,
                "r1",
                "wb-1",
                "WB-A",
                "Куртка",
                "Одежда",
                1,
                "Брак",
                Time(CurrentDay, 10),
                null),
            new ReviewFact(
                productId,
                Marketplace.Wb,
                "r2",
                "wb-1",
                "WB-A",
                "Куртка",
                "Одежда",
                2,
                "Не подошёл размер",
                Time(new DateOnly(2026, 12, 23), 10),
                null),
        ], []);

    private static FinanceFacts BuildFinanceFacts(Guid productId)
        => new(
        [
            new FinanceOperationFact(
                productId,
                Marketplace.Wb,
                "s1",
                Time(CurrentDay, 10),
                FinanceOperationTypes.Sale,
                "o1",
                "wb-1",
                "WB-A",
                "Куртка",
                "Одежда",
                100m,
                null),
            new FinanceOperationFact(
                productId,
                Marketplace.Wb,
                "pe1",
                Time(CurrentDay, 11),
                FinanceOperationTypes.Penalty,
                null,
                "wb-1",
                "WB-A",
                "Куртка",
                "Одежда",
                150m,
                null),
            new FinanceOperationFact(
                productId,
                Marketplace.Wb,
                "de1",
                Time(CurrentDay, 12),
                FinanceOperationTypes.Deduction,
                null,
                "wb-1",
                "WB-A",
                "Куртка",
                "Одежда",
                50m,
                null),
        ]);

    private static PricesFacts BuildPricesFacts(Guid productId)
        => new(
        [
            new PriceSnapshotFact(
                Time(CurrentDay, 10),
                Marketplace.Wb,
                productId,
                "wb-1",
                "WB-A",
                "Куртка",
                "Одежда",
                500m,
                10m,
                450m),
        ],
        []);

    private static DateTimeOffset Time(DateOnly day, int hour)
        => MoscowTime.DayStartUtc(day).AddHours(hour - 3);

    internal sealed class FakeAlertRepository : IAlertRepository
    {
        public List<AlertRule> Rules { get; } = [];

        public List<AlertEvent> Events { get; } = [];

        public void AddRule(AlertRule rule) => Rules.Add(rule);

        public void RemoveRule(AlertRule rule) => Rules.Remove(rule);

        public Task<AlertRule?> FindRuleAsync(Guid ruleId, CancellationToken cancellationToken)
            => Task.FromResult(Rules.FirstOrDefault(rule => rule.Id == ruleId));

        public Task<IReadOnlyList<AlertRule>> ListRulesAsync(CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<AlertRule>>(Rules.ToList());

        public Task<IReadOnlyList<AlertEvent>> ListEventsAsync(
            int limit,
            CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<AlertEvent>>(Events
                .OrderByDescending(item => item.TriggeredAt)
                .Take(limit)
                .ToList());

        public Exception? SaveException { get; set; }

        public void AddEvent(AlertEvent alertEvent) => Events.Add(alertEvent);

        public Task SaveChangesAsync(CancellationToken cancellationToken)
            => SaveException is null
                ? Task.CompletedTask
                : Task.FromException(SaveException);
    }

    internal sealed class FakeMetricsRepository(MetricsFacts facts) : IMetricsRepository
    {
        public Task<MetricsFacts> GetFactsAsync(
            DateOnly fromDate,
            DateOnly toDate,
            Marketplace? marketplace,
            CancellationToken cancellationToken)
            => Task.FromResult(facts);
    }

    internal sealed class FakeStocksRepository(StocksFacts facts) : IStocksRepository
    {
        public Task<StocksFacts> GetFactsAsync(
            DateOnly fromDate,
            DateOnly toDate,
            Marketplace? marketplace,
            CancellationToken cancellationToken)
            => Task.FromResult(facts);
    }

    internal sealed class FakeAdsRepository(AdsFacts facts) : IAdsRepository
    {
        public Task<AdsFacts> GetFactsAsync(
            DateOnly fromDate,
            DateOnly toDate,
            Marketplace? marketplace,
            CancellationToken cancellationToken)
            => Task.FromResult(facts);
    }

    internal sealed class FakeReviewsRepository(ReviewsFacts facts) : IReviewsRepository
    {
        public Task<ReviewsFacts> GetFactsAsync(
            DateOnly fromDate,
            DateOnly toDate,
            Marketplace? marketplace,
            CancellationToken cancellationToken)
            => Task.FromResult(facts);
    }

    internal sealed class FakeFinanceRepository(FinanceFacts facts) : IFinanceRepository
    {
        public Task<FinanceFacts> GetFactsAsync(
            DateOnly fromDate,
            DateOnly toDate,
            Marketplace? marketplace,
            CancellationToken cancellationToken)
            => Task.FromResult(facts);
    }

    internal sealed class FakePricesRepository(PricesFacts facts) : IPricesRepository
    {
        public Task<PricesFacts> GetFactsAsync(
            DateOnly fromDate,
            DateOnly toDate,
            Marketplace? marketplace,
            CancellationToken cancellationToken)
            => Task.FromResult(facts);
    }

    internal sealed class FakeSyncRunRepository : ISyncRunRepository
    {
        public int FailedCount { get; set; }

        public bool ThrowOnCount { get; set; }

        public DateTimeOffset? LastSince { get; private set; }

        public Marketplace? LastMarketplace { get; private set; }

        public Task<int> CountFailedSinceAsync(
            Marketplace? marketplace,
            DateTimeOffset since,
            CancellationToken cancellationToken)
        {
            LastSince = since;
            LastMarketplace = marketplace;
            if (ThrowOnCount)
            {
                throw new InvalidOperationException("evaluation failed");
            }

            return Task.FromResult(FailedCount);
        }

        public Task<SyncRun?> TryStartAsync(
            Guid accountId,
            SyncRunType type,
            SyncTrigger trigger,
            DateTimeOffset now,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<SyncRun?> TryStartSelectedAsync(
            Guid accountId,
            IReadOnlyList<string> blocks,
            SyncTrigger trigger,
            DateTimeOffset now,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<SyncRun?> GetAsync(Guid runId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<SyncRun?> GetActiveAsync(Guid accountId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<SyncRun?> GetLatestSuccessfulAsync(
            Guid accountId,
            SyncRunType? type,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<SyncRun>> GetRecentAsync(
            Guid accountId,
            int limit,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<DateTimeOffset?> GetLastSuccessfulFinishedAtAsync(
            Guid accountId,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<DateTimeOffset?> GetLastSuccessfulFinishedAtAsync(
            Guid accountId,
            IReadOnlyCollection<string> blockKeys,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<int> FailAbandonedAsync(DateTimeOffset now, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task SaveAsync(SyncRun run, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
