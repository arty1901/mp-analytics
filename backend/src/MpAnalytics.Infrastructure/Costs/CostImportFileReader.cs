using System.Globalization;
using System.IO.Compression;
using System.Text;
using ClosedXML.Excel;
using MpAnalytics.Core.Costs;

namespace MpAnalytics.Infrastructure.Costs;

public sealed class CostImportFileReader : ICostImportFileReader
{
    private static readonly string[] Headers =
    [
        "SKU",
        "Себестоимость",
        "Упаковка",
        "Прочие расходы",
        "Дата начала действия",
        "Примечание",
    ];

    public IReadOnlyList<CostImportRawRow> Read(byte[] content, string format)
    {
        ArgumentNullException.ThrowIfNull(content);
        return format switch
        {
            CostImportFormats.Xlsx => ReadXlsx(content),
            CostImportFormats.Csv => ReadCsv(content),
            _ => throw new CostImportFileException("Неподдерживаемый формат файла"),
        };
    }

    public byte[] CreateTemplate()
    {
        using var workbook = new XLWorkbook();
        workbook.Properties.Title = "Шаблон импорта себестоимости";
        workbook.Properties.Author = "MP Analytics";

        var sheet = workbook.Worksheets.Add("Себестоимость");
        for (var column = 0; column < Headers.Length; column++)
        {
            var cell = sheet.Cell(1, column + 1);
            cell.Value = Headers[column];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#E8F0FE");
        }

        sheet.Cell(2, 1).Value = "TSH-BASIC-01";
        sheet.Cell(2, 2).Value = 516m;
        sheet.Cell(2, 3).Value = 45m;
        sheet.Cell(2, 4).Value = 25m;
        sheet.Cell(2, 5).Value = "01.01.2026";
        sheet.Cell(2, 6).Value = "Пример строки — замените своими данными";
        sheet.Range("A1:F1").SetAutoFilter();
        sheet.SheetView.FreezeRows(1);
        sheet.Column(1).Width = 24;
        sheet.Column(2).Width = 16;
        sheet.Column(3).Width = 14;
        sheet.Column(4).Width = 18;
        sheet.Column(5).Width = 22;
        sheet.Column(6).Width = 40;

        var info = workbook.Worksheets.Add("Инструкция");
        string[] lines =
        [
            "Импорт себестоимости MP Analytics",
            "1. Заполняйте лист «Себестоимость»: один SKU и дата начала действия — одна строка.",
            "2. Обязательные столбцы: SKU и Себестоимость. Упаковка и Прочие расходы по умолчанию 0.",
            "3. Если дата не указана, используется дата импорта (МСК).",
            "4. Повторная строка с тем же SKU и датой обновляет значение (побеждает последняя строка файла).",
            "5. Суммы — неотрицательные числа не более чем с двумя знаками после запятой.",
            "6. Поддерживаются XLSX и CSV (разделитель ; или ,).",
        ];
        for (var index = 0; index < lines.Length; index++)
        {
            info.Cell(index + 1, 1).Value = lines[index];
        }

        info.Column(1).Width = 110;
        info.Cell(1, 1).Style.Font.Bold = true;

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static void ValidateXlsxArchive(byte[] content)
    {
        try
        {
            using var stream = new MemoryStream(content, writable: false);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: false);
            var entries = 0;
            long totalUncompressed = 0;
            foreach (var entry in archive.Entries)
            {
                entries++;
                if (entries > CostImport.MaxZipEntries)
                {
                    throw new CostImportFileException("XLSX-файл содержит слишком много вложенных файлов");
                }

                totalUncompressed += entry.Length;
                if (totalUncompressed > CostImport.MaxUncompressedBytes)
                {
                    throw new CostImportFileException("XLSX-файл слишком большой после распаковки");
                }
            }
        }
        catch (CostImportFileException)
        {
            throw;
        }
        catch (InvalidDataException)
        {
            throw new CostImportFileException("Не удалось открыть XLSX-файл");
        }
    }

