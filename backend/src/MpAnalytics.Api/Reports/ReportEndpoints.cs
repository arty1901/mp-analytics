using System.Security.Claims;
using MpAnalytics.Api.Sync;
using MpAnalytics.Api.Workspaces;
using MpAnalytics.Contracts.Reports;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Auth;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Core.Reports;
using MpAnalytics.Core.Workspaces;

namespace MpAnalytics.Api.Reports;

public static partial class ReportEndpoints
{
    private const int ListLimit = 50;

    public static RouteGroupBuilder MapReportEndpoints(this RouteGroupBuilder group)
    {
        var reports = group.MapGroup("/reports").RequireAuthorization();

        reports.MapPost("/", CreateReportAsync)
            .RequireWorkspaceRole(WorkspaceRole.Editor)
            .WithName("CreateReport")
            .WithTags("Reports");
        reports.MapGet("/", ListReportsAsync)
            .WithName("ListReports")
            .WithTags("Reports");
        reports.MapGet("/{id:guid}", GetReportAsync)
            .WithName("GetReport")
            .WithTags("Reports");

        return group;
    }

    private static async Task<IResult> CreateReportAsync(
        CreateReportRequest? request,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        ReportService reportService,
        IWorkspaceContext workspaceContext,
        TimeProvider timeProvider,
        ILogger<ReportLogCategory> logger,
        CancellationToken cancellationToken)
    {
        if (!workspaceContext.IsScoped || workspaceContext.WorkspaceId is not { } workspaceId)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Не указано рабочее пространство",
                extensions: new Dictionary<string, object?> { ["code"] = "workspace_required" });
        }

        var today = MoscowTime.Today(timeProvider.GetUtcNow());
        var toDate = today;
        if (!string.IsNullOrWhiteSpace(request?.DateTo)
            && !MetricsValidation.TryParseDate(request.DateTo, out toDate))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Некорректная дата");
        }

        if (toDate < MetricsValidation.MinSupportedDate
            || toDate > MetricsValidation.MaxSupportedDate)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Некорректный период");
        }

        var fromDate = toDate.AddDays(-(MetricsLimits.DefaultPeriodDays - 1));
        if (!string.IsNullOrWhiteSpace(request?.DateFrom)
            && !MetricsValidation.TryParseDate(request.DateFrom, out fromDate))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Некорректная дата");
        }

        Marketplace? marketplace = null;
        if (!string.IsNullOrWhiteSpace(request?.Marketplace))
        {
            if (!SyncResponseMapper.TryParseMarketplace(request.Marketplace, out var parsedMarketplace))
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Неизвестный маркетплейс");
            }

            marketplace = parsedMarketplace;
        }

        var periodError = MetricsValidation.ValidatePeriod(fromDate, toDate);
        if (periodError is not null)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: periodError);
        }

        var actorUserId = GetActorUserId(principal);
        var result = await reportService.CreateAsync(
            new ReportCreateRequest(
                request?.Type,
                marketplace,
                fromDate,
                toDate,
                actorUserId,
                NotifyChatId: null,
                request?.Category,
                request?.Sku,
                request?.Warehouse,
                request?.Campaign,
                CorrelationId: httpContext.TraceIdentifier,
                AuditSource: "api",
                WorkspaceId: workspaceId),
            cancellationToken);
        switch (result.Status)
        {
            case ReportCreateStatus.Created:
                var job = result.Job!;
                var marketplaceValue = marketplace is { } selected
                    ? SyncResponseMapper.ToApiValue(selected)
                    : "all";
                LogReportQueued(
                    logger,
                    job.Id,
                    job.Type,
                    job.PeriodFrom,
                    job.PeriodTo,
                    marketplaceValue);
                return Results.Accepted(
                    $"/api/v1/reports/{job.Id}",
                    ReportResponseMapper.ToResponse(job, reportService.GetDownloadUrl(job)));
            case ReportCreateStatus.InvalidType:
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Неизвестный тип отчёта");
            case ReportCreateStatus.InvalidFilter:
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Слишком длинное значение фильтра");
            case ReportCreateStatus.QueueUnavailable:
                return Results.Problem(
                    statusCode: StatusCodes.Status503ServiceUnavailable,
                    title: "Очередь отчётов недоступна");
            case ReportCreateStatus.WorkspaceRequired:
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Не указано рабочее пространство",
                    extensions: new Dictionary<string, object?> { ["code"] = "workspace_required" });
            default:
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Некорректный период");
        }
    }

    private static async Task<IResult> ListReportsAsync(
        ReportService reportService,
        CancellationToken cancellationToken)
    {
        var jobs = await reportService.ListAsync(ListLimit, cancellationToken);
        return Results.Ok(jobs
            .Select(job => ReportResponseMapper.ToResponse(job, downloadUrl: null))
            .ToList());
    }

    private static async Task<IResult> GetReportAsync(
        Guid id,
        ReportService reportService,
        CancellationToken cancellationToken)
    {
        var job = await reportService.GetAsync(id, cancellationToken);
        if (job is null)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Отчёт не найден");
        }

        return Results.Ok(ReportResponseMapper.ToResponse(job, reportService.GetDownloadUrl(job)));
    }

    private static Guid? GetActorUserId(ClaimsPrincipal principal)
    {
        var subject = principal.FindFirst(JwtClaimNames.Subject)?.Value;
        return Guid.TryParse(subject, out var userId) && userId != Guid.Empty ? userId : null;
    }

    [LoggerMessage(EventId = 2090, Level = LogLevel.Information,
        Message = "Report queued: id={ReportId}, type={Type}, from={From}, to={To}, marketplace={Marketplace}")]
    private static partial void LogReportQueued(
        ILogger logger,
        Guid reportId,
        string type,
        DateOnly from,
        DateOnly to,
        string marketplace);
}

internal sealed class ReportLogCategory;

internal static class ReportResponseMapper
{
    public static ReportJobResponse ToResponse(ReportJob job, string? downloadUrl)
        => new(
            job.Id,
            job.Type,
            job.Marketplace is { } marketplace
                ? SyncResponseMapper.ToApiValue(marketplace)
                : null,
            job.PeriodFrom,
            job.PeriodTo,
            ToApiValue(job.Status),
            job.FileName,
            job.SizeBytes,
            downloadUrl,
            job.Error,
            job.RequestedBy,
            job.CreatedAt,
            job.StartedAt,
            job.CompletedAt,
            job.ExpiresAt,
            job.DeliveredAt,
            job.DeliveryError,
            job.Category,
            job.Sku,
            job.Warehouse,
            job.Campaign);

    public static string ToApiValue(ReportStatus status)
        => status switch
        {
            ReportStatus.Queued => "queued",
            ReportStatus.Running => "running",
            ReportStatus.Succeeded => "succeeded",
            ReportStatus.Failed => "failed",
            ReportStatus.Expired => "expired",
            _ => throw new InvalidOperationException($"Unknown report status '{status}'."),
        };
}
