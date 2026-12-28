using System.Globalization;
using MpAnalytics.Core.Metrics;

namespace MpAnalytics.Core.Costs;

public sealed class CostImportService(
    ICostHistoryRepository costHistoryRepository,
    ICostImportRepository importRepository,
    ICostImportFileReader fileReader,
    TimeProvider timeProvider)
{
    public const int DefaultImportsLimit = 20;
    public const int MaxImportsLimit = 50;

    private static readonly string[] DateFormats =
    [
        "yyyy-MM-dd",
        "dd.MM.yyyy",
        "dd/MM/yyyy",
        "yyyy.MM.dd",
        "dd-MM-yyyy",
    ];

    public async Task<CostImportOutcome> ImportAsync(
        string? fileName,
        byte[]? content,
        Guid? actorUserId,
        CancellationToken cancellationToken)
    {
        var normalizedName = NormalizeFileName(fileName);
        if (normalizedName is null)
        {
            return new CostImportOutcome(CostImportStatus.InvalidFile, Error: "Укажите имя файла");
        }

        var format = CostImportFormats.Detect(normalizedName);
        if (format is null)
        {
            return new CostImportOutcome(
                CostImportStatus.InvalidFile,
                Error: "Поддерживаются файлы XLSX и CSV");
        }

        if (content is null || content.Length == 0)
        {
            return new CostImportOutcome(CostImportStatus.EmptyFile, Error: "Файл пуст");
        }

        if (content.Length > CostImport.MaxFileBytes)
        {
            return new CostImportOutcome(
                CostImportStatus.InvalidFile,
                Error: "Файл больше 2 МБ");
        }

        IReadOnlyList<CostImportRawRow> rawRows;
        try
        {
            rawRows = fileReader.Read(content, format);
        }
        catch (CostImportFileException exception)
        {
            return new CostImportOutcome(CostImportStatus.InvalidFile, Error: exception.Message);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return new CostImportOutcome(
                CostImportStatus.InvalidFile,
                Error: "Не удалось прочитать файл");
        }

        if (rawRows.Count == 0)
        {
            return new CostImportOutcome(CostImportStatus.EmptyFile, Error: "В файле нет строк с себестоимостью");
        }

        if (rawRows.Count > CostImport.MaxRows)
        {
            return new CostImportOutcome(
                CostImportStatus.InvalidFile,
                Error: $"В файле больше {CostImport.MaxRows} строк");
        }

        var now = timeProvider.GetUtcNow();
        var today = MoscowTime.ToDate(now);
        var created = 0;
        var updated = 0;
        var errors = new List<CostImportError>();
        var parsedRows = new List<ParsedRow>();
        foreach (var row in rawRows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var parsed = ParseRow(row, today);
            if (parsed.Error is not null)
            {
                errors.Add(new CostImportError(row.RowNumber, Truncate(row.Sku, 128), parsed.Error));
            }
            else
            {
                parsedRows.Add(parsed);
            }
        }

        var skus = parsedRows
            .Select(row => row.Sku!)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var existingRows = skus.Count == 0
            ? []
            : await costHistoryRepository.GetBySkusAsync(skus, cancellationToken);
        var existingByKey = existingRows.ToDictionary(
            row => (row.Sku, row.EffectiveFrom));
        var tracked = new Dictionary<(string Sku, DateOnly EffectiveFrom), CostHistory>();
        foreach (var parsed in parsedRows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var key = (parsed.Sku!, parsed.EffectiveFrom);
            if (tracked.TryGetValue(key, out var inFile))
            {
                inFile.Update(parsed.Cost, parsed.PackagingCost, parsed.OtherCosts, parsed.Note, now);
                updated++;
                continue;
            }

            if (existingByKey.TryGetValue(key, out var existing))
            {
                existing.Update(parsed.Cost, parsed.PackagingCost, parsed.OtherCosts, parsed.Note, now);
                tracked[key] = existing;
                updated++;
            }
            else
            {
                var createdCost = CostHistory.Create(
                    parsed.Sku!,
                    parsed.Cost,
                    parsed.PackagingCost,
                    parsed.OtherCosts,
                    parsed.EffectiveFrom,
                    parsed.Note,
                    actorUserId,
                    now);
                costHistoryRepository.Add(createdCost);
                tracked[key] = createdCost;
                created++;
            }
        }

        if (created > 0 || updated > 0)
        {
            await costHistoryRepository.SaveChangesAsync(cancellationToken);
        }

        var import = CostImport.Create(
            normalizedName,
            format,
            actorUserId,
            rawRows.Count,
            created,
            updated,
            errors.Count,
            errors,
            now);
        importRepository.Add(import);
        await importRepository.SaveChangesAsync(cancellationToken);
        return new CostImportOutcome(CostImportStatus.Imported, import);
    }

    public async Task<IReadOnlyList<CostImport>> ListImportsAsync(
        int? limit,
        CancellationToken cancellationToken)
    {
        var take = Math.Clamp(limit ?? DefaultImportsLimit, 1, MaxImportsLimit);
        return await importRepository.ListRecentAsync(take, cancellationToken);
    }

    private static string? NormalizeFileName(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return null;
        }

        var trimmed = fileName.Trim();
        var lastSlash = Math.Max(trimmed.LastIndexOf('/'), trimmed.LastIndexOf('\\'));
        if (lastSlash >= 0)
        {
            trimmed = trimmed[(lastSlash + 1)..].Trim();
        }

        if (trimmed.Length == 0)
        {
            return null;
        }

        return trimmed.Length <= CostImport.MaxFileNameLength
            ? trimmed
            : trimmed[..CostImport.MaxFileNameLength];
    }

    private static ParsedRow ParseRow(CostImportRawRow row, DateOnly today)
    {
        var sku = CostHistory.NormalizeSku(row.Sku);
        if (sku is null)
        {
            return ParsedRow.Failed("Некорректный или пустой SKU");
        }

        if (!TryParseAmount(row.Cost, required: true, out var cost))
        {
            return ParsedRow.Failed("Некорректная себестоимость");
        }

        if (!TryParseAmount(row.PackagingCost, required: false, out var packaging))
        {
            return ParsedRow.Failed("Некорректная стоимость упаковки");
        }

        if (!TryParseAmount(row.OtherCosts, required: false, out var other))
        {
            return ParsedRow.Failed("Некорректные прочие расходы");
        }

        if (!TryParseEffectiveFrom(row.EffectiveFrom, today, out var effectiveFrom))
        {
            return ParsedRow.Failed("Некорректная дата начала действия");
        }

        var note = string.IsNullOrWhiteSpace(row.Note) ? null : row.Note.Trim();
        if (note is { Length: > CostImport.MaxNoteLength })
        {
            return ParsedRow.Failed($"Примечание длиннее {CostImport.MaxNoteLength} символов");
        }

        return new ParsedRow(
            sku,
            cost,
            packaging,
            other,
            effectiveFrom,
            note,
            Error: null);
    }

    private static bool TryParseAmount(string? raw, bool required, out decimal value)
    {
        value = 0m;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return !required;
        }

        var normalized = raw
            .Trim()
            .Replace("\u00A0", string.Empty, StringComparison.Ordinal)
            .Replace(" ", string.Empty, StringComparison.Ordinal)
            .Replace("₽", string.Empty, StringComparison.Ordinal)
            .Replace("руб.", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Trim();
        if (normalized.Length == 0)
        {
            return !required;
        }

        var normalizedDecimal = NormalizeDecimalSeparators(normalized);
        if (!decimal.TryParse(
                normalizedDecimal,
                NumberStyles.Number,
                CultureInfo.InvariantCulture,
                out var parsed)
            || !CostHistory.IsValidAmount(parsed))
        {
            return false;
        }

        value = parsed;
        return true;
    }

    private static string NormalizeDecimalSeparators(string value)
    {
        var lastComma = value.LastIndexOf(',');
        var lastDot = value.LastIndexOf('.');
        if (lastComma >= 0 && lastDot >= 0)
        {
            return lastComma > lastDot
                ? value.Replace(".", string.Empty, StringComparison.Ordinal)
                    .Replace(',', '.')
                : value.Replace(",", string.Empty, StringComparison.Ordinal);
        }

        return lastComma >= 0
            ? value.Replace(',', '.')
            : value;
    }

    private static bool TryParseEffectiveFrom(string? raw, DateOnly today, out DateOnly value)
    {
        value = today;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return true;
        }

        var trimmed = raw.Trim();
        if (DateOnly.TryParseExact(
            trimmed,
            DateFormats,
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out value))
        {
            return value.Year >= 2000 && value.Year <= 2100;
        }

        if (double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out var oaDate)
            && oaDate is > 36526 and < 109574)
        {
            try
            {
                value = DateOnly.FromDateTime(DateTime.FromOADate(oaDate));
                return true;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        return false;
    }

    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }

    private sealed record ParsedRow(
        string? Sku,
        decimal Cost,
        decimal PackagingCost,
        decimal OtherCosts,
        DateOnly EffectiveFrom,
        string? Note,
        string? Error)
    {
        public static ParsedRow Failed(string error)
            => new(null, 0m, 0m, 0m, default, null, error);
    }
}
