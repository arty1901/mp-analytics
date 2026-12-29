using System.Security.Claims;
using MpAnalytics.Api.Audit;
using MpAnalytics.Api.Workspaces;
using MpAnalytics.Contracts.Catalog;
using MpAnalytics.Core.Audit;
using MpAnalytics.Core.Auth;
using MpAnalytics.Core.Catalog;
using MpAnalytics.Core.Workspaces;

namespace MpAnalytics.Api.Catalog;

public static partial class CatalogEndpoints
{
    public static RouteGroupBuilder MapCatalogEndpoints(this RouteGroupBuilder group)
    {
        var catalog = group.MapGroup("/catalog").RequireAuthorization();

        catalog.MapGet("/links", GetLinksAsync)
            .WithName("GetCatalogLinks")
            .WithTags("Catalog");
        catalog.MapGet("/links/{linkId:guid}", GetLinkAsync)
            .WithName("GetCatalogLink")
            .WithTags("Catalog");
        catalog.MapGet("/links/{linkId:guid}/history", GetHistoryAsync)
            .WithName("GetCatalogLinkHistory")
            .WithTags("Catalog");
        catalog.MapPost("/links", CreateLinkAsync)
            .RequireWorkspaceRole(WorkspaceRole.Editor)
            .WithName("CreateCatalogLink")
            .WithTags("Catalog");
        catalog.MapPost("/links/{linkId:guid}/confirm", ConfirmLinkAsync)
            .RequireWorkspaceRole(WorkspaceRole.Editor)
            .WithName("ConfirmCatalogLink")
            .WithTags("Catalog");
        catalog.MapDelete("/links/{linkId:guid}", UnlinkAsync)
            .RequireWorkspaceRole(WorkspaceRole.Editor)
            .WithName("UnlinkCatalogLink")
            .WithTags("Catalog");
        catalog.MapPost("/auto-match", AutoMatchAsync)
            .RequireWorkspaceRole(WorkspaceRole.Editor)
            .WithName("AutoMatchCatalog")
            .WithTags("Catalog");
        catalog.MapGet("/unmatched", GetUnmatchedAsync)
            .WithName("GetUnmatchedCatalogProducts")
            .WithTags("Catalog");

        return group;
    }

    private static async Task<IResult> GetLinksAsync(
        string? status,
        ProductCatalogService catalog,
        CancellationToken cancellationToken)
    {
        if (!CatalogResponseMapper.TryParseStatus(status, out var parsedStatus))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Неизвестный статус привязки");
        }

