namespace MpAnalytics.Contracts.Costs;

public sealed record SetCostRequest(
    decimal Cost,
    decimal PackagingCost,
    decimal OtherCosts,
    DateOnly? EffectiveFrom,
    string? Note);

public sealed record CostHistoryResponse(
    Guid Id,
    string Sku,
    decimal Cost,
    decimal PackagingCost,
    decimal OtherCosts,
    decimal TotalUnitCost,
    DateOnly EffectiveFrom,
    string? Note,
    Guid? CreatedBy,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt);

public sealed record CostSkuResponse(
    string Sku,
    CostHistoryResponse? Current,
    IReadOnlyList<CostHistoryResponse> History);
