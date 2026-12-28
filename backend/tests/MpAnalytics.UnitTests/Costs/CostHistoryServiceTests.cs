using MpAnalytics.Core.Costs;

namespace MpAnalytics.UnitTests.Costs;

public sealed class CostHistoryServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 15, 30, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 27);
    private static readonly Guid UserId = Guid.CreateVersion7();

    [Fact]
    public async Task SetCostAsync_NewSku_UsesTodayAndNormalizesSku()
    {
        var repository = new FakeCostHistoryRepository();
        var service = CreateService(repository);

        var result = await service.SetCostAsync(
            "  tsh-01  ",
            100.50m,
            10m,
            5m,
            effectiveFrom: null,
            "  note  ",
            UserId,
            CancellationToken.None);

        Assert.Equal(CostUpdateStatus.Updated, result.Status);
        Assert.NotNull(result.Cost);
        Assert.Equal("TSH-01", result.Cost.Sku);
        Assert.Equal(Today, result.Cost.EffectiveFrom);
        Assert.Equal(100.50m, result.Cost.Cost);
        Assert.Equal(115.50m, result.Cost.TotalUnitCost);
        Assert.Equal("note", result.Cost.Note);
        Assert.Equal(UserId, result.Cost.CreatedBy);
        Assert.Equal(Now, result.Cost.CreatedAt);
        Assert.Null(result.Cost.UpdatedAt);
        Assert.Equal(1, repository.SaveCalls);
        Assert.Single(repository.Rows);
    }

    [Fact]
    public async Task SetCostAsync_ExistingSkuAndEffectiveDate_UpdatesVersionWithoutDuplicating()
    {
        var repository = new FakeCostHistoryRepository();
        var timeProvider = new FixedTimeProvider(Now);
        var service = new CostHistoryService(repository, timeProvider);
        var first = await service.SetCostAsync(
            "SKU-1",
            100m,
            10m,
            5m,
            new DateOnly(2026, 12, 1),
            "first",
            UserId,
            CancellationToken.None);
        var updatedAt = Now.AddMinutes(5);
        timeProvider.Now = updatedAt;

        var second = await service.SetCostAsync(
            "sku-1",
            120m,
            12m,
            0m,
            new DateOnly(2026, 12, 1),
            "corrected",
            Guid.CreateVersion7(),
            CancellationToken.None);

        Assert.Equal(CostUpdateStatus.Updated, second.Status);
        var row = Assert.Single(repository.Rows);
        Assert.Equal(first.Cost!.Id, second.Cost!.Id);
        Assert.Equal(120m, row.Cost);
        Assert.Equal(12m, row.PackagingCost);
        Assert.Equal(0m, row.OtherCosts);
        Assert.Equal("corrected", row.Note);
        Assert.Equal(Now, row.CreatedAt);
        Assert.Equal(updatedAt, row.UpdatedAt);
        Assert.Equal(UserId, row.CreatedBy);
        Assert.Equal(2, repository.SaveCalls);
    }

    [Fact]
    public async Task SetCostAsync_DifferentEffectiveDate_CreatesNewVersion()
    {
        var repository = new FakeCostHistoryRepository();
        var service = CreateService(repository);

        await service.SetCostAsync("SKU-1", 100m, 0m, 0m, new DateOnly(2026, 12, 1), null, null, CancellationToken.None);
        await service.SetCostAsync("SKU-1", 110m, 0m, 0m, new DateOnly(2027, 1, 1), null, null, CancellationToken.None);

        Assert.Equal(2, repository.Rows.Count);
        Assert.Equal(2, repository.Rows.Select(row => row.EffectiveFrom).Distinct().Count());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task SetCostAsync_EmptySku_ReturnsEmptySku(string? sku)
    {
        var repository = new FakeCostHistoryRepository();
        var service = CreateService(repository);

        var result = await service.SetCostAsync(sku, 100m, 0m, 0m, null, null, null, CancellationToken.None);

        Assert.Equal(CostUpdateStatus.EmptySku, result.Status);
        Assert.Null(result.Cost);
        Assert.Empty(repository.Rows);
        Assert.Equal(0, repository.SaveCalls);
    }

    [Fact]
    public async Task SetCostAsync_InvalidValues_ReturnsInvalidValues()
    {
        var repository = new FakeCostHistoryRepository();
        var service = CreateService(repository);

        Assert.Equal(
            CostUpdateStatus.InvalidValues,
            (await service.SetCostAsync("SKU-1", -1m, 0m, 0m, null, null, null, CancellationToken.None)).Status);
        Assert.Equal(
            CostUpdateStatus.InvalidValues,
            (await service.SetCostAsync("SKU-1", 1m, 0.001m, 0m, null, null, null, CancellationToken.None)).Status);
        Assert.Equal(
            CostUpdateStatus.InvalidValues,
            (await service.SetCostAsync("SKU-1", 1m, 0m, 10_000_000_000_000_000m, null, null, null, CancellationToken.None)).Status);
        Assert.Equal(
            CostUpdateStatus.InvalidValues,
            (await service.SetCostAsync(
                new string('A', CostHistory.MaxSkuLength + 1),
                1m,
                0m,
                0m,
                null,
                null,
                null,
                CancellationToken.None)).Status);
        Assert.Empty(repository.Rows);
    }

    [Fact]
    public async Task GetCurrentAsync_ReturnsLatestVersionEffectiveOnDatePerSku()
    {
        var repository = new FakeCostHistoryRepository();
        var service = CreateService(repository);
        await service.SetCostAsync("SKU-B", 10m, 0m, 0m, new DateOnly(2026, 1, 15), null, null, CancellationToken.None);
        await service.SetCostAsync("SKU-A", 20m, 0m, 0m, new DateOnly(2026, 1, 1), null, null, CancellationToken.None);
        await service.SetCostAsync("SKU-A", 30m, 0m, 0m, new DateOnly(2026, 2, 1), null, null, CancellationToken.None);
        await service.SetCostAsync("SKU-A", 40m, 0m, 0m, new DateOnly(2026, 3, 1), null, null, CancellationToken.None);

        var onFebruary = await service.GetCurrentAsync(new DateOnly(2026, 2, 15), CancellationToken.None);
        var beforeAny = await service.GetCurrentAsync(new DateOnly(2025, 12, 31), CancellationToken.None);
        var onMarch = await service.GetCurrentAsync(new DateOnly(2026, 3, 1), CancellationToken.None);

        Assert.Equal(["SKU-A", "SKU-B"], onFebruary.Select(row => row.Sku));
        Assert.Equal(30m, onFebruary[0].Cost);
        Assert.Equal(10m, onFebruary[1].Cost);
        Assert.Empty(beforeAny);
        Assert.Equal(40m, onMarch.Single(row => row.Sku == "SKU-A").Cost);
    }

    [Fact]
    public async Task GetSkuAsync_NotFoundOrEmptySku_ReturnsNull()
    {
        var service = CreateService(new FakeCostHistoryRepository());

        Assert.Null(await service.GetSkuAsync("UNKNOWN", CancellationToken.None));
        Assert.Null(await service.GetSkuAsync("   ", CancellationToken.None));
    }

    [Fact]
    public async Task GetSkuAsync_ReturnsCurrentTodayAndDescendingHistory()
    {
        var repository = new FakeCostHistoryRepository();
        var service = CreateService(repository);
        await service.SetCostAsync("SKU-1", 100m, 0m, 0m, new DateOnly(2026, 11, 1), null, null, CancellationToken.None);
        await service.SetCostAsync("SKU-1", 110m, 0m, 0m, new DateOnly(2026, 12, 1), null, null, CancellationToken.None);
        await service.SetCostAsync("SKU-1", 120m, 0m, 0m, new DateOnly(2027, 1, 1), null, null, CancellationToken.None);

        var view = await service.GetSkuAsync(" sku-1 ", CancellationToken.None);

        Assert.NotNull(view);
        Assert.Equal("SKU-1", view.Sku);
        Assert.Equal(110m, view.Current!.Cost);
        Assert.Equal(
            [new DateOnly(2027, 1, 1), new DateOnly(2026, 12, 1), new DateOnly(2026, 11, 1)],
            view.History.Select(row => row.EffectiveFrom));
    }

    [Fact]
    public async Task SetCostAsync_AfterMoscowMidnight_UsesMoscowDate()
    {
        var repository = new FakeCostHistoryRepository();
        var service = new CostHistoryService(
            repository,
            new FixedTimeProvider(new DateTimeOffset(2026, 12, 27, 21, 30, 0, TimeSpan.Zero)));

        var result = await service.SetCostAsync(
            "SKU-1",
            100m,
            0m,
            0m,
            effectiveFrom: null,
            note: null,
            actorUserId: null,
            CancellationToken.None);

        Assert.Equal(CostUpdateStatus.Updated, result.Status);
        Assert.Equal(new DateOnly(2026, 12, 28), result.Cost!.EffectiveFrom);
    }

    [Fact]
    public async Task GetSkuAsync_AfterMoscowMidnight_UsesMoscowToday()
    {
        var repository = new FakeCostHistoryRepository();
        var timeProvider = new FixedTimeProvider(new DateTimeOffset(2026, 12, 27, 21, 30, 0, TimeSpan.Zero));
        var service = new CostHistoryService(repository, timeProvider);
        await service.SetCostAsync(
            "SKU-1",
            100m,
            0m,
            0m,
            new DateOnly(2026, 12, 28),
            null,
            null,
            CancellationToken.None);

        var view = await service.GetSkuAsync("SKU-1", CancellationToken.None);

        Assert.NotNull(view);
        Assert.NotNull(view.Current);
        Assert.Equal(new DateOnly(2026, 12, 28), view.Current.EffectiveFrom);
    }

    [Fact]
    public async Task GetSkuAsync_OnlyFutureVersions_ReturnsNullCurrentWithHistory()
    {
        var repository = new FakeCostHistoryRepository();
        var service = CreateService(repository);
        await service.SetCostAsync("SKU-1", 200m, 0m, 0m, new DateOnly(2027, 1, 1), null, null, CancellationToken.None);

        var view = await service.GetSkuAsync("SKU-1", CancellationToken.None);

        Assert.NotNull(view);
        Assert.Null(view.Current);
        Assert.Single(view.History);
    }

    private static CostHistoryService CreateService(FakeCostHistoryRepository repository)
        => new(repository, new FixedTimeProvider(Now));

    private sealed class FakeCostHistoryRepository : ICostHistoryRepository
    {
        public List<CostHistory> Rows { get; } = [];

        public int SaveCalls { get; private set; }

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
                Rows.Where(row => row.Sku == sku)
                    .OrderByDescending(row => row.EffectiveFrom)
                    .ThenByDescending(row => row.CreatedAt)
                    .ToList());

        public Task<IReadOnlyList<CostHistory>> GetEffectiveAsync(
            DateOnly onDate,
            CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<CostHistory>>(
                Rows.Where(row => row.EffectiveFrom <= onDate).ToList());

        public Task<IReadOnlyList<CostHistory>> GetBySkusAsync(
            IReadOnlyCollection<string> skus,
            CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<CostHistory>>(
                Rows.Where(row => skus.Contains(row.Sku)).ToList());

        public void Add(CostHistory cost) => Rows.Add(cost);

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            SaveCalls++;
            return Task.CompletedTask;
        }
    }
}
