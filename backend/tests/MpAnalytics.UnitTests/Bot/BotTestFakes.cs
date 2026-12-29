using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Ai;
using MpAnalytics.Core.Alerts;
using MpAnalytics.Core.Auth;
using MpAnalytics.Core.Bot;
using MpAnalytics.Core.Costs;
using MpAnalytics.Core.Sync;
using MpAnalytics.Core.Workspaces;

namespace MpAnalytics.UnitTests.Bot;

internal sealed class FakeAllowlistRepository : IAllowlistRepository
{
    public AllowedUser? User { get; set; }

    public List<AllowedUser> ActiveRecipients { get; } = [];

    public int ListCalls { get; private set; }

    public long? LastTelegramUserId { get; private set; }

    public Task<AllowedUser?> FindByIdAsync(
        Guid id,
        CancellationToken cancellationToken)
        => Task.FromResult(
            (User is { } user && user.Id == id ? user : null)
            ?? ActiveRecipients.FirstOrDefault(candidate => candidate.Id == id));

    public Task<AllowedUser?> FindByTelegramUserIdAsync(
        long telegramUserId,
        CancellationToken cancellationToken)
    {
        LastTelegramUserId = telegramUserId;
        return Task.FromResult(User is { } user && user.TelegramUserId == telegramUserId ? user : null);
    }

    public Task<IReadOnlyList<AllowedUser>> ListActiveWithTelegramUserIdAsync(
        CancellationToken cancellationToken)
    {
        ListCalls++;
        IReadOnlyList<AllowedUser> recipients = ActiveRecipients
            .Where(user => user.IsActive)
            .ToList();
        return Task.FromResult(recipients);
    }

    public Task<IReadOnlyList<AllowedUser>> ListActiveTelegramRecipientsAsync(
        Guid workspaceId,
        CancellationToken cancellationToken)
        => ListActiveWithTelegramUserIdAsync(cancellationToken);

    public Task<AllowedUser?> TryBindTelegramUserAsync(
        string normalizedUsername,
        long telegramUserId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
        => Task.FromResult<AllowedUser?>(null);

    public Task<AllowedUser> GetOrCreateAsync(
        string normalizedUsername,
        DateTimeOffset now,
        CancellationToken cancellationToken)
        => throw new NotSupportedException();

    public Task<bool> RevokeTokensAsync(
        Guid userId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var user = (User is { } candidate && candidate.Id == userId ? candidate : null)
            ?? ActiveRecipients.FirstOrDefault(candidate => candidate.Id == userId);
        user?.RevokeTokens(now);
        return Task.FromResult(user is not null);
    }
}

internal sealed class FakeAlertRepository : IAlertRepository
{
    public List<AlertRule> Rules { get; } = [];

    public List<AlertEvent> Events { get; } = [];

    public int? LastEventsLimit { get; private set; }

    public Task<IReadOnlyList<AlertRule>> ListRulesAsync(CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<AlertRule>>(Rules);

    public Task<AlertRule?> FindRuleAsync(Guid ruleId, CancellationToken cancellationToken)
        => Task.FromResult(Rules.FirstOrDefault(rule => rule.Id == ruleId));

    public void AddRule(AlertRule rule) => Rules.Add(rule);

    public void RemoveRule(AlertRule rule) => Rules.Remove(rule);

    public Task<IReadOnlyList<AlertEvent>> ListEventsAsync(
        int limit,
        CancellationToken cancellationToken)
    {
        LastEventsLimit = limit;
        IReadOnlyList<AlertEvent> events = Events
            .OrderByDescending(alertEvent => alertEvent.TriggeredAt)
            .ThenByDescending(alertEvent => alertEvent.Id)
            .Take(limit)
            .ToList();
        return Task.FromResult(events);
    }

    public Exception? SaveException { get; set; }

    public void AddEvent(AlertEvent alertEvent) => Events.Add(alertEvent);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => SaveException is null
            ? Task.CompletedTask
            : Task.FromException(SaveException);
}

internal sealed class FakeSyncStatusService : ISyncStatusService
{
    public Dictionary<Marketplace, SyncStatus> Statuses { get; } = [];

    public Task<SyncStatus> GetAsync(Marketplace marketplace, CancellationToken cancellationToken)
    {
        if (Statuses.TryGetValue(marketplace, out var status))
        {
            return Task.FromResult(status);
        }

        return Task.FromResult(new SyncStatus(
            Account: null,
            ActiveRun: null,
            LatestRun: null,
            LastSuccessfulFull: null,
            LastSuccessfulOrdersStocks: null,
            RecentRuns: [],
            Freshness: new DataFreshness(null, null, null, null, null)));
    }
}

internal sealed class FakeCostHistoryRepository : ICostHistoryRepository
{
    public List<CostHistory> Costs { get; } = [];

    public Task<CostHistory?> FindAsync(
        string sku,
        DateOnly effectiveFrom,
        CancellationToken cancellationToken)
        => Task.FromResult(Costs.FirstOrDefault(cost =>
            cost.Sku == sku && cost.EffectiveFrom == effectiveFrom));

