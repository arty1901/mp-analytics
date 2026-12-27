namespace MpAnalytics.Contracts.Alerts;

public sealed record SaveAlertRuleRequest(
    string? Type,
    string? Name,
    string? Marketplace,
    bool IsEnabled = true,
    decimal Threshold = 0m,
    int WindowDays = 7,
    int CooldownMinutes = 60,
    long? ChatId = null);

public sealed record AlertRuleResponse(
    Guid Id,
    string Type,
    string TypeLabel,
    string Name,
    string? Marketplace,
    bool IsEnabled,
    decimal Threshold,
    int WindowDays,
    int CooldownMinutes,
    long? ChatId,
    DateTimeOffset? LastTriggeredAt,
    Guid? CreatedBy,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record AlertEventResponse(
    Guid Id,
    Guid? RuleId,
    string Type,
    string TypeLabel,
    string Severity,
    string? Marketplace,
    string Title,
    string Message,
    decimal? TriggerValue,
    decimal? ThresholdValue,
    string? EntityKey,
    DateTimeOffset TriggeredAt,
    DateTimeOffset? DeliveredAt,
    string? DeliveryError);

public sealed record AlertCheckResponse(
    int RulesChecked,
    int Triggered,
    int Delivered,
    int Skipped,
    int Errors,
    DateTimeOffset CheckedAt,
    IReadOnlyList<AlertEventResponse> Events);
