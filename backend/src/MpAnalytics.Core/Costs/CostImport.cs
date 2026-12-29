using System.Text.Json;

namespace MpAnalytics.Core.Costs;

public static class CostImportFormats
{
    public const string Xlsx = "xlsx";
    public const string Csv = "csv";

    public static string? Detect(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return null;
        }

        var lower = fileName.Trim().ToLowerInvariant();
        if (lower.EndsWith(".xlsx", StringComparison.Ordinal))
        {
            return Xlsx;
        }

        if (lower.EndsWith(".csv", StringComparison.Ordinal)
            || lower.EndsWith(".txt", StringComparison.Ordinal))
        {
            return Csv;
        }

        return null;
    }
}

public sealed record CostImportRawRow(
    int RowNumber,
    string? Sku,
    string? Cost,
    string? PackagingCost,
    string? OtherCosts,
    string? EffectiveFrom,
    string? Note);

public interface ICostImportFileReader
{
    IReadOnlyList<CostImportRawRow> Read(byte[] content, string format);

    byte[] CreateTemplate();
}

public sealed class CostImportFileException(string message) : Exception(message);

public sealed record CostImportError(int RowNumber, string? Sku, string Message);

public sealed class CostImport
{
    public const int MaxFileNameLength = 256;
    public const int MaxRows = 5000;
    public const int MaxStoredErrors = 200;
    public const int MaxFileBytes = 2 * 1024 * 1024;
    public const int MaxUncompressedBytes = 20 * 1024 * 1024;
    public const int MaxZipEntries = 1000;
    public const int MaxColumns = 64;
    public const int MaxNoteLength = 500;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private CostImport()
    {
        FileName = string.Empty;
        Format = string.Empty;
    }

    private CostImport(
        Guid id,
        string fileName,
        string format,
        Guid? importedBy,
        int totalRows,
        int createdCount,
        int updatedCount,
        int failedCount,
        string? errorsJson,
        DateTimeOffset createdAt)
    {
        Id = id;
        FileName = fileName;
        Format = format;
        ImportedBy = importedBy;
        TotalRows = totalRows;
        CreatedCount = createdCount;
        UpdatedCount = updatedCount;
        FailedCount = failedCount;
        ErrorsJson = errorsJson;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }

    public Guid WorkspaceId { get; private set; }

    public string FileName { get; private set; }

    public string Format { get; private set; }

    public Guid? ImportedBy { get; private set; }

    public int TotalRows { get; private set; }

    public int CreatedCount { get; private set; }

    public int UpdatedCount { get; private set; }

    public int FailedCount { get; private set; }

    public string? ErrorsJson { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static CostImport Create(
        string fileName,
        string format,
        Guid? importedBy,
        int totalRows,
        int createdCount,
        int updatedCount,
        int failedCount,
        IReadOnlyList<CostImportError> errors,
        DateTimeOffset now)
    {
        var stored = errors.Take(MaxStoredErrors).ToList();
        return new CostImport(
            Guid.CreateVersion7(),
            fileName,
            format,
            importedBy is { } actor && actor != Guid.Empty ? actor : null,
            totalRows,
            createdCount,
            updatedCount,
            failedCount,
            stored.Count == 0 ? null : JsonSerializer.Serialize(stored, JsonOptions),
            now);
    }

    public IReadOnlyList<CostImportError> GetErrors()
    {
        if (string.IsNullOrWhiteSpace(ErrorsJson))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<CostImportError>>(ErrorsJson, JsonOptions) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}

public interface ICostImportRepository
{
    void Add(CostImport import);

    Task<IReadOnlyList<CostImport>> ListRecentAsync(int limit, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public enum CostImportStatus
{
    Imported,
    InvalidFile,
    EmptyFile,
}

public sealed record CostImportOutcome(
    CostImportStatus Status,
    CostImport? Import = null,
    string? Error = null);
