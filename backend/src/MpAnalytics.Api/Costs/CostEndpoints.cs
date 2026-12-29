using System.Globalization;
using System.Security.Claims;
using MpAnalytics.Api.Audit;
using MpAnalytics.Api.Workspaces;
using MpAnalytics.Contracts.Costs;
using MpAnalytics.Core.Audit;
using MpAnalytics.Core.Auth;
using MpAnalytics.Core.Costs;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Core.Workspaces;

namespace MpAnalytics.Api.Costs;

public static partial class CostEndpoints
{
    private const string DateFormat = "yyyy-MM-dd";
    private const string XlsxContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public static RouteGroupBuilder MapCostEndpoints(this RouteGroupBuilder group)
    {
        var costs = group.MapGroup("/costs").RequireAuthorization();

        costs.MapGet("/", GetCurrentCostsAsync)
            .WithName("GetCurrentCosts")
            .WithTags("Costs");
        costs.MapPost("/import", ImportCostsAsync)
            .RequireWorkspaceRole(WorkspaceRole.Editor)
            .WithName("ImportCosts")
            .WithTags("Costs");
        costs.MapGet("/imports", ListCostImportsAsync)
            .WithName("ListCostImports")
            .WithTags("Costs");
        costs.MapGet("/import/template", DownloadCostTemplate)
            .WithName("DownloadCostTemplate")
            .WithTags("Costs");
        costs.MapGet("/{sku}", GetCostSkuAsync)
            .WithName("GetCostSku")
            .WithTags("Costs");
        costs.MapPut("/{sku}", SetCostAsync)
            .RequireWorkspaceRole(WorkspaceRole.Editor)
            .WithName("SetCost")
            .WithTags("Costs");

        return group;
    }