    private static List<CostImportRawRow> ReadXlsx(byte[] content)
    {
        ValidateXlsxArchive(content);
        XLWorkbook workbook;
        try
        {
            workbook = new XLWorkbook(new MemoryStream(content, writable: false));
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            throw new CostImportFileException("Не удалось открыть XLSX-файл");
        }

        using (workbook)
        {
            var sheet = workbook.Worksheets.FirstOrDefault();
            if (sheet is null)
            {
                throw new CostImportFileException("В файле нет листов");
            }

            var lastRow = sheet.LastRowUsed()?.RowNumber() ?? 0;
            if (lastRow > CostImport.MaxRows + 10)
            {
                throw new CostImportFileException($"В файле больше {CostImport.MaxRows} строк");
            }

            HeaderColumns? columns = null;
            var headerRowNumber = -1;
            var scanLimit = Math.Min(lastRow, 10);
            var lastColumn = Math.Min(
                sheet.LastColumnUsed()?.ColumnNumber() ?? Headers.Length,
                CostImport.MaxColumns);
            for (var row = 1; row <= scanLimit; row++)
            {
                var values = Enumerable
                    .Range(1, lastColumn)
                    .Select(column => ReadXlsxCell(sheet.Cell(row, column)))
                    .ToList();
                columns = FindHeader(values);
                if (columns is not null)
                {
                    headerRowNumber = row;
                    break;
                }
            }

            if (columns is null)
            {
                throw new CostImportFileException("Не найдены обязательные столбцы SKU и «Себестоимость»");
            }

            var rows = new List<CostImportRawRow>();
            for (var row = headerRowNumber + 1; row <= lastRow; row++)
            {
                var sku = ReadXlsxCell(sheet.Cell(row, columns.Sku + 1));
                var cost = ReadXlsxCell(sheet.Cell(row, columns.Cost + 1));
                var packaging = columns.Packaging is { } packagingIndex
                    ? ReadXlsxCell(sheet.Cell(row, packagingIndex + 1))
                    : null;
                var other = columns.Other is { } otherIndex
                    ? ReadXlsxCell(sheet.Cell(row, otherIndex + 1))
                    : null;
                var effective = columns.Effective is { } effectiveIndex
                    ? ReadXlsxCell(sheet.Cell(row, effectiveIndex + 1))
                    : null;
                var note = columns.Note is { } noteIndex
                    ? ReadXlsxCell(sheet.Cell(row, noteIndex + 1))
                    : null;
                if (IsEmptyRow(sku, cost, packaging, other, effective, note))
                {
                    continue;
                }

                rows.Add(new CostImportRawRow(row, sku, cost, packaging, other, effective, note));
            }

            return rows;
        }
    }

