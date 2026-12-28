using System.IO.Compression;
using System.Text;
using ClosedXML.Excel;
using MpAnalytics.Core.Costs;
using MpAnalytics.Infrastructure.Costs;

namespace MpAnalytics.UnitTests.Costs;

public sealed class CostImportFileReaderTests
{
    private readonly CostImportFileReader reader = new();

    [Fact]
    public void CreateTemplate_ProducesReadableExampleXlsx()
    {
        var template = reader.CreateTemplate();

        var rows = reader.Read(template, CostImportFormats.Xlsx);

        var row = Assert.Single(rows);
        Assert.Equal(2, row.RowNumber);
        Assert.Equal("TSH-BASIC-01", row.Sku);
        Assert.Equal("516", row.Cost);
        Assert.Equal("45", row.PackagingCost);
        Assert.Equal("25", row.OtherCosts);
        Assert.Equal("01.01.2026", row.EffectiveFrom);
        Assert.Contains("Пример", row.Note, StringComparison.Ordinal);
    }

    [Fact]
    public void ReadXlsx_ReadsHeaderDataTypesAndSkipsEmptyRows()
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Данные");
        sheet.Cell(1, 1).Value = "Код товара";
        sheet.Cell(1, 2).Value = "Себестоимость, руб";
        sheet.Cell(1, 3).Value = "Упаковка";
        sheet.Cell(1, 4).Value = "Прочие расходы";
        sheet.Cell(1, 5).Value = "Дата начала действия";
        sheet.Cell(1, 6).Value = "Комментарий";
        sheet.Cell(2, 1).Value = "SKU-1";
        sheet.Cell(2, 2).Value = 1234.5;
        sheet.Cell(2, 3).Value = 45;
        sheet.Cell(2, 4).Value = 5;
        sheet.Cell(2, 5).Value = new DateTime(2026, 12, 1);
        sheet.Cell(2, 6).Value = "Первая";
        sheet.Cell(4, 1).Value = "SKU-2";
        sheet.Cell(4, 2).Value = 500;
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);

        var rows = reader.Read(stream.ToArray(), CostImportFormats.Xlsx);

        Assert.Equal(2, rows.Count);
        Assert.Equal(2, rows[0].RowNumber);
        Assert.Equal("SKU-1", rows[0].Sku);
        Assert.Equal("1234.5", rows[0].Cost);
        Assert.Equal("45", rows[0].PackagingCost);
        Assert.Equal("5", rows[0].OtherCosts);
        Assert.Equal("2026-12-01", rows[0].EffectiveFrom);
        Assert.Equal("Первая", rows[0].Note);
        Assert.Equal(4, rows[1].RowNumber);
        Assert.Equal("SKU-2", rows[1].Sku);
        Assert.Null(rows[1].PackagingCost);
        Assert.Null(rows[1].EffectiveFrom);
    }

    [Fact]
    public void ReadXlsx_MissingRequiredHeader_ThrowsFriendlyError()
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Данные");
        sheet.Cell(1, 1).Value = "Артикул";
        sheet.Cell(2, 1).Value = "SKU-1";
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);

        var exception = Assert.Throws<CostImportFileException>(
            () => reader.Read(stream.ToArray(), CostImportFormats.Xlsx));

        Assert.Contains("Себестоимость", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ReadCsv_ParsesUtf8BomQuotesDecimalCommaAndRowNumbers()
    {
        const string text = "\uFEFFАртикул;Себестоимость;Упаковка;Прочие расходы;Дата начала действия;Примечание\r\n"
            + "sku-1;1 234,50;45;5;01.12.2026;\"примечание; с разделителем\"\r\n"
            + ";;; ;;\r\n"
            + "sku-2;500;;;2027-01-01;\r\n";
        var content = Encoding.UTF8.GetBytes(text);

        var rows = reader.Read(content, CostImportFormats.Csv);

        Assert.Equal(2, rows.Count);
        Assert.Equal(2, rows[0].RowNumber);
        Assert.Equal("sku-1", rows[0].Sku);
        Assert.Equal("1 234,50", rows[0].Cost);
        Assert.Equal("45", rows[0].PackagingCost);
        Assert.Equal("5", rows[0].OtherCosts);
        Assert.Equal("01.12.2026", rows[0].EffectiveFrom);
        Assert.Equal("примечание; с разделителем", rows[0].Note);
        Assert.Equal(4, rows[1].RowNumber);
        Assert.Equal("sku-2", rows[1].Sku);
        Assert.Null(rows[1].PackagingCost);
    }

    [Fact]
    public void ReadCsv_SkipsPreambleAndSupportsCommaDelimiterAndWindows1251()
    {
        const string text = "Справочник товаров\n"
            + "Артикул,Себестоимость,Комментарий\n"
            + "SKU-1,\"1 000,50\",\"строка 1\nстрока 2\"\n";
        var content = EncodeWindows1251(text);

        var rows = reader.Read(content, CostImportFormats.Csv);

        var row = Assert.Single(rows);
        Assert.Equal(3, row.RowNumber);
        Assert.Equal("SKU-1", row.Sku);
        Assert.Equal("1 000,50", row.Cost);
        Assert.Equal("строка 1\nстрока 2", row.Note);
    }

    [Fact]
    public void ReadCsv_MissingRequiredHeader_Throws()
    {
        var exception = Assert.Throws<CostImportFileException>(
            () => reader.Read(Encoding.UTF8.GetBytes("foo;bar\n1;2\n"), CostImportFormats.Csv));
        Assert.Contains("SKU", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ReadXlsx_ZipWithTooManyEntries_Throws()
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            for (var index = 0; index < CostImport.MaxZipEntries + 1; index++)
            {
                archive.CreateEntry($"entry-{index}.xml");
            }
        }

        var exception = Assert.Throws<CostImportFileException>(
            () => reader.Read(stream.ToArray(), CostImportFormats.Xlsx));

        Assert.Contains("слишком много", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ReadXlsx_ZipBombExceedingUncompressedLimit_Throws()
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = archive.CreateEntry("xl/worksheets/sheet1.xml", CompressionLevel.Optimal);
            using var entryStream = entry.Open();
            var block = new byte[64 * 1024];
            var remaining = CostImport.MaxUncompressedBytes + 1;
            while (remaining > 0)
            {
                var count = Math.Min(block.Length, remaining);
                entryStream.Write(block, 0, count);
                remaining -= count;
            }
        }

        var exception = Assert.Throws<CostImportFileException>(
            () => reader.Read(stream.ToArray(), CostImportFormats.Xlsx));

        Assert.Contains("слишком большой", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ReadCsv_TooManyRows_Throws()
    {
        var builder = new StringBuilder("SKU;Себестоимость\n");
        for (var index = 0; index <= CostImport.MaxRows + 20; index++)
        {
            builder.Append("SKU-").Append(index).Append(";100\n");
        }

        var exception = Assert.Throws<CostImportFileException>(
            () => reader.Read(Encoding.UTF8.GetBytes(builder.ToString()), CostImportFormats.Csv));

        Assert.Contains("5000", exception.Message, StringComparison.Ordinal);
    }

    private static byte[] EncodeWindows1251(string text)
    {
        var bytes = new List<byte>(text.Length);
        foreach (var character in text)
        {
            bytes.Add(character switch
            {
                >= 'А' and <= 'я' => (byte)(character - 'А' + 0xC0),
                'Ё' => (byte)0xA8,
                'ё' => (byte)0xB8,
                <= '\u007F' => (byte)character,
                _ => throw new InvalidOperationException(
                    $"Character '{character}' is not supported by test encoder."),
            });
        }

        return bytes.ToArray();
    }
}