    private static async Task<IResult> ImportCostsAsync(
        ImportCostsRequest? request,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CostImportService importService,
        AuditLogger auditLogger,
        ILogger<CostLogCategory> logger,
        CancellationToken cancellationToken)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.ContentBase64))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Не указан файл");
        }

        byte[] content;
        try
        {
            content = Convert.FromBase64String(request.ContentBase64);
        }
        catch (FormatException)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Некорректное содержимое файла");
        }

        var outcome = await importService.ImportAsync(
            request.FileName,
            content,
            GetActorUserId(principal),
            cancellationToken);
        if (outcome.Status != CostImportStatus.Imported)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: outcome.Error ?? "Некорректный файл");
        }

        var import = outcome.Import!;
        LogCostsImported(
            logger,
            import.Id,
            import.Format,
            import.TotalRows,
            import.CreatedCount,
            import.UpdatedCount,
            import.FailedCount);
        await auditLogger.RecordAsync(
            GetActorUserId(principal),
            AuditActions.CostsImported,
            httpContext,
            entityType: "cost_import",
            entityId: import.Id.ToString(),
            details: $"rows={import.TotalRows};created={import.CreatedCount};updated={import.UpdatedCount};failed={import.FailedCount}",
            cancellationToken: cancellationToken);
        return Results.Ok(CostImportResponseMapper.ToResponse(import));
    }

    private static async Task<IResult> ListCostImportsAsync(
        int? limit,
        CostImportService importService,
        CancellationToken cancellationToken)
    {
        var imports = await importService.ListImportsAsync(limit, cancellationToken);
        return Results.Ok(imports.Select(CostImportResponseMapper.ToResponse).ToList());
    }

    private static IResult DownloadCostTemplate(ICostImportFileReader fileReader)
        => Results.File(
            fileReader.CreateTemplate(),
            XlsxContentType,
            "cost-import-template.xlsx");

    private static async Task<IResult> GetCurrentCostsAsync(
        string? effectiveOn,
        CostHistoryService costService,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        DateOnly date;
        if (string.IsNullOrWhiteSpace(effectiveOn))
        {
            date = MoscowTime.Today(timeProvider.GetUtcNow());
        }
        else if (!DateOnly.TryParseExact(
            effectiveOn.Trim(),
            DateFormat,
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out date))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Некорректная дата");
        }

        var costs = await costService.GetCurrentAsync(date, cancellationToken);
        return Results.Ok(costs.Select(CostResponseMapper.ToResponse).ToList());
    }

    private static async Task<IResult> GetCostSkuAsync(
        string sku,
        CostHistoryService costService,
        CancellationToken cancellationToken)
    {
        var view = await costService.GetSkuAsync(sku, cancellationToken);
        if (view is null)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Себестоимость не найдена");
        }

        return Results.Ok(new CostSkuResponse(
            view.Sku,
            view.Current is null ? null : CostResponseMapper.ToResponse(view.Current),
            view.History.Select(CostResponseMapper.ToResponse).ToList()));
    }

    private static async Task<IResult> SetCostAsync(
        string sku,
        SetCostRequest? request,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CostHistoryService costService,
        AuditLogger auditLogger,
        ILogger<CostLogCategory> logger,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Некорректные данные себестоимости");
        }

        var actorUserId = GetActorUserId(principal);
        var result = await costService.SetCostAsync(
            sku,
            request.Cost,
            request.PackagingCost,
            request.OtherCosts,
            request.EffectiveFrom,
            request.Note,
            actorUserId,
            cancellationToken);
        switch (result.Status)
        {
            case CostUpdateStatus.Updated:
                var cost = result.Cost!;
                LogCostUpdated(logger, cost.Sku, cost.EffectiveFrom);
                await auditLogger.RecordAsync(
                    actorUserId,
                    AuditActions.CostUpdated,
                    httpContext,
                    entityType: "sku",
                    entityId: cost.Sku,
                    cancellationToken: cancellationToken);
                return Results.Ok(CostResponseMapper.ToResponse(cost));
            case CostUpdateStatus.EmptySku:
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Не указан SKU");
            default:
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Некорректные данные себестоимости");
        }
    }

    private static Guid? GetActorUserId(ClaimsPrincipal principal)
    {
        var subject = principal.FindFirst(JwtClaimNames.Subject)?.Value;
        return Guid.TryParse(subject, out var userId) && userId != Guid.Empty ? userId : null;
    }

    [LoggerMessage(EventId = 2070, Level = LogLevel.Information,
        Message = "Cost updated: sku={Sku}, effectiveFrom={EffectiveFrom}")]
    private static partial void LogCostUpdated(ILogger logger, string sku, DateOnly effectiveFrom);

    [LoggerMessage(EventId = 2071, Level = LogLevel.Information,
        Message = "Costs imported: id={ImportId}, format={Format}, total={TotalRows}, created={Created}, updated={Updated}, failed={Failed}")]
    private static partial void LogCostsImported(
        ILogger logger,
        Guid importId,
        string format,
        int totalRows,
        int created,
        int updated,
        int failed);
}

internal static class CostResponseMapper
{
    public static CostHistoryResponse ToResponse(CostHistory cost)
        => new(
            cost.Id,
            cost.Sku,
            cost.Cost,
            cost.PackagingCost,
            cost.OtherCosts,
            cost.TotalUnitCost,
            cost.EffectiveFrom,
            cost.Note,
            cost.CreatedBy,
            cost.CreatedAt,
            cost.UpdatedAt);
}

internal static class CostImportResponseMapper
{
    public static CostImportResponse ToResponse(CostImport import)
        => new(
            import.Id,
            import.FileName,
            import.Format,
            import.ImportedBy,
            import.TotalRows,
            import.CreatedCount,
            import.UpdatedCount,
            import.FailedCount,
            import.GetErrors()
                .Select(error => new CostImportErrorResponse(
                    error.RowNumber,
                    error.Sku,
                    error.Message))
                .ToList(),
            import.CreatedAt);
}

internal sealed class CostLogCategory;
