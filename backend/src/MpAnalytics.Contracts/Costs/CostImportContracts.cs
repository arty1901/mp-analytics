namespace MpAnalytics.Contracts.Costs;

public sealed record ImportCostsRequest(string? FileName, string? ContentBase64);

public sealed record CostImportErrorResponse(int RowNumber, string? Sku, string Message);

public sealed record CostImportResponse(
    Guid Id,
    string FileName,
    string Format,
    Guid? ImportedBy,
    int TotalRows,
    int CreatedCount,
    int UpdatedCount,
    int FailedCount,
    IReadOnlyList<CostImportErrorResponse> Errors,
    DateTimeOffset CreatedAt);
