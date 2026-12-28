using MpAnalytics.Core.Accounts;

namespace MpAnalytics.Core.Metrics;

public sealed record OrderLineFact(
    DateTimeOffset OrderedAt,
    decimal FinishedPrice,
    int Quantity,
    bool IsCanceled,
    string OrderNumber,
    Marketplace Marketplace,
    Guid ProductId,
    string? VendorCode,
    Guid? OrderId = null)
{
    public string DedupeKey => OrderId is { } id
        ? $"order:{id}"
        : $"number:{Marketplace}:{OrderNumber}";
}

public sealed record SaleLineFact(
    DateTimeOffset SoldAt,
    decimal FinishedPrice,
    int Quantity,
    bool IsStorno,
    Marketplace Marketplace,
    Guid ProductId,
    string? VendorCode);

public sealed record ProductFact(
    Guid Id,
    Marketplace Marketplace,
    string ExternalId,
    string? VendorCode,
    string? Title,
    string? Category);

public sealed record CostFact(
    string Sku,
    DateOnly EffectiveFrom,
    decimal Cost,
    decimal PackagingCost,
    decimal OtherCosts)
{
    public decimal TotalUnitCost => Cost + PackagingCost + OtherCosts;
}

public sealed record MetricsFacts(
    IReadOnlyList<OrderLineFact> OrderLines,
    IReadOnlyList<SaleLineFact> SaleLines,
    IReadOnlyList<ProductFact> Products,
    IReadOnlyList<CostFact> Costs);
