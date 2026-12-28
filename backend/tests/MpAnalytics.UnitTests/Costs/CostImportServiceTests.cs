using MpAnalytics.Core.Costs;

namespace MpAnalytics.UnitTests.Costs;

public sealed class CostImportServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 15, 30, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 27);
    private static readonly Guid UserId = Guid.CreateVersion7();

    [Fact]
    public async Task ImportAsync_ParsesValidatesUpsertsAndStoresJournal()
    {
        var costRepository = new FakeCostHistoryRepository();
        costRepository.Rows.Add(CostHistory.Create(
            "SKU-1",
            100m,
            0m,
            0m,
            new DateOnly(2026, 12, 1),
            "old",
            null,
            Now.AddDays(-10)));
        var importRepository = new FakeCostImportRepository();
        var reader = new FakeFileReader(
        [
            Raw(2, " sku-1 ", "1 234,50", "45", "5", "01.12.2026", "  upd  "),
            Raw(3, "sku-2", "500,5", null, null, "2027-01-01", null),
            Raw(4, "SKU-2", "510", "10", "0", "2027-01-01", " last wins "),
            Raw(5, "sku-3", "100", "", null, "", null),
            Raw(6, "sku-4", "-5", null, null, null, null),
            Raw(7, "", "100", null, null, null, null),
            Raw(8, "sku-6", "abc", null, null, null, null),
            Raw(9, "sku-7", "100", null, null, "31.02.2027", null),
            Raw(10, "sku-8", "100", null, null, null, new string('n', 501)),
        ]);
        var service = new CostImportService(
            costRepository,
            importRepository,
            reader,
            new FixedTimeProvider(Now));

        var outcome = await service.ImportAsync(
            "C:\\fakepath\\costs.csv",
            [1, 2, 3],
            UserId,
            CancellationToken.None);

        Assert.Equal(CostImportStatus.Imported, outcome.Status);
        var import = outcome.Import!;
        Assert.Equal("costs.csv", import.FileName);
        Assert.Equal(CostImportFormats.Csv, import.Format);
        Assert.Equal(UserId, import.ImportedBy);
        Assert.Equal(9, import.TotalRows);
        Assert.Equal(2, import.CreatedCount);
        Assert.Equal(2, import.UpdatedCount);
        Assert.Equal(5, import.FailedCount);
        Assert.Equal(Now, import.CreatedAt);
        var errors = import.GetErrors();
        Assert.Equal(5, errors.Count);
        Assert.Contains(errors, error => error.RowNumber == 6 && error.Message.Contains("себестоимость", StringComparison.Ordinal));
        Assert.Contains(errors, error => error.RowNumber == 7 && error.Message.Contains("SKU", StringComparison.Ordinal));
        Assert.Contains(errors, error => error.RowNumber == 8 && error.Message.Contains("себестоимость", StringComparison.Ordinal));
        Assert.Contains(errors, error => error.RowNumber == 9 && error.Message.Contains("дата", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(errors, error => error.RowNumber == 10 && error.Message.Contains("Примечание", StringComparison.Ordinal));

        Assert.Equal(3, costRepository.Rows.Count);
        Assert.Equal(1, costRepository.SaveCalls);
        var existing = Assert.Single(costRepository.Rows, row => row.Sku == "SKU-1");
        Assert.Equal(1234.50m, existing.Cost);
        Assert.Equal(45m, existing.PackagingCost);
        Assert.Equal(5m, existing.OtherCosts);
        Assert.Equal("upd", existing.Note);
        Assert.Equal(Now, existing.UpdatedAt);
        var sku2 = Assert.Single(costRepository.Rows, row => row.Sku == "SKU-2");
        Assert.Equal(510m, sku2.Cost);
        Assert.Equal(10m, sku2.PackagingCost);
        Assert.Equal("last wins", sku2.Note);
        Assert.Equal(Now, sku2.UpdatedAt);
        var sku3 = Assert.Single(costRepository.Rows, row => row.Sku == "SKU-3");
        Assert.Equal(Today, sku3.EffectiveFrom);
        Assert.Equal(100m, sku3.Cost);
        Assert.Equal(1, importRepository.SaveCalls);
        Assert.Single(importRepository.Rows);
        Assert.Equal(1, reader.ReadCalls);
    }

    [Fact]
    public async Task ImportAsync_LoadsExistingRowsInSingleBatchByDistinctSkus()
    {
        var costRepository = new FakeCostHistoryRepository();
        costRepository.Rows.Add(CostHistory.Create(
            "SKU-1",
            100m,
            0m,
            0m,
            new DateOnly(2026, 12, 1),
            null,
            null,
            Now.AddDays(-1)));
        var importRepository = new FakeCostImportRepository();
        var reader = new FakeFileReader(
        [
            Raw(2, "sku-1", "120", null, null, "2026-12-01", null),
            Raw(3, "SKU-1", "130", null, null, "2026-12-01", null),
            Raw(4, "sku-2", "200", null, null, "2026-12-01", null),
            Raw(5, "SKU-3", "300", null, null, "2026-12-01", null),
        ]);
        var service = new CostImportService(
            costRepository,
            importRepository,
            reader,
            new FixedTimeProvider(Now));

        var outcome = await service.ImportAsync("costs.csv", [1], UserId, CancellationToken.None);

        Assert.Equal(CostImportStatus.Imported, outcome.Status);
        Assert.Equal(1, costRepository.GetBySkusCalls);
        Assert.Equal(["SKU-1", "SKU-2", "SKU-3"], costRepository.LastRequestedSkus.OrderBy(sku => sku).ToArray());
        Assert.Equal(2, outcome.Import!.CreatedCount);
        Assert.Equal(2, outcome.Import.UpdatedCount);
    }

    [Fact]
    public async Task ImportAsync_RejectsInvalidEmptyAndTooLargeFiles()
    {
        var costRepository = new FakeCostHistoryRepository();
        var importRepository = new FakeCostImportRepository();
        var reader = new FakeFileReader([]);
        var service = new CostImportService(
            costRepository,
            importRepository,
            reader,
            new FixedTimeProvider(Now));

        Assert.Equal(
            CostImportStatus.InvalidFile,
            (await service.ImportAsync(null, [1], null, CancellationToken.None)).Status);
        Assert.Equal(
            CostImportStatus.InvalidFile,
            (await service.ImportAsync("costs.pdf", [1], null, CancellationToken.None)).Status);
        Assert.Equal(
            CostImportStatus.EmptyFile,
            (await service.ImportAsync("costs.xlsx", [], null, CancellationToken.None)).Status);
        Assert.Equal(
            CostImportStatus.InvalidFile,
            (await service.ImportAsync(
                "costs.xlsx",
                new byte[CostImport.MaxFileBytes + 1],
                null,
                CancellationToken.None)).Status);

        var throwingReader = new FakeFileReader([]) { Exception = new CostImportFileException("Не найден обязательный столбец SKU") };
        var throwingService = new CostImportService(
            costRepository,
            importRepository,
            throwingReader,
            new FixedTimeProvider(Now));
        var badFormat = await throwingService.ImportAsync(
            "costs.xlsx",
            [1],
            null,
            CancellationToken.None);
        Assert.Equal(CostImportStatus.InvalidFile, badFormat.Status);
        Assert.Equal("Не найден обязательный столбец SKU", badFormat.Error);

        Assert.Equal(
            CostImportStatus.EmptyFile,
            (await service.ImportAsync(
                "costs.csv",
                [1],
                null,
                CancellationToken.None)).Status);

        var tooManyRows = new FakeFileReader(
            Enumerable.Range(1, CostImport.MaxRows + 1)
                .Select(index => Raw(index, $"SKU-{index}", "100", null, null, null, null))
                .ToList());
        var tooManyService = new CostImportService(
            costRepository,
            importRepository,
            tooManyRows,
            new FixedTimeProvider(Now));
        var tooMany = await tooManyService.ImportAsync(
            "costs.csv",
            [1],
            null,
            CancellationToken.None);
        Assert.Equal(CostImportStatus.InvalidFile, tooMany.Status);
        Assert.Contains("5000", tooMany.Error, StringComparison.Ordinal);
        Assert.Empty(importRepository.Rows);
        Assert.Empty(costRepository.Rows);
        Assert.Equal(0, costRepository.SaveCalls);
    }

    [Fact]
    public async Task ListImportsAsync_ClampsLimit()
    {
        var importRepository = new FakeCostImportRepository();
        var service = new CostImportService(
            new FakeCostHistoryRepository(),
            importRepository,
            new FakeFileReader([]),
            new FixedTimeProvider(Now));

        var result = await service.ListImportsAsync(limit: 1000, CancellationToken.None);

        Assert.Empty(result);
        Assert.Equal(CostImportService.MaxImportsLimit, importRepository.LastLimit);
        await service.ListImportsAsync(limit: null, CancellationToken.None);
        Assert.Equal(CostImportService.DefaultImportsLimit, importRepository.LastLimit);
    }

    private static CostImportRawRow Raw(
        int rowNumber,
        string? sku,
        string? cost,
        string? packaging,
        string? other,
        string? effectiveFrom,
        string? note)
        => new(rowNumber, sku, cost, packaging, other, effectiveFrom, note);

    private sealed class FakeCostHistoryRepository : ICostHistoryRepository
    {
        public List<CostHistory> Rows { get; } = [];

        public int SaveCalls { get; private set; }

        public int GetBySkusCalls { get; private set; }

        public IReadOnlyList<string> LastRequestedSkus { get; private set; } = [];

        public Task<CostHistory?> FindAsync(
            string sku,
            DateOnly effectiveFrom,
            CancellationToken cancellationToken)
            => Task.FromResult(Rows.FirstOrDefault(row =>
                row.Sku == sku && row.EffectiveFrom == effectiveFrom));

        public Task<IReadOnlyList<CostHistory>> GetHistoryAsync(
            string sku,
            CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<CostHistory>>(
                Rows.Where(row => row.Sku == sku).ToList());

        public Task<IReadOnlyList<CostHistory>> GetEffectiveAsync(
            DateOnly onDate,
            CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<CostHistory>>(
                Rows.Where(row => row.EffectiveFrom <= onDate).ToList());

        public Task<IReadOnlyList<CostHistory>> GetBySkusAsync(
            IReadOnlyCollection<string> skus,
            CancellationToken cancellationToken)
        {
            GetBySkusCalls++;
            LastRequestedSkus = skus.ToList();
            return Task.FromResult<IReadOnlyList<CostHistory>>(
                Rows.Where(row => skus.Contains(row.Sku)).ToList());
        }

        public void Add(CostHistory cost) => Rows.Add(cost);

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            SaveCalls++;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeCostImportRepository : ICostImportRepository
    {
        public List<CostImport> Rows { get; } = [];

        public int SaveCalls { get; private set; }

        public int? LastLimit { get; private set; }

        public void Add(CostImport import) => Rows.Add(import);

        public Task<IReadOnlyList<CostImport>> ListRecentAsync(
            int limit,
            CancellationToken cancellationToken)
        {
            LastLimit = limit;
            return Task.FromResult<IReadOnlyList<CostImport>>(Rows
                .OrderByDescending(row => row.CreatedAt)
                .Take(limit)
                .ToList());
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            SaveCalls++;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeFileReader(IReadOnlyList<CostImportRawRow> rows) : ICostImportFileReader
    {
        public Exception? Exception { get; set; }

        public int ReadCalls { get; private set; }

        public IReadOnlyList<CostImportRawRow> Read(byte[] content, string format)
        {
            ReadCalls++;
            if (Exception is not null)
            {
                throw Exception;
            }

            return rows;
        }

        public byte[] CreateTemplate() => [1, 2, 3];
    }
}
