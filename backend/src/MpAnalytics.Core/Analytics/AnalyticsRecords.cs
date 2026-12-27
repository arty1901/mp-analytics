namespace MpAnalytics.Core.Analytics;

public static class FinanceOperationTypes
{
    public const string Sale = "sale";
    public const string Commission = "commission";
    public const string Logistics = "logistics";
    public const string Storage = "storage";
    public const string Acquiring = "acquiring";
    public const string Penalty = "penalty";
    public const string Deduction = "deduction";
    public const string Payout = "payout";
    public const string Other = "other";

    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return Other;
        }

        return value.Trim().ToLowerInvariant() switch
        {
            "sale" or "sales" or "sale_revenue" or "продажа" or "выручка" => Sale,
            "commission" or "комиссия" => Commission,
            "logistics" or "logistic" or "delivery" or "доставка" or "логистика" => Logistics,
            "storage" or "хранение" => Storage,
            "acquiring" or "эквайринг" => Acquiring,
            "penalty" or "fine" or "штраф" or "штрафы" => Penalty,
            "deduction" or "withholding" or "удержание" or "удержания" => Deduction,
            "payout" or "выплата" or "выплаты" => Payout,
            _ => Other,
        };
    }

    public static bool IsDeduction(string operationType)
        => operationType is Commission or Logistics or Storage or Acquiring
            or Penalty or Deduction or Other;

    public static string Label(string? operationType)
        => Normalize(operationType) switch
        {
            Sale => "Продажи",
            Commission => "Комиссия МП",
            Logistics => "Логистика",
            Storage => "Хранение",
            Acquiring => "Эквайринг",
            Penalty => "Штрафы",
            Deduction => "Удержания",
            Payout => "Выплаты",
            _ => "Прочее",
        };

    public static IReadOnlyList<string> All { get; } =
    [
        Sale,
        Commission,
        Logistics,
        Storage,
        Acquiring,
        Penalty,
        Deduction,
        Payout,
        Other,
    ];
}

public static class SupplyStatuses
{
    public const string Planned = "planned";
    public const string Shipped = "shipped";
    public const string InTransit = "in_transit";
    public const string Accepted = "accepted";
    public const string Discrepancy = "discrepancy";
    public const string Other = "other";

    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return Other;
        }

        return value.Trim().ToLowerInvariant() switch
        {
            "planned" or "plan" or "запланирована" => Planned,
            "shipped" or "отгружена" => Shipped,
            "in_transit" or "in-transit" or "в пути" or "в_пути" => InTransit,
            "accepted" or "accepted_partially" or "принята" => Accepted,
            "discrepancy" or "расхождение" => Discrepancy,
            _ => Other,
        };
    }

    public static string Label(string? status)
        => Normalize(status) switch
        {
            Planned => "Запланирована",
            Shipped => "Отгружена",
            InTransit => "В пути",
            Accepted => "Принята",
            Discrepancy => "Расхождение",
            _ => "Другое",
        };
}

public static class AnalyticsFilters
{
    public static string? NormalizeText(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            trimmed = trimmed[..maxLength];
        }

        return trimmed;
    }

    public static bool MatchesCategory(string? category, string? filter)
        => string.IsNullOrWhiteSpace(filter)
            || string.Equals(category?.Trim(), filter.Trim(), StringComparison.OrdinalIgnoreCase);

    public static bool MatchesSku(
        string? vendorCode,
        string? productExternalId,
        string? filter)
    {
        if (string.IsNullOrWhiteSpace(filter))
        {
            return true;
        }

        var normalized = filter.Trim();
        return (!string.IsNullOrWhiteSpace(vendorCode)
                && (string.Equals(vendorCode.Trim(), normalized, StringComparison.OrdinalIgnoreCase)
                    || vendorCode.Trim().Contains(normalized, StringComparison.OrdinalIgnoreCase)))
            || (!string.IsNullOrWhiteSpace(productExternalId)
                && string.Equals(
                    productExternalId.Trim(),
                    normalized,
                    StringComparison.OrdinalIgnoreCase));
    }

    public static IReadOnlyList<string> Categories(IEnumerable<string?> values)
        => values
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
            .ToList();
}

public static class AnalyticsPeriod
{
    public static (DateOnly From, DateOnly To) Previous(DateOnly from, DateOnly to)
    {
        var days = to.DayNumber - from.DayNumber + 1;
        var previousTo = from.AddDays(-1);
        return (previousTo.AddDays(-(days - 1)), previousTo);
    }

    public static IEnumerable<DateOnly> EnumerateDays(DateOnly from, DateOnly to)
    {
        for (var day = from; day <= to; day = day.AddDays(1))
        {
            yield return day;
        }
    }
}

public sealed record FunnelStatRecord(
    DateOnly Date,
    string ProductExternalId,
    string? VendorCode,
    string? Category,
    int Views,
    int AddToCart,
    int Orders,
    int Buyouts);

public sealed record ReviewRecord(
    string ExternalId,
    string ProductExternalId,
    string? VendorCode,
    string? ProductTitle,
    int Rating,
    string? Text,
    DateTimeOffset CreatedAt,
    DateTimeOffset? RespondedAt);

public sealed record QuestionRecord(
    string ExternalId,
    string ProductExternalId,
    string? VendorCode,
    string? ProductTitle,
    string? Text,
    DateTimeOffset CreatedAt,
    DateTimeOffset? AnsweredAt);

public sealed record SearchQueryRecord(
    DateOnly Date,
    string Query,
    string? ProductExternalId,
    string? VendorCode,
    string? Category,
    int? Position,
    int Impressions,
    int Clicks,
    int Orders,
    decimal Revenue);

public sealed record FinanceOperationRecord(
    string ExternalId,
    DateTimeOffset OperationDate,
    string OperationType,
    string? OrderNumber,
    string? ProductExternalId,
    string? VendorCode,
    decimal Amount,
    string? Description);

public sealed record SupplyRecord(
    string ExternalId,
    string Number,
    string Status,
    string? WarehouseName,
    DateTimeOffset PlannedAt,
    DateTimeOffset? ShippedAt,
    DateTimeOffset? AcceptedAt,
    int PlannedUnits,
    int AcceptedUnits,
    int RejectedUnits);

public sealed record CompetitorPriceRecord(
    DateOnly ObservedDate,
    string ProductExternalId,
    string? VendorCode,
    string? Category,
    string CompetitorName,
    decimal OwnPrice,
    decimal CompetitorPrice);