        var links = await catalog.GetLinksAsync(parsedStatus, cancellationToken);
        return Results.Ok(links.Select(CatalogResponseMapper.ToResponse).ToList());
    }

    private static async Task<IResult> GetLinkAsync(
        Guid linkId,
        ProductCatalogService catalog,
        CancellationToken cancellationToken)
    {
        var link = await catalog.GetLinkAsync(linkId, cancellationToken);
        return link is null
            ? Results.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Привязка не найдена")
            : Results.Ok(CatalogResponseMapper.ToResponse(link));
    }

    private static async Task<IResult> GetHistoryAsync(
        Guid linkId,
        ProductCatalogService catalog,
        CancellationToken cancellationToken)
    {
        var result = await catalog.GetHistoryAsync(linkId, cancellationToken);
        if (!result.Found)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Привязка не найдена");
        }

        return Results.Ok(result.History.Select(CatalogResponseMapper.ToResponse).ToList());
    }

    private static async Task<IResult> CreateLinkAsync(
        CreateCatalogLinkRequest? request,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        ProductCatalogService catalog,
        AuditLogger auditLogger,
        ILogger<CatalogLogCategory> logger,
        CancellationToken cancellationToken)
    {
        var actorUserId = GetActorUserId(principal);
        var result = request is null
            ? new ProductLinkOperationResult(ProductLinkOperationStatus.InvalidPair)
            : await catalog.LinkManuallyAsync(
                request.WbProductId,
                request.OzonProductId,
                actorUserId,
                cancellationToken);

        switch (result.Status)
        {
            case ProductLinkOperationStatus.Success:
                var link = result.Link!;
                LogManualLinkCreated(
                    logger,
                    link.Id,
                    link.WbProduct.Id,
                    link.OzonProduct.Id,
                    actorUserId);
                await auditLogger.RecordAsync(
                    actorUserId,
                    AuditActions.CatalogLinkCreated,
                    httpContext,
                    entityType: "product_link",
                    entityId: link.Id.ToString(),
                    details: $"wb={link.WbProduct.Id};ozon={link.OzonProduct.Id}",
                    cancellationToken: cancellationToken);
                return Results.Created(
                    $"/api/v1/catalog/links/{link.Id}",
                    CatalogResponseMapper.ToResponse(link));
            case ProductLinkOperationStatus.NotFound:
                return Results.Problem(
                    statusCode: StatusCodes.Status404NotFound,
                    title: "Товар не найден");
            case ProductLinkOperationStatus.InvalidPair:
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Некорректная пара товаров");
            default:
                return Results.Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    title: "Товар уже привязан");
        }
    }

    private static async Task<IResult> ConfirmLinkAsync(
        Guid linkId,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        ProductCatalogService catalog,
        AuditLogger auditLogger,
        ILogger<CatalogLogCategory> logger,
        CancellationToken cancellationToken)
    {
        var actorUserId = GetActorUserId(principal);
        var result = await catalog.ConfirmLinkAsync(linkId, actorUserId, cancellationToken);
        switch (result.Status)
        {
            case ProductLinkOperationStatus.Success:
                LogLinkConfirmed(logger, linkId, actorUserId);
                await auditLogger.RecordAsync(
                    actorUserId,
                    AuditActions.CatalogLinkConfirmed,
                    httpContext,
                    entityType: "product_link",
                    entityId: linkId.ToString(),
                    cancellationToken: cancellationToken);
                return Results.Ok(CatalogResponseMapper.ToResponse(result.Link!));
            case ProductLinkOperationStatus.NotFound:
                return Results.Problem(
                    statusCode: StatusCodes.Status404NotFound,
                    title: "Привязка не найдена");
            default:
                return Results.Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    title: "Привязку нельзя подтвердить");
        }
    }

    private static async Task<IResult> UnlinkAsync(
        Guid linkId,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        ProductCatalogService catalog,
        AuditLogger auditLogger,
        ILogger<CatalogLogCategory> logger,
        CancellationToken cancellationToken)
    {
        var actorUserId = GetActorUserId(principal);
        var result = await catalog.UnlinkAsync(linkId, actorUserId, cancellationToken);
        if (result.Status == ProductLinkOperationStatus.NotFound)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Привязка не найдена");
        }

        LogLinkUnlinked(logger, linkId, actorUserId);
        await auditLogger.RecordAsync(
            actorUserId,
            AuditActions.CatalogLinkUnlinked,
            httpContext,
            entityType: "product_link",
            entityId: linkId.ToString(),
            cancellationToken: cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> AutoMatchAsync(
        ClaimsPrincipal principal,
        HttpContext httpContext,
        ProductCatalogService catalog,
        AuditLogger auditLogger,
        ILogger<CatalogLogCategory> logger,
        CancellationToken cancellationToken)
    {
        var result = await catalog.AutoMatchAsync(cancellationToken);
        LogAutoMatch(
            logger,
            result.Suggested,
            result.AmbiguousSkipped,
            result.DismissedSkipped);
        await auditLogger.RecordAsync(
            GetActorUserId(principal),
            AuditActions.CatalogAutoMatched,
            httpContext,
            entityType: "catalog",
            details: $"suggested={result.Suggested};ambiguous={result.AmbiguousSkipped};dismissed={result.DismissedSkipped}",
            cancellationToken: cancellationToken);
        return Results.Ok(new AutoMatchResponse(
            result.Suggested,
            result.AmbiguousSkipped,
            result.DismissedSkipped));
    }

    private static async Task<IResult> GetUnmatchedAsync(
        ProductCatalogService catalog,
        CancellationToken cancellationToken)
    {
        var unmatched = await catalog.GetUnmatchedAsync(cancellationToken);
        return Results.Ok(new UnmatchedProductsResponse(
            unmatched.Wb.Select(CatalogResponseMapper.ToResponse).ToList(),
            unmatched.Ozon.Select(CatalogResponseMapper.ToResponse).ToList()));
    }

    private static Guid? GetActorUserId(ClaimsPrincipal principal)
    {
        var subject = principal.FindFirst(JwtClaimNames.Subject)?.Value;
        return Guid.TryParse(subject, out var userId) && userId != Guid.Empty ? userId : null;
    }

    [LoggerMessage(EventId = 2060, Level = LogLevel.Information,
        Message = "Catalog link {LinkId} created manually: wb={WbProductId}, ozon={OzonProductId}, actor={ActorUserId}")]
    private static partial void LogManualLinkCreated(
        ILogger logger,
        Guid linkId,
        Guid wbProductId,
        Guid ozonProductId,
        Guid? actorUserId);

    [LoggerMessage(EventId = 2061, Level = LogLevel.Information,
        Message = "Catalog link {LinkId} confirmed by {ActorUserId}")]
    private static partial void LogLinkConfirmed(ILogger logger, Guid linkId, Guid? actorUserId);

    [LoggerMessage(EventId = 2062, Level = LogLevel.Information,
        Message = "Catalog link {LinkId} unlinked by {ActorUserId}")]
    private static partial void LogLinkUnlinked(ILogger logger, Guid linkId, Guid? actorUserId);

    [LoggerMessage(EventId = 2063, Level = LogLevel.Information,
        Message = "Catalog auto-match finished: suggested={Suggested}, ambiguous={Ambiguous}, dismissed={Dismissed}")]
    private static partial void LogAutoMatch(
        ILogger logger,
        int suggested,
        int ambiguous,
        int dismissed);
}

internal sealed class CatalogLogCategory;
