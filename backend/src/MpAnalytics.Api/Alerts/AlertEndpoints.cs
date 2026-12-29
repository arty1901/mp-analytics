using System.Security.Claims;
using MpAnalytics.Api.Audit;
using MpAnalytics.Api.Sync;
using MpAnalytics.Api.Workspaces;
using MpAnalytics.Contracts.Alerts;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Alerts;
using MpAnalytics.Core.Audit;
using MpAnalytics.Core.Auth;
using MpAnalytics.Core.Workspaces;

namespace MpAnalytics.Api.Alerts;

public static partial class AlertEndpoints
{
    public static RouteGroupBuilder MapAlertEndpoints(this RouteGroupBuilder group)
    {
        var alerts = group.MapGroup("/alerts").RequireAuthorization();

        alerts.MapGet("/rules", ListRulesAsync)
            .WithName("ListAlertRules")
            .WithTags("Alerts");
        alerts.MapPost("/rules", CreateRuleAsync)
            .RequireWorkspaceRole(WorkspaceRole.Editor)
            .WithName("CreateAlertRule")
            .WithTags("Alerts");
        alerts.MapPut("/rules/{id:guid}", UpdateRuleAsync)
            .RequireWorkspaceRole(WorkspaceRole.Editor)
            .WithName("UpdateAlertRule")
            .WithTags("Alerts");
        alerts.MapDelete("/rules/{id:guid}", DeleteRuleAsync)
            .RequireWorkspaceRole(WorkspaceRole.Editor)
            .WithName("DeleteAlertRule")
            .WithTags("Alerts");
        alerts.MapPost("/check", CheckAlertsAsync)
            .RequireWorkspaceRole(WorkspaceRole.Editor)
            .WithName("CheckAlerts")
            .WithTags("Alerts");
        alerts.MapGet("/events", ListEventsAsync)
            .WithName("ListAlertEvents")
            .WithTags("Alerts");

        return group;
    }

    private static async Task<IResult> ListRulesAsync(
        AlertService alertService,
        CancellationToken cancellationToken)
    {
        var rules = await alertService.ListRulesAsync(cancellationToken);
        return Results.Ok(rules.Select(AlertResponseMapper.ToResponse).ToList());
    }

    private static async Task<IResult> CreateRuleAsync(
        SaveAlertRuleRequest? request,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        AlertService alertService,
        AuditLogger auditLogger,
        ILogger<AlertLogCategory> logger,
        CancellationToken cancellationToken)
    {
        var input = TryMapInput(request, out var inputError);
        if (input is null)
        {
            return BadRequest(inputError!);
        }

        var actorUserId = GetActorUserId(principal);
        var result = await alertService.CreateRuleAsync(
            input,
            actorUserId,
            cancellationToken);
        if (result.Status == AlertRuleSaveStatus.Invalid)
        {
            return BadRequest(result.Error ?? "Некорректные данные правила");
        }

        var rule = result.Rule!;
        LogRuleCreated(logger, rule.Id, rule.Type);
        await auditLogger.RecordAsync(
            actorUserId,
            AuditActions.AlertRuleCreated,
            httpContext,
            entityType: "alert_rule",
            entityId: rule.Id.ToString(),
            details: $"type={rule.Type}",
            cancellationToken: cancellationToken);
        return Results.Created(
            $"/api/v1/alerts/rules/{rule.Id}",
            AlertResponseMapper.ToResponse(rule));
    }

    private static async Task<IResult> UpdateRuleAsync(
        Guid id,
        SaveAlertRuleRequest? request,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        AlertService alertService,
        AuditLogger auditLogger,
        ILogger<AlertLogCategory> logger,
        CancellationToken cancellationToken)
    {
        var input = TryMapInput(request, out var inputError);
        if (input is null)
        {
            return BadRequest(inputError!);
        }

        var result = await alertService.UpdateRuleAsync(id, input, cancellationToken);
        switch (result.Status)
        {
            case AlertRuleSaveStatus.Updated:
                var rule = result.Rule!;
                LogRuleUpdated(logger, rule.Id, rule.Type);
                await auditLogger.RecordAsync(
                    GetActorUserId(principal),
                    AuditActions.AlertRuleUpdated,
                    httpContext,
                    entityType: "alert_rule",
                    entityId: rule.Id.ToString(),
                    details: $"type={rule.Type}",
                    cancellationToken: cancellationToken);
                return Results.Ok(AlertResponseMapper.ToResponse(rule));
            case AlertRuleSaveStatus.NotFound:
                return NotFound();
            default:
                return BadRequest(result.Error ?? "Некорректные данные правила");
        }
    }

