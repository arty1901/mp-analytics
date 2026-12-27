using MpAnalytics.Core.Accounts;

namespace MpAnalytics.Core.Alerts;

public interface IAlertRepository
{
    Task<IReadOnlyList<AlertRule>> ListRulesAsync(CancellationToken cancellationToken);

    Task<AlertRule?> FindRuleAsync(Guid ruleId, CancellationToken cancellationToken);

    void AddRule(AlertRule rule);

    void RemoveRule(AlertRule rule);

    Task<IReadOnlyList<AlertEvent>> ListEventsAsync(int limit, CancellationToken cancellationToken);

    void AddEvent(AlertEvent alertEvent);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public sealed record AlertRuleInput(
    string? Type,
    string? Name,
    Marketplace? Marketplace,
    bool IsEnabled,
    decimal Threshold,
    int WindowDays,
    int CooldownMinutes,
    long? ChatId);

public enum AlertRuleSaveStatus
{
    Created,
    Updated,
    NotFound,
    Invalid,
}

public sealed record AlertRuleSaveResult(
    AlertRuleSaveStatus Status,
    AlertRule? Rule = null,
    string? Error = null);

public sealed record AlertCheckSummary(
    int RulesChecked,
    int Triggered,
    int Delivered,
    int Skipped,
    int Errors,
    IReadOnlyList<AlertEvent> Events);