    private static string? ReadXlsxCell(IXLCell cell)
    {
        if (cell.IsEmpty())
        {
            return null;
        }

        var value = cell.Value;
        if (value.IsDateTime)
        {
            return value.GetDateTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        if (value.IsNumber)
        {
            return value.GetNumber().ToString(CultureInfo.InvariantCulture);
        }

        if (value.IsText)
        {
            var text = value.GetText().Trim();
            return text.Length == 0 ? null : text;
        }

        var fallback = cell.GetFormattedString().Trim();
        return fallback.Length == 0 ? null : fallback;
    }

    private static List<CostImportRawRow> ReadCsv(byte[] content)
    {
        if (content.Length == 0)
        {
            return [];
        }

        var text = DecodeCsv(content);
        var delimiter = DetectDelimiter(text);
        var records = ParseCsvRecords(text, delimiter);
        if (records.Count > CostImport.MaxRows + 20)
        {
            throw new CostImportFileException($"В файле больше {CostImport.MaxRows} строк");
        }
        HeaderColumns? columns = null;
        var headerIndex = -1;
        for (var index = 0; index < Math.Min(records.Count, 10); index++)
        {
            columns = FindHeader(records[index].Fields);
            if (columns is not null)
            {
                headerIndex = index;
                break;
            }
        }

        if (columns is null)
        {
            throw new CostImportFileException("Не найдены обязательные столбцы SKU и «Себестоимость»");
        }

        var rows = new List<CostImportRawRow>();
        for (var index = headerIndex + 1; index < records.Count; index++)
        {
            var record = records[index];
            var sku = Field(record.Fields, columns.Sku);
            var cost = Field(record.Fields, columns.Cost);
            var packaging = columns.Packaging is { } packagingIndex
                ? Field(record.Fields, packagingIndex)
                : null;
            var other = columns.Other is { } otherIndex
                ? Field(record.Fields, otherIndex)
                : null;
            var effective = columns.Effective is { } effectiveIndex
                ? Field(record.Fields, effectiveIndex)
                : null;
            var note = columns.Note is { } noteIndex
                ? Field(record.Fields, noteIndex)
                : null;
            if (IsEmptyRow(sku, cost, packaging, other, effective, note))
            {
                continue;
            }

            rows.Add(new CostImportRawRow(
                record.RowNumber,
                sku,
                cost,
                packaging,
                other,
                effective,
                note));
        }

        return rows;
    }

    private static string DecodeCsv(byte[] content)
    {
        var offset = 0;
        if (content.Length >= 3
            && content[0] == 0xEF
            && content[1] == 0xBB
            && content[2] == 0xBF)
        {
            offset = 3;
        }

        try
        {
            var strictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
            return strictUtf8.GetString(content, offset, content.Length - offset);
        }
        catch (DecoderFallbackException)
        {
            return DecodeWindows1251(content, offset);
        }
    }

    private static string DecodeWindows1251(byte[] content, int offset)
    {
        var builder = new StringBuilder(content.Length - offset);
        for (var index = offset; index < content.Length; index++)
        {
            var value = content[index];
            builder.Append(value switch
            {
                >= 0xC0 => (char)(value - 0xC0 + 'А'),
                0xA8 => 'Ё',
                0xB8 => 'ё',
                < 0x80 => (char)value,
                _ => '?',
            });
        }

        return builder.ToString();
    }

    private static char DetectDelimiter(string text)
    {
        var counts = new Dictionary<char, int>
        {
            [';'] = 0,
            [','] = 0,
            ['\t'] = 0,
        };
        var inQuotes = false;
        foreach (var character in text)
        {
            if (character == '"')
            {
                inQuotes = !inQuotes;
                continue;
            }

            if (inQuotes)
            {
                continue;
            }

            if (character is '\r' or '\n')
            {
                if (counts.Values.Any(count => count > 0))
                {
                    break;
                }

                continue;
            }

            if (counts.TryGetValue(character, out var count))
            {
                counts[character] = count + 1;
            }
        }

        return counts
            .OrderByDescending(pair => pair.Value)
            .ThenBy(pair => pair.Key)
            .First()
            .Key;
    }

    private static List<CsvRecord> ParseCsvRecords(string text, char delimiter)
    {
        var records = new List<CsvRecord>();
        var fields = new List<string?>();
        var field = new StringBuilder();
        var inQuotes = false;
        var fieldQuoted = false;
        var line = 1;
        var recordStartLine = 1;

        void FinishField()
        {
            var value = field.ToString();
            fields.Add(fieldQuoted || value.Trim().Length > 0 ? value.Trim() : null);
            field.Clear();
            fieldQuoted = false;
        }

        void FinishRecord()
        {
            FinishField();
            if (fields.Any(value => value is not null))
            {
                records.Add(new CsvRecord(recordStartLine, fields.ToList()));
            }

            fields.Clear();
        }

        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];
            if (inQuotes)
            {
                if (character == '"')
                {
                    if (index + 1 < text.Length && text[index + 1] == '"')
                    {
                        field.Append('"');
                        index++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    if (character == '\n')
                    {
                        line++;
                    }

                    field.Append(character);
                }

                continue;
            }

            if (character == '"' && field.Length == 0)
            {
                inQuotes = true;
                fieldQuoted = true;
                continue;
            }

            if (character == delimiter)
            {
                FinishField();
                continue;
            }

            if (character is '\r' or '\n')
            {
                if (character == '\r' && index + 1 < text.Length && text[index + 1] == '\n')
                {
                    index++;
                }

                FinishRecord();
                line++;
                recordStartLine = line;
                continue;
            }

            field.Append(character);
        }

        if (field.Length > 0 || fields.Count > 0 || fieldQuoted)
        {
            FinishRecord();
        }

        return records;
    }

