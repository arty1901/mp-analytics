using System.Globalization;
using MpAnalytics.Core.Analytics;
using MpAnalytics.Core.Auth;
using MpAnalytics.Core.Bot;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Core.Sync;
using MpAnalytics.Core.Workspaces;

namespace MpAnalytics.Core.Alerts;

public sealed class AlertService(
    IAlertRepository repository,
    IAllowlistRepository allowlistRepository,
    ITelegramMessenger messenger,
    SummaryMetricsService summaryMetricsService,
    StocksMetricsService stocksMetricsService,
    AdsMetricsService adsMetricsService,
    ReviewsMetricsService reviewsMetricsService,
    FinanceMetricsService financeMetricsService,
    PricesMetricsService pricesMetricsService,
    ISyncRunRepository syncRunRepository,
    IWorkspaceContext workspaceContext,
    TimeProvider timeProvider)
{
    public const int DefaultEventsLimit = 50;
    public const int MaxEventsLimit = 200;

    public Task<IReadOnlyList<AlertRule>> ListRulesAsync(CancellationToken cancellationToken)
        => repository.ListRulesAsync(cancellationToken);

    public Task<IReadOnlyList<AlertEvent>> ListEventsAsync(
        int? limit,
        CancellationToken cancellationToken)
    {
        var take = Math.Clamp(limit ?? DefaultEventsLimit, 1, MaxEventsLimit);
        return repository.ListEventsAsync(take, cancellationToken);
    }

    public async Task<AlertRuleSaveResult> CreateRuleAsync(
        AlertRuleInput input,
        Guid? actorUserId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var workspaceId = RequireWorkspaceId();
        var validation = Validate(input);
        if (validation.Error is not null)
        {
            return new AlertRuleSaveResult(AlertRuleSaveStatus.Invalid, Error: validation.Error);
        }

        if (await ValidateChatRecipientAsync(workspaceId, input.ChatId, cancellationToken) is { } recipientError)
        {
            return new AlertRuleSaveResult(AlertRuleSaveStatus.Invalid, Error: recipientError);
        }

        var rule = AlertRule.Create(
            validation.Type!,
            validation.Name!,
            input.Marketplace,
            input.IsEnabled,
            input.Threshold,
            input.WindowDays,
            input.CooldownMinutes,
            input.ChatId,
            actorUserId,
            timeProvider.GetUtcNow(),
            workspaceId);
        repository.AddRule(rule);
        await repository.SaveChangesAsync(cancellationToken);
        return new AlertRuleSaveResult(AlertRuleSaveStatus.Created, rule);
    }

    public async Task<AlertRuleSaveResult> UpdateRuleAsync(
        Guid ruleId,
        AlertRuleInput input,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var workspaceId = RequireWorkspaceId();
        var rule = await repository.FindRuleAsync(ruleId, cancellationToken);
        if (rule is null)
        {
            return new AlertRuleSaveResult(AlertRuleSaveStatus.NotFound);
        }

        var requestedType = AlertRuleTypes.Normalize(input.Type);
        if (!string.IsNullOrWhiteSpace(input.Type)
            && !string.Equals(requestedType, rule.Type, StringComparison.Ordinal))
        {
            return new AlertRuleSaveResult(
                AlertRuleSaveStatus.Invalid,
                rule,
                "Тип правила нельзя изменить.");
        }

        var effectiveInput = string.IsNullOrWhiteSpace(input.Type)
            ? input with { Type = rule.Type }
            : input with { Type = requestedType! };
        var validation = Validate(effectiveInput);
        if (validation.Error is not null)
        {
            return new AlertRuleSaveResult(AlertRuleSaveStatus.Invalid, rule, validation.Error);
        }

        if (await ValidateChatRecipientAsync(workspaceId, input.ChatId, cancellationToken) is { } recipientError)
        {
            return new AlertRuleSaveResult(AlertRuleSaveStatus.Invalid, rule, recipientError);
        }

        rule.Update(
            validation.Name!,
            input.Marketplace,
            input.IsEnabled,
            input.Threshold,
            input.WindowDays,
            input.CooldownMinutes,
            input.ChatId,
            timeProvider.GetUtcNow());
        await repository.SaveChangesAsync(cancellationToken);
        return new AlertRuleSaveResult(AlertRuleSaveStatus.Updated, rule);
    }

    public async Task<bool> DeleteRuleAsync(Guid ruleId, CancellationToken cancellationToken)
    {
        var rule = await repository.FindRuleAsync(ruleId, cancellationToken);
        if (rule is null)
        {
            return false;
        }

        repository.RemoveRule(rule);
        await repository.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<AlertCheckSummary> CheckAsync(CancellationToken cancellationToken)
    {
        var workspaceId = RequireWorkspaceId();
        var rules = await repository.ListRulesAsync(cancellationToken);
        var now = timeProvider.GetUtcNow();
        var triggered = 0;
        var delivered = 0;
        var skipped = 0;
        var errors = 0;
        var events = new List<AlertEvent>();
        foreach (var rule in rules.OrderBy(rule => rule.CreatedAt).ThenBy(rule => rule.Id))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!rule.IsEnabled || InCooldown(rule, now))
            {
                skipped++;
                continue;
            }

            AlertFinding finding;
            try
            {
                finding = await EvaluateAsync(rule, now, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                errors++;
                continue;
            }

            if (!finding.Triggered)
            {
                continue;
            }

            triggered++;
            var alertEvent = AlertEvent.Create(
                rule.Id,
                rule.Type,
                rule.Marketplace,
                finding.Title,
                finding.Message,
                finding.TriggerValue,
                rule.Threshold,
                finding.EntityKey,
                now,
                workspaceId);
            rule.MarkTriggered(now);
            repository.AddEvent(alertEvent);
            events.Add(alertEvent);
            await repository.SaveChangesAsync(cancellationToken);

            var (isDelivered, deliveryError) = await DeliverAsync(
                workspaceId,
                rule,
                alertEvent,
                now,
                cancellationToken);
            if (isDelivered)
            {
                alertEvent.MarkDelivered(now);
                delivered++;
            }
            else
            {
                alertEvent.MarkDeliveryFailed(deliveryError ?? "Не удалось доставить алерт");
            }

            await repository.SaveChangesAsync(CancellationToken.None);
        }

        return new AlertCheckSummary(
            rules.Count,
            triggered,
            delivered,
            skipped,
            errors,
            events);
    }

    private async Task<(bool Delivered, string? Error)> DeliverAsync(
        Guid workspaceId,
        AlertRule rule,
        AlertEvent alertEvent,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var recipients = new List<long>();
        var workspaceUsers = await allowlistRepository.ListActiveTelegramRecipientsAsync(
            workspaceId,
            cancellationToken);
        var allowedChatIds = workspaceUsers
            .Where(user => user.TelegramUserId is > 0)
            .Select(user => user.TelegramUserId!.Value)
            .ToHashSet();
        if (rule.ChatId is > 0)
        {
            if (!allowedChatIds.Contains(rule.ChatId.Value))
            {
                return (false, "Получатель не входит в рабочее пространство");
            }

            recipients.Add(rule.ChatId.Value);
        }
        else
        {
            recipients.AddRange(allowedChatIds.Distinct());
        }

        if (recipients.Count == 0)
        {
            return (false, "Нет получателей Telegram");
        }

        var sent = 0;
        foreach (var chatId in recipients)
        {
            try
            {
                await messenger.SendMessageAsync(chatId, alertEvent.Message, cancellationToken);
                sent++;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // One failed recipient must not stop delivery to others.
            }
        }

        if (sent > 0)
        {
            alertEvent.MarkDelivered(now);
            return (true, null);
        }

        return (false, "Не удалось доставить в Telegram");
    }

    private async Task<AlertFinding> EvaluateAsync(
        AlertRule rule,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var (from, to) = Period(rule.WindowDays, now);
        return rule.Type switch
        {
            AlertRuleTypes.Oos => await EvaluateOosAsync(rule, from, to, cancellationToken),
            AlertRuleTypes.SalesDrop => await EvaluateSalesDropAsync(rule, from, to, cancellationToken),
            AlertRuleTypes.RevenueDrop => await EvaluateRevenueDropAsync(rule, from, to, cancellationToken),
            AlertRuleTypes.DrrHigh => await EvaluateDrrAsync(rule, from, to, cancellationToken),
            AlertRuleTypes.RatingLow => await EvaluateRatingAsync(rule, from, to, cancellationToken),
            AlertRuleTypes.ReturnsGrowth => await EvaluateReturnsGrowthAsync(rule, from, to, cancellationToken),
            AlertRuleTypes.Fine => await EvaluateFineAsync(rule, from, to, cancellationToken),
            AlertRuleTypes.SyncFailure => await EvaluateSyncFailureAsync(rule, from, to, cancellationToken),
            AlertRuleTypes.PriceLow => await EvaluatePriceLowAsync(rule, from, to, cancellationToken),
            _ => AlertFinding.NotTriggered,
        };
    }

    private async Task<AlertFinding> EvaluateOosAsync(
        AlertRule rule,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken)
    {
        var result = await stocksMetricsService.GetAsync(
            new StocksQuery(from, to, rule.Marketplace, null, null, null),
            cancellationToken);
        var affected = result.BySku
            .Where(row => row.OosDays > 0 && row.OosDays >= rule.Threshold)
            .OrderByDescending(row => row.OosDays)
            .ThenByDescending(row => row.LostSalesEstimate)
            .ToList();
        if (affected.Count == 0)
        {
            return AlertFinding.NotTriggered;
        }

        var top = string.Join(
            ", ",
            affected.Take(3).Select(row =>
                $"{row.VendorCode ?? row.Title ?? "SKU"} ({row.OosDays} дн.)"));
        var message = $"OOS: {affected.Count} SKU с OOS ≥ {Number(rule.Threshold)} дн. "
            + $"за {PeriodLabel(from, to)}. Худшие: {top}.";
        return new AlertFinding(
            true,
            "OOS: товары без остатка",
            message,
            affected.Max(row => (decimal)row.OosDays),
            affected[0].VendorCode ?? affected[0].Title);
    }

    private async Task<AlertFinding> EvaluateSalesDropAsync(
        AlertRule rule,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken)
    {
        var summary = await summaryMetricsService.GetSummaryAsync(
            new MetricsQuery(from, to, rule.Marketplace),
            cancellationToken);
        var previous = summary.Previous.UnitsBought;
        var current = summary.Current.UnitsBought;
        if (previous <= 0 || current >= previous)
        {
            return AlertFinding.NotTriggered;
        }

        var drop = MetricMath.Round((previous - current) / (decimal)previous * 100m);
        if (drop < rule.Threshold)
        {
            return AlertFinding.NotTriggered;
        }

        var message = $"Продажи: {current} ед. за {PeriodLabel(from, to)} против {previous} ед. "
            + $"в предыдущем периоде — падение {Percent(drop)} (порог {Percent(rule.Threshold)}).";
        return new AlertFinding(true, "Падение продаж", message, drop, EntityKey: null);
    }

    private async Task<AlertFinding> EvaluateRevenueDropAsync(
        AlertRule rule,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken)
    {
        var summary = await summaryMetricsService.GetSummaryAsync(
            new MetricsQuery(from, to, rule.Marketplace),
            cancellationToken);
        var previous = summary.Previous.GmvBought;
        var current = summary.Current.GmvBought;
        if (previous <= 0m || current >= previous)
        {
            return AlertFinding.NotTriggered;
        }

        var drop = MetricMath.Round((previous - current) / previous * 100m);
        if (drop < rule.Threshold)
        {
            return AlertFinding.NotTriggered;
        }

        var message = $"Выручка: {Money(current)} за {PeriodLabel(from, to)} против {Money(previous)} "
            + $"в предыдущем периоде — падение {Percent(drop)} (порог {Percent(rule.Threshold)}).";
        return new AlertFinding(true, "Падение выручки", message, drop, EntityKey: null);
    }

    private async Task<AlertFinding> EvaluateDrrAsync(
        AlertRule rule,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken)
    {
        var result = await adsMetricsService.GetAsync(
            new AdsQuery(from, to, rule.Marketplace, null, null, null),
            cancellationToken);
        if (result.Current.DrrPercent is not { } drr || drr < rule.Threshold)
        {
            return AlertFinding.NotTriggered;
        }

        var message = $"ДРР {Percent(drr)} ≥ порога {Percent(rule.Threshold)} за {PeriodLabel(from, to)}. "
            + $"Расходы {Money(result.Current.Spend)}, выкупленный GMV {Money(result.GmvBought)}.";
        return new AlertFinding(true, "Высокий ДРР", message, drr, EntityKey: null);
    }

    private async Task<AlertFinding> EvaluateRatingAsync(
        AlertRule rule,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken)
    {
        var result = await reviewsMetricsService.GetAsync(
            new ReviewsQuery(from, to, rule.Marketplace, null, null),
            cancellationToken);
        if (result.Current.ReviewCount == 0
            || result.Current.AverageRating is not { } rating
            || rating > rule.Threshold)
        {
            return AlertFinding.NotTriggered;
        }

        var message = $"Рейтинг {Number(rating)} ≤ порога {Number(rule.Threshold)} за {PeriodLabel(from, to)}. "
            + $"Отзывов: {result.Current.ReviewCount}, негативных: {result.Current.NegativeCount} "
            + $"({Percent(result.Current.NegativePercent ?? 0m)}).";
        return new AlertFinding(true, "Низкий рейтинг", message, rating, EntityKey: null);
    }

    private async Task<AlertFinding> EvaluateReturnsGrowthAsync(
        AlertRule rule,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken)
    {
        var summary = await summaryMetricsService.GetSummaryAsync(
            new MetricsQuery(from, to, rule.Marketplace),
            cancellationToken);
        var previous = summary.Previous.Returns;
        var current = summary.Current.Returns;
        if (previous <= 0 || current <= previous)
        {
            return AlertFinding.NotTriggered;
        }

        var growth = MetricMath.Round((current - previous) / (decimal)previous * 100m);
        if (growth < rule.Threshold)
        {
            return AlertFinding.NotTriggered;
        }

        var message = $"Возвраты: {current} за {PeriodLabel(from, to)} против {previous} "
            + $"в предыдущем периоде — рост {Percent(growth)} (порог {Percent(rule.Threshold)}).";
        return new AlertFinding(true, "Рост возвратов", message, growth, EntityKey: null);
    }

    private async Task<AlertFinding> EvaluateFineAsync(
        AlertRule rule,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken)
    {
        var result = await financeMetricsService.GetAsync(
            new FinanceQuery(from, to, rule.Marketplace, null, null),
            cancellationToken);
        var total = MetricMath.Round(result.Current.Penalties + result.Current.Deductions);
        if (total <= 0m || total < rule.Threshold)
        {
            return AlertFinding.NotTriggered;
        }

        var message = $"Штрафы и удержания {Money(total)} за {PeriodLabel(from, to)} "
            + $"(порог {Money(rule.Threshold)}): штрафы {Money(result.Current.Penalties)}, "
            + $"удержания {Money(result.Current.Deductions)}.";
        return new AlertFinding(true, "Штрафы и удержания", message, total, EntityKey: null);
    }

    private async Task<AlertFinding> EvaluateSyncFailureAsync(
        AlertRule rule,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken)
    {
        var failed = await syncRunRepository.CountFailedSinceAsync(
            rule.Marketplace,
            MoscowTime.DayStartUtc(from),
            cancellationToken);
        var threshold = Math.Max(1, (int)Math.Ceiling(rule.Threshold));
        if (failed < threshold)
        {
            return AlertFinding.NotTriggered;
        }

        var message = $"Синхронизация: {failed} неуспешных запусков за {PeriodLabel(from, to)} "
            + $"(порог {threshold}). Проверьте подключение и ключи в настройках.";
        return new AlertFinding(
            true,
            "Ошибка синхронизации",
            message,
            failed,
            EntityKey: null);
    }

    private async Task<AlertFinding> EvaluatePriceLowAsync(
        AlertRule rule,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken)
    {
        var result = await pricesMetricsService.GetAsync(
            new PricesQuery(from, to, rule.Marketplace, null, null),
            cancellationToken);
        var affected = result.Products
            .Where(row => row.OwnPrice is > 0m && row.OwnPrice < rule.Threshold)
            .OrderBy(row => row.OwnPrice)
            .ToList();
        if (affected.Count == 0)
        {
            return AlertFinding.NotTriggered;
        }

        var minimum = affected[0].OwnPrice!.Value;
        var top = string.Join(
            ", ",
            affected.Take(3).Select(row => row.VendorCode ?? row.Title ?? "SKU"));
        var message = $"Цены: {affected.Count} SKU дешевле порога {Money(rule.Threshold)} "
            + $"за {PeriodLabel(from, to)}. Минимум {Money(minimum)}: {top}.";
        return new AlertFinding(
            true,
            "Цена ниже порога",
            message,
            minimum,
            affected[0].VendorCode ?? affected[0].Title);
    }

    private async Task<string?> ValidateChatRecipientAsync(
        Guid workspaceId,
        long? chatId,
        CancellationToken cancellationToken)
    {
        if (chatId is null)
        {
            return null;
        }

        var users = await allowlistRepository.ListActiveTelegramRecipientsAsync(
            workspaceId,
            cancellationToken);
        return users.Any(user => user.TelegramUserId == chatId.Value)
            ? null
            : "Получатель не найден среди активных участников рабочего пространства";
    }

    private Guid RequireWorkspaceId()
    {
        if (!workspaceContext.IsScoped
            || workspaceContext.WorkspaceId is not { } workspaceId
            || workspaceId == Guid.Empty)
        {
            throw new InvalidOperationException("Workspace context is required for alert operations.");
        }

        return workspaceId;
    }

    private static (string Type, string Name, string? Error) Validate(AlertRuleInput input)
    {
        var type = AlertRuleTypes.Normalize(input.Type);
        if (type is null)
        {
            return (string.Empty, string.Empty, "Неизвестный тип алерта");
        }

        var name = string.IsNullOrWhiteSpace(input.Name)
            ? AlertRuleTypes.Label(type)
            : input.Name.Trim();
        if (name.Length > AlertRule.MaxNameLength)
        {
            return (type, name, "Слишком длинное название правила");
        }

        if (input.WindowDays is < 1 or > AlertRule.MaxWindowDays)
        {
            return (type, name, $"Окно должно быть от 1 до {AlertRule.MaxWindowDays} дней");
        }

        if (input.CooldownMinutes is < 0 or > AlertRule.MaxCooldownMinutes)
        {
            return (type, name, $"Интервал между повторами должен быть от 0 до {AlertRule.MaxCooldownMinutes} минут");
        }

        if (input.ChatId is <= 0)
        {
            return (type, name, "Некорректный chat_id получателя");
        }

        if (decimal.Round(input.Threshold, 2) != input.Threshold)
        {
            return (type, name, "Порог должен содержать не более 2 знаков после запятой");
        }

        var thresholdError = ValidateThreshold(type, input.Threshold);
        return thresholdError is null
            ? (type, name, null)
            : (type, name, thresholdError);
    }

    private static string? ValidateThreshold(string type, decimal threshold)
        => type switch
        {
            AlertRuleTypes.Oos when threshold is < 1m or > 366m
                => "Порог OOS-дней должен быть от 1 до 366",
            AlertRuleTypes.SalesDrop or AlertRuleTypes.RevenueDrop when threshold is <= 0m or > 1000m
                => "Порог падения должен быть больше 0 и не больше 1000%",
            AlertRuleTypes.DrrHigh when threshold is < 0m or > 1000m
                => "Порог ДРР должен быть от 0 до 1000%",
            AlertRuleTypes.RatingLow when threshold is < 0m or > 5m
                => "Порог рейтинга должен быть от 0 до 5",
            AlertRuleTypes.ReturnsGrowth when threshold is < 0m or > 1000m
                => "Порог роста возвратов должен быть от 0 до 1000%",
            AlertRuleTypes.Fine when threshold is < 0m or > 999_999_999_999_999.99m
                => "Порог штрафов должен быть неотрицательным",
            AlertRuleTypes.SyncFailure when threshold is < 1m or > 1000m
                => "Порог ошибок синхронизации должен быть от 1 до 1000",
            AlertRuleTypes.PriceLow when threshold is <= 0m or > 999_999_999_999_999.99m
                => "Порог цены должен быть больше 0",
            _ => null,
        };

    private static bool InCooldown(AlertRule rule, DateTimeOffset now)
    {
        if (rule.CooldownMinutes <= 0 || rule.LastTriggeredAt is not { } lastTriggered)
        {
            return false;
        }

        var elapsed = now - lastTriggered;
        return elapsed < TimeSpan.FromMinutes(rule.CooldownMinutes);
    }

    private static (DateOnly From, DateOnly To) Period(int windowDays, DateTimeOffset now)
    {
        var to = MoscowTime.Today(now);
        return (to.AddDays(-(windowDays - 1)), to);
    }

    private static string PeriodLabel(DateOnly from, DateOnly to)
        => $"{from.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)}–"
            + to.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);

    private static string Number(decimal value)
        => value.ToString("0.##", CultureInfo.InvariantCulture);

    private static string Percent(decimal value)
        => $"{Number(value)}%";

    private static string Money(decimal value)
    {
        var text = value
            .ToString("N2", CultureInfo.InvariantCulture)
            .Replace(",", " ", StringComparison.Ordinal)
            .Replace(".", ",", StringComparison.Ordinal);
        return $"{text} ₽";
    }

    private sealed record AlertFinding(
        bool Triggered,
        string Title,
        string Message,
        decimal? TriggerValue,
        string? EntityKey)
    {
        public static AlertFinding NotTriggered { get; } = new(false, string.Empty, string.Empty, null, null);
    }
}
