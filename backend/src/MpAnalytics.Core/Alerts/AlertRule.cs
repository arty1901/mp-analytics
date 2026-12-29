using MpAnalytics.Core.Accounts;

namespace MpAnalytics.Core.Alerts;

public static class AlertRuleTypes
{
    public const string Oos = "oos";
    public const string SalesDrop = "sales_drop";
    public const string RevenueDrop = "revenue_drop";
    public const string DrrHigh = "drr_high";
    public const string RatingLow = "rating_low";
    public const string ReturnsGrowth = "returns_growth";
    public const string Fine = "fine";
    public const string SyncFailure = "sync_failure";
    public const string PriceLow = "price_low";

    public static IReadOnlyList<string> All { get; } =
    [
        Oos,
        SalesDrop,
        RevenueDrop,
        DrrHigh,
        RatingLow,
        ReturnsGrowth,
        Fine,
        SyncFailure,
        PriceLow,
    ];

    public static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var normalized = value.Trim().ToLowerInvariant();
        return All.Contains(normalized, StringComparer.Ordinal) ? normalized : null;
    }

    public static string Label(string type)
        => type switch
        {
            Oos => "OOS (нет в наличии)",
            SalesDrop => "Падение продаж",
            RevenueDrop => "Падение выручки",
            DrrHigh => "Высокий ДРР",
            RatingLow => "Низкий рейтинг",
            ReturnsGrowth => "Рост возвратов",
            Fine => "Штрафы и удержания",
            SyncFailure => "Ошибка синхронизации",
            PriceLow => "Цена ниже порога",
            _ => "Алерт",
        };

    public static string Severity(string type)
        => type is SyncFailure or Fine ? "critical" : "warning";

    public static decimal DefaultThreshold(string type)
        => type switch
        {
            Oos => 1m,
            SalesDrop => 20m,
            RevenueDrop => 20m,
            DrrHigh => 25m,
            RatingLow => 3.5m,
            ReturnsGrowth => 50m,
            Fine => 1000m,
            SyncFailure => 1m,
            PriceLow => 500m,
            _ => 0m,
        };
}

public sealed class AlertRule
{
    public const int MaxNameLength = 128;
    public const int MaxWindowDays = 90;
    public const int MaxCooldownMinutes = 43_200;

    private AlertRule()
    {
        Type = string.Empty;
        Name = string.Empty;
    }

    private AlertRule(
        Guid id,
        Guid workspaceId,
        string type,
        string name,
        Marketplace? marketplace,
        bool isEnabled,
        decimal threshold,
        int windowDays,
        int cooldownMinutes,
        long? chatId,
        Guid? createdBy,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt)
    {
        Id = id;
        WorkspaceId = workspaceId;
        Type = type;
        Name = name;
        Marketplace = marketplace;
        IsEnabled = isEnabled;
        Threshold = threshold;
        WindowDays = windowDays;
        CooldownMinutes = cooldownMinutes;
        ChatId = chatId;
        CreatedBy = createdBy;
        CreatedAt = createdAt;
        UpdatedAt = updatedAt;
    }

    public Guid Id { get; private set; }

    public Guid WorkspaceId { get; private set; }

    public string Type { get; private set; }

    public string Name { get; private set; }

    public Marketplace? Marketplace { get; private set; }

    public bool IsEnabled { get; private set; }

    public decimal Threshold { get; private set; }

    public int WindowDays { get; private set; }

    public int CooldownMinutes { get; private set; }

    public long? ChatId { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public DateTimeOffset? LastTriggeredAt { get; private set; }

    public static AlertRule Create(
        string type,
        string name,
        Marketplace? marketplace,
        bool isEnabled,
        decimal threshold,
        int windowDays,
        int cooldownMinutes,
        long? chatId,
        Guid? createdBy,
        DateTimeOffset now,
        Guid workspaceId = default)
        => new(
            Guid.CreateVersion7(),
            workspaceId,
            type,
            name,
            marketplace,
            isEnabled,
            threshold,
            windowDays,
            cooldownMinutes,
            chatId,
            createdBy is { } actor && actor != Guid.Empty ? actor : null,
            now,
            now);

    public void Update(
        string name,
        Marketplace? marketplace,
        bool isEnabled,
        decimal threshold,
        int windowDays,
        int cooldownMinutes,
        long? chatId,
        DateTimeOffset now)
    {
        Name = name;
        Marketplace = marketplace;
        IsEnabled = isEnabled;
        Threshold = threshold;
        WindowDays = windowDays;
        CooldownMinutes = cooldownMinutes;
        ChatId = chatId;
        UpdatedAt = now;
    }

    public void ClearChatId(DateTimeOffset now)
    {
        ChatId = null;
        UpdatedAt = now;
    }

    public void MarkTriggered(DateTimeOffset now)
        => LastTriggeredAt = now;
}

public sealed class AlertEvent
{
    public const int MaxTitleLength = 256;
    public const int MaxMessageLength = 2000;
    public const int MaxEntityKeyLength = 128;
    public const int MaxDeliveryErrorLength = 512;

    private AlertEvent()
    {
        Type = string.Empty;
        Severity = string.Empty;
        Title = string.Empty;
        Message = string.Empty;
    }

    private AlertEvent(
        Guid id,
        Guid workspaceId,
        Guid? ruleId,
        string type,
        string severity,
        Marketplace? marketplace,
        string title,
        string message,
        decimal? triggerValue,
        decimal? thresholdValue,
        string? entityKey,
        DateTimeOffset triggeredAt)
    {
        Id = id;
        WorkspaceId = workspaceId;
        RuleId = ruleId;
        Type = type;
        Severity = severity;
        Marketplace = marketplace;
        Title = Truncate(title, MaxTitleLength);
        Message = Truncate(message, MaxMessageLength);
        TriggerValue = triggerValue;
        ThresholdValue = thresholdValue;
        EntityKey = entityKey is null ? null : Truncate(entityKey, MaxEntityKeyLength);
        TriggeredAt = triggeredAt;
    }

    public Guid Id { get; private set; }

    public Guid WorkspaceId { get; private set; }

    public Guid? RuleId { get; private set; }

    public string Type { get; private set; }

    public string Severity { get; private set; }

    public Marketplace? Marketplace { get; private set; }

    public string Title { get; private set; }

    public string Message { get; private set; }

    public decimal? TriggerValue { get; private set; }

    public decimal? ThresholdValue { get; private set; }

    public string? EntityKey { get; private set; }

    public DateTimeOffset TriggeredAt { get; private set; }

    public DateTimeOffset? DeliveredAt { get; private set; }

    public string? DeliveryError { get; private set; }

    public static AlertEvent Create(
        Guid? ruleId,
        string type,
        Marketplace? marketplace,
        string title,
        string message,
        decimal? triggerValue,
        decimal? thresholdValue,
        string? entityKey,
        DateTimeOffset now,
        Guid workspaceId = default)
        => new(
            Guid.CreateVersion7(),
            workspaceId,
            ruleId,
            type,
            AlertRuleTypes.Severity(type),
            marketplace,
            title,
            message,
            triggerValue,
            thresholdValue,
            entityKey,
            now);

    public void MarkDelivered(DateTimeOffset now)
    {
        DeliveredAt = now;
        DeliveryError = null;
    }

    public void MarkDeliveryFailed(string error)
    {
        DeliveredAt = null;
        DeliveryError = Truncate(error, MaxDeliveryErrorLength);
    }

    private static string Truncate(string value, int maxLength)
    {
        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }
}