    private static HeaderColumns? FindHeader(IReadOnlyList<string?> values)
    {
        int? sku = null;
        int? cost = null;
        int? packaging = null;
        int? other = null;
        int? effective = null;
        int? note = null;
        for (var index = 0; index < values.Count; index++)
        {
            var normalized = NormalizeHeader(values[index]);
            if (normalized.Length == 0)
            {
                continue;
            }

            if (sku is null
                && (normalized.Contains("артикул", StringComparison.Ordinal)
                    || normalized.Contains("код товара", StringComparison.Ordinal)
                    || normalized is "sku" or "vendorcode" or "vendor_code" or "код"))
            {
                sku = index;
            }
            else if (cost is null
                && (normalized.Contains("себестоимост", StringComparison.Ordinal)
                    || normalized.Contains("закупочн", StringComparison.Ordinal)
                    || normalized is "cost" or "цена закупки"))
            {
                cost = index;
            }
            else if (packaging is null
                && (normalized.Contains("упаковк", StringComparison.Ordinal)
                    || normalized is "packaging" or "packagingcost" or "packaging_cost"))
            {
                packaging = index;
            }
            else if (other is null
                && (normalized.Contains("прочие", StringComparison.Ordinal)
                    || normalized.Contains("доп расходы", StringComparison.Ordinal)
                    || normalized is "other" or "othercosts" or "other_costs"))
            {
                other = index;
            }
            else if (effective is null
                && (normalized.Contains("дата начала", StringComparison.Ordinal)
                    || normalized.Contains("дата действия", StringComparison.Ordinal)
                    || normalized is "effectivefrom" or "effective_from" or "дата" or "date"))
            {
                effective = index;
            }
            else if (note is null
                && (normalized.Contains("примечан", StringComparison.Ordinal)
                    || normalized.Contains("комментар", StringComparison.Ordinal)
                    || normalized is "note" or "comment"))
            {
                note = index;
            }
        }

        return sku is not null && cost is not null
            ? new HeaderColumns(sku.Value, cost.Value, packaging, other, effective, note)
            : null;
    }

    private static string NormalizeHeader(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(value.Length);
        foreach (var character in value.Trim().ToLowerInvariant())
        {
            if (character == 'ё')
            {
                builder.Append('е');
            }
            else if (char.IsLetterOrDigit(character) || character is ' ' or '_')
            {
                builder.Append(character);
            }
        }

        return builder.ToString().Trim();
    }

    private static string? Field(IReadOnlyList<string?> fields, int index)
    {
        if (index < 0 || index >= fields.Count)
        {
            return null;
        }

        var value = fields[index]?.Trim();
        return string.IsNullOrEmpty(value) ? null : value;
    }

    private static bool IsEmptyRow(params string?[] values)
        => values.All(string.IsNullOrWhiteSpace);

    private sealed record HeaderColumns(
        int Sku,
        int Cost,
        int? Packaging,
        int? Other,
        int? Effective,
        int? Note);

    private sealed record CsvRecord(int RowNumber, IReadOnlyList<string?> Fields);
}
