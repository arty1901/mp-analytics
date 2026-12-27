using System.Globalization;
using System.Security.Claims;
using MpAnalytics.Contracts.Costs;
using MpAnalytics.Core.Auth;
using MpAnalytics.Core.Costs;

namespace MpAnalytics.Api.Costs;

public static partial class CostEndpoints
{
    private const string DateFormat = "yyyy-MM-dd";

    public static RouteGroupBuilder MapCostEndpoints(this RouteGroupBuilder group)
    {
        var costs = group.MapGroup("/costs").RequireAuthorization();

        costs.MapGet("/", GetCurrentCostsAsync)
            .WithName("GetCurrentCosts")
            .WithTags("Costs");
        costs.MapGet("/{sku}", GetCostSkuAsync)
            .WithName("GetCostSku")
            .WithTags("Costs");
        costs.MapPut("/{sku}", SetCostAsync)
            .WithName("SetCost")
            .WithTags("Costs");

        return group;
    }

    private static async Task<IResult> GetCurrentCostsAsync(
        string? effectiveOn,
        CostHistoryService costService,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        DateOnly date;
        if (string.IsNullOrWhiteSpace(effectiveOn))
        {
            date = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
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
        CostHistoryService costService,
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

internal sealed class CostLogCategory;