    public Task<IReadOnlyList<CostHistory>> GetHistoryAsync(
        string sku,
        CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<CostHistory>>(
            Costs.Where(cost => cost.Sku == sku).OrderByDescending(cost => cost.EffectiveFrom).ToList());

    public Task<IReadOnlyList<CostHistory>> GetEffectiveAsync(
        DateOnly onDate,
        CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<CostHistory>>(
            Costs.Where(cost => cost.EffectiveFrom <= onDate).ToList());

    public Task<IReadOnlyList<CostHistory>> GetBySkusAsync(
        IReadOnlyCollection<string> skus,
        CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<CostHistory>>(
            Costs.Where(cost => skus.Contains(cost.Sku)).ToList());

    public void Add(CostHistory cost) => Costs.Add(cost);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

internal sealed class FakeTelegramMessenger : ITelegramMessenger
{
    public List<(long ChatId, string Text)> Messages { get; } = [];

    public List<(long ChatId, string FileName, byte[] Content, string? Caption)> Documents { get; } = [];

    public Exception? MessageException { get; set; }

    public Exception? DocumentException { get; set; }

    public HashSet<long> FailingChatIds { get; } = [];

    public Task SendMessageAsync(long chatId, string text, CancellationToken cancellationToken)
    {
        if (MessageException is { } exception)
        {
            throw exception;
        }

        if (FailingChatIds.Contains(chatId))
        {
            throw new TelegramApiException("Telegram API request failed.", 500);
        }

        Messages.Add((chatId, text));
        return Task.CompletedTask;
    }

    public Task SendDocumentAsync(
        long chatId,
        string fileName,
        byte[] content,
        string? caption,
        CancellationToken cancellationToken)
    {
        if (DocumentException is { } exception)
        {
            throw exception;
        }

        Documents.Add((chatId, fileName, content, caption));
        return Task.CompletedTask;
    }
}

internal sealed class FakeAiAssistant : IAiAssistant, IWeeklyInsightsGenerator
{
    public List<AiAskCommand> Commands { get; } = [];

    public Func<AiAskCommand, AiAskResult>? AskHandler { get; set; }

    public AiInsightResult Insight { get; set; } = new(
        "Инсайт ИИ",
        Fallback: false,
        new AiTokenUsage(10, 5, 15));

    public Exception? InsightFailure { get; set; }

    public int InsightCalls { get; private set; }

    public List<(Guid WorkspaceId, DateOnly From, DateOnly To)> InsightPeriods { get; } = [];

    public Task<AiAskResult> AskAsync(AiAskCommand command, CancellationToken cancellationToken)
    {
        Commands.Add(command);
        var result = AskHandler?.Invoke(command) ?? AiAskResult.Answered(Answer("Ответ ИИ"));
        return Task.FromResult(result);
    }

    public Task<AiInsightResult> GenerateWeeklyInsightsAsync(
        Guid workspaceId,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken)
    {
        InsightCalls++;
        InsightPeriods.Add((workspaceId, fromDate, toDate));
        if (InsightFailure is { } exception)
        {
            throw exception;
        }

        return Task.FromResult(Insight);
    }

    public static AiAnswer Answer(
        string text,
        AiTable? table = null,
        bool fallback = false,
        bool cached = false)
        => new(
            text,
            table,
            ["get_kpi"],
            new AiUsageSummary(new AiTokenUsage(10, 5, 15), 1, 50),
            cached,
            fallback,
            new DateOnly(2026, 12, 22),
            new DateOnly(2026, 12, 28),
            Marketplace: null,
            new DateTimeOffset(2026, 12, 28, 7, 0, 0, TimeSpan.Zero));
}


internal sealed class FakeWorkspaceRepository : IWorkspaceRepository
{
    public List<WorkspaceMembershipInfo> Memberships { get; } = [];

    public List<Guid> ActiveWorkspaceIds { get; } = [];

    public Task<IReadOnlyList<WorkspaceMembershipInfo>> ListMembershipsAsync(
        Guid userId,
        CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<WorkspaceMembershipInfo>>(Memberships);

    public Task<Workspace?> FindActiveByIdAsync(Guid workspaceId, CancellationToken cancellationToken)
        => Task.FromResult<Workspace?>(null);

    public Task<WorkspaceMember?> FindMembershipAsync(
        Guid workspaceId,
        Guid userId,
        CancellationToken cancellationToken)
        => Task.FromResult<WorkspaceMember?>(null);

    public Task<IReadOnlyList<WorkspaceMemberInfo>> ListMemberInfosAsync(
        Guid workspaceId,
        CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<WorkspaceMemberInfo>>([]);

    public Task<int> CountOwnersAsync(Guid workspaceId, CancellationToken cancellationToken)
        => Task.FromResult(0);

    public Task<bool> HasAnyMembershipAsync(Guid userId, CancellationToken cancellationToken)
        => Task.FromResult(Memberships.Count > 0);

    public Task<AllowedUser?> FindActiveUserByUsernameAsync(
        string normalizedUsername,
        CancellationToken cancellationToken)
        => Task.FromResult<AllowedUser?>(null);

    public Task CreateAsync(
        Workspace workspace,
        WorkspaceMember owner,
        CancellationToken cancellationToken)
        => Task.CompletedTask;

    public void AddMember(WorkspaceMember member)
    {
    }

    public void RemoveMember(WorkspaceMember member)
    {
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<T> ExecuteInTransactionAsync<T>(
        string lockKey,
        Func<CancellationToken, Task<T>> action,
        CancellationToken cancellationToken)
        => action(cancellationToken);

    public Task<IReadOnlyList<Guid>> ListActiveWorkspaceIdsAsync(CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<Guid>>(ActiveWorkspaceIds);

    public Task<IReadOnlyList<Guid>> ListDeletionPendingWorkspaceIdsAsync(
        CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<Guid>>([]);
}