    private static async Task<IResult> DeleteRuleAsync(
        Guid id,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        AlertService alertService,
        AuditLogger auditLogger,
        ILogger<AlertLogCategory> logger,
        CancellationToken cancellationToken)
    {
        var deleted = await alertService.DeleteRuleAsync(id, cancellationToken);
        if (!deleted)
        {
            return NotFound();
        }

        LogRuleDeleted(logger, id);
        await auditLogger.RecordAsync(
            GetActorUserId(principal),
            AuditActions.AlertRuleDeleted,
            httpContext,
            entityType: "alert_rule",
            entityId: id.ToString(),
            cancellationToken: cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> CheckAlertsAsync(
        AlertCheckRunner runner,
        ILogger<AlertLogCategory> logger,
        CancellationToken cancellationToken)
    {
        var outcome = await runner.TryCheckAsync(cancellationToken);
        if (!outcome.Started)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Проверка алертов уже выполняется");
        }

        var summary = outcome.Summary!;
        LogAlertsChecked(
            logger,
            summary.RulesChecked,
            summary.Triggered,
            summary.Delivered,
            summary.Skipped,
            summary.Errors);
        return Results.Ok(new AlertCheckResponse(
            summary.RulesChecked,
            summary.Triggered,
            summary.Delivered,
            summary.Skipped,
            summary.Errors,
            outcome.CheckedAt,
            summary.Events.Select(AlertResponseMapper.ToResponse).ToList()));
    }

    private static async Task<IResult> ListEventsAsync(
        int? limit,
        AlertService alertService,
        CancellationToken cancellationToken)
    {
        var events = await alertService.ListEventsAsync(limit, cancellationToken);
        return Results.Ok(events.Select(AlertResponseMapper.ToResponse).ToList());
    }

    private static AlertRuleInput? TryMapInput(SaveAlertRuleRequest? request, out string? error)
    {
        error = null;
        if (request is null)
        {
            error = "Некорректные данные правила";
            return null;
        }

        if (!TryParseOptionalMarketplace(request.Marketplace, out var marketplace))
        {
            error = "Неизвестный маркетплейс";
            return null;
        }

        return new AlertRuleInput(
            request.Type,
            request.Name,
            marketplace,
            request.IsEnabled,
            request.Threshold,
            request.WindowDays,
            request.CooldownMinutes,
            request.ChatId);
    }

    private static bool TryParseOptionalMarketplace(string? value, out Marketplace? marketplace)
    {
        marketplace = null;
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        switch (value.Trim().ToLowerInvariant())
        {
            case "wb":
                marketplace = Marketplace.Wb;
                return true;
            case "ozon":
                marketplace = Marketplace.Ozon;
                return true;
            default:
                return false;
        }
    }

    private static Guid? GetActorUserId(ClaimsPrincipal principal)
    {
        var subject = principal.FindFirst(JwtClaimNames.Subject)?.Value;
        return Guid.TryParse(subject, out var userId) && userId != Guid.Empty ? userId : null;
    }

    private static IResult BadRequest(string title)
        => Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: title);

    private static IResult NotFound()
        => Results.Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: "Правило алертов не найдено");

    [LoggerMessage(EventId = 2150, Level = LogLevel.Information,
        Message = "Alert rule created: id={RuleId}, type={Type}")]
    private static partial void LogRuleCreated(ILogger logger, Guid ruleId, string type);

    [LoggerMessage(EventId = 2151, Level = LogLevel.Information,
        Message = "Alert rule updated: id={RuleId}, type={Type}")]
    private static partial void LogRuleUpdated(ILogger logger, Guid ruleId, string type);

    [LoggerMessage(EventId = 2152, Level = LogLevel.Information,
        Message = "Alert rule deleted: id={RuleId}")]
    private static partial void LogRuleDeleted(ILogger logger, Guid ruleId);

    [LoggerMessage(EventId = 2153, Level = LogLevel.Information,
        Message = "Alerts checked: rules={RulesChecked}, triggered={Triggered}, delivered={Delivered}, skipped={Skipped}, errors={Errors}")]
    private static partial void LogAlertsChecked(
        ILogger logger,
        int rulesChecked,
        int triggered,
        int delivered,
        int skipped,
        int errors);
}

internal static class AlertResponseMapper
{
    public static AlertRuleResponse ToResponse(AlertRule rule)
        => new(
            rule.Id,
            rule.Type,
            AlertRuleTypes.Label(rule.Type),
            rule.Name,
            rule.Marketplace is { } marketplace
                ? SyncResponseMapper.ToApiValue(marketplace)
                : null,
            rule.IsEnabled,
            rule.Threshold,
            rule.WindowDays,
            rule.CooldownMinutes,
            rule.ChatId,
            rule.LastTriggeredAt,
            rule.CreatedBy,
            rule.CreatedAt,
            rule.UpdatedAt);

    public static AlertEventResponse ToResponse(AlertEvent alertEvent)
        => new(
            alertEvent.Id,
            alertEvent.RuleId,
            alertEvent.Type,
            AlertRuleTypes.Label(alertEvent.Type),
            alertEvent.Severity,
            alertEvent.Marketplace is { } marketplace
                ? SyncResponseMapper.ToApiValue(marketplace)
                : null,
            alertEvent.Title,
            alertEvent.Message,
            alertEvent.TriggerValue,
            alertEvent.ThresholdValue,
            alertEvent.EntityKey,
            alertEvent.TriggeredAt,
            alertEvent.DeliveredAt,
            alertEvent.DeliveryError);
}

internal sealed class AlertLogCategory;
