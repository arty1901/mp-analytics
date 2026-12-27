using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Analytics;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Core.Reports;
using MpAnalytics.Core.Storage;

namespace MpAnalytics.UnitTests.Reports;

internal sealed class FakeReportJobRepository : IReportJobRepository
{
    public List<ReportJob> Jobs { get; } = [];

    public int SaveChangesCalls { get; private set; }

    public int? LastListLimit { get; private set; }

    public Func<ReportJob, Exception?>? AddFailure { get; set; }

    public Task AddAsync(ReportJob job, CancellationToken cancellationToken)
    {
        if (AddFailure?.Invoke(job) is { } exception)
        {
            throw exception;
        }

        Jobs.Add(job);
        SaveChangesCalls++;
        return Task.CompletedTask;
    }

    public Task<ReportJob?> FindByIdAsync(Guid id, CancellationToken cancellationToken)
        => Task.FromResult(Jobs.FirstOrDefault(job => job.Id == id));

    public Task<IReadOnlyList<ReportJob>> ListRecentAsync(int limit, CancellationToken cancellationToken)
    {
        LastListLimit = limit;
        IReadOnlyList<ReportJob> result = Jobs
            .OrderByDescending(job => job.CreatedAt)
            .ThenByDescending(job => job.Id)
            .Take(limit)
            .ToList();
        return Task.FromResult(result);
    }

    public Task<IReadOnlyList<ReportJob>> FindExpiredAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<ReportJob> result = Jobs
            .Where(job => job.Status == ReportStatus.Succeeded
                && job.ExpiresAt is { } expiresAt
                && expiresAt <= now)
            .ToList();
        return Task.FromResult(result);
    }

    public Task<int> FailAbandonedAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var count = 0;
        foreach (var job in Jobs.Where(job => job.Status is ReportStatus.Queued or ReportStatus.Running))
        {
            job.FailAbandoned(ReportJob.AbandonedFailureMessage, now);
            count++;
        }

        if (count > 0)
        {
            SaveChangesCalls++;
        }

        return Task.FromResult(count);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveChangesCalls++;
        return Task.CompletedTask;
    }
}

internal sealed class FakeFileStorage : IFileStorage
{
    public List<string> Keys { get; } = [];

    public Dictionary<string, byte[]> Objects { get; } = new(StringComparer.Ordinal);

    public List<(string Key, TimeSpan Ttl)> PresignedRequests { get; } = [];

    public Func<string, Exception?>? PutFailure { get; set; }

    public Func<string, Exception?>? DeleteFailure { get; set; }

    public Task EnsureBucketAsync(CancellationToken cancellationToken)
        => Task.CompletedTask;

    public Task PutAsync(
        string key,
        ReadOnlyMemory<byte> content,
        string contentType,
        CancellationToken cancellationToken)
    {
        if (PutFailure?.Invoke(key) is { } exception)
        {
            throw exception;
        }

        Keys.Add(key);
        Objects[key] = content.ToArray();
        return Task.CompletedTask;
    }

    public Task<byte[]?> GetAsync(string key, CancellationToken cancellationToken)
        => Task.FromResult(Objects.TryGetValue(key, out var content) ? content : null);

    public Task DeleteAsync(string key, CancellationToken cancellationToken)
    {
        if (DeleteFailure?.Invoke(key) is { } exception)
        {
            throw exception;
        }

        Objects.Remove(key);
        return Task.CompletedTask;
    }

    public string GetPresignedDownloadUrl(string key, TimeSpan ttl)
    {
        PresignedRequests.Add((key, ttl));
        return $"https://storage.test/{key}?ttl={(long)ttl.TotalSeconds}";
    }

    public Task SetPrefixExpirationAsync(
        string prefix,
        int expirationDays,
        CancellationToken cancellationToken)
        => Task.CompletedTask;
}

internal sealed class FakeReportJobEnqueuer : IReportJobEnqueuer
{
    public List<Guid> Enqueued { get; } = [];

    public bool Accept { get; set; } = true;

    public bool TryEnqueue(Guid reportId)
    {
        Enqueued.Add(reportId);
        return Accept;
    }
}

internal sealed class FakeMetricsRepository : IMetricsRepository
{
    public MetricsFacts Facts { get; set; } = new([], [], [], []);

    public DateOnly? LastFrom { get; private set; }

    public DateOnly? LastTo { get; private set; }

    public Marketplace? LastMarketplace { get; private set; }

    public Task<MetricsFacts> GetFactsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        Marketplace? marketplace,
        CancellationToken cancellationToken)
    {
        LastFrom = fromDate;
        LastTo = toDate;
        LastMarketplace = marketplace;
        return Task.FromResult(Facts);
    }
}

internal sealed class FakeAssortmentRepository : IAssortmentRepository
{
    public AssortmentFacts Facts { get; set; } = new([], [], [], []);

    public DateOnly? LastFrom { get; private set; }

    public DateOnly? LastTo { get; private set; }

    public Marketplace? LastMarketplace { get; private set; }

    public Task<AssortmentFacts> GetFactsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        Marketplace? marketplace,
        CancellationToken cancellationToken)
    {
        LastFrom = fromDate;
        LastTo = toDate;
        LastMarketplace = marketplace;
        return Task.FromResult(Facts);
    }
}

internal sealed class FakeStocksRepository : IStocksRepository
{
    public StocksFacts Facts { get; set; } = new([], [], [], [], []);

    public DateOnly? LastFrom { get; private set; }

    public DateOnly? LastTo { get; private set; }

    public Marketplace? LastMarketplace { get; private set; }

    public Task<StocksFacts> GetFactsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        Marketplace? marketplace,
        CancellationToken cancellationToken)
    {
        LastFrom = fromDate;
        LastTo = toDate;
        LastMarketplace = marketplace;
        return Task.FromResult(Facts);
    }
}

internal sealed class FakeAdsRepository : IAdsRepository
{
    public AdsFacts Facts { get; set; } = new([]);

    public DateOnly? LastFrom { get; private set; }

    public DateOnly? LastTo { get; private set; }

    public Marketplace? LastMarketplace { get; private set; }

    public Task<AdsFacts> GetFactsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        Marketplace? marketplace,
        CancellationToken cancellationToken)
    {
        LastFrom = fromDate;
        LastTo = toDate;
        LastMarketplace = marketplace;
        return Task.FromResult(Facts);
    }
}

internal sealed class FakeFunnelRepository : IFunnelRepository
{
    public FunnelFacts Facts { get; set; } = new([]);

    public DateOnly? LastFrom { get; private set; }

    public DateOnly? LastTo { get; private set; }

    public Marketplace? LastMarketplace { get; private set; }

    public Task<FunnelFacts> GetFactsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        Marketplace? marketplace,
        CancellationToken cancellationToken)
    {
        LastFrom = fromDate;
        LastTo = toDate;
        LastMarketplace = marketplace;
        return Task.FromResult(Facts);
    }
}

internal sealed class FakeReviewsRepository : IReviewsRepository
{
    public ReviewsFacts Facts { get; set; } = new([], []);

    public DateOnly? LastFrom { get; private set; }

    public DateOnly? LastTo { get; private set; }

    public Marketplace? LastMarketplace { get; private set; }

    public Task<ReviewsFacts> GetFactsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        Marketplace? marketplace,
        CancellationToken cancellationToken)
    {
        LastFrom = fromDate;
        LastTo = toDate;
        LastMarketplace = marketplace;
        return Task.FromResult(Facts);
    }
}

internal sealed class FakeSearchRepository : ISearchRepository
{
    public SearchFacts Facts { get; set; } = new([]);

    public DateOnly? LastFrom { get; private set; }

    public DateOnly? LastTo { get; private set; }

    public Marketplace? LastMarketplace { get; private set; }

    public Task<SearchFacts> GetFactsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        Marketplace? marketplace,
        CancellationToken cancellationToken)
    {
        LastFrom = fromDate;
        LastTo = toDate;
        LastMarketplace = marketplace;
        return Task.FromResult(Facts);
    }
}

internal sealed class FakeFinanceRepository : IFinanceRepository
{
    public FinanceFacts Facts { get; set; } = new([]);

    public DateOnly? LastFrom { get; private set; }

    public DateOnly? LastTo { get; private set; }

    public Marketplace? LastMarketplace { get; private set; }

    public Task<FinanceFacts> GetFactsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        Marketplace? marketplace,
        CancellationToken cancellationToken)
    {
        LastFrom = fromDate;
        LastTo = toDate;
        LastMarketplace = marketplace;
        return Task.FromResult(Facts);
    }
}

internal sealed class FakeSuppliesRepository : ISuppliesRepository
{
    public SuppliesFacts Facts { get; set; } = new([]);

    public DateOnly? LastFrom { get; private set; }

    public DateOnly? LastTo { get; private set; }

    public Marketplace? LastMarketplace { get; private set; }

    public Task<SuppliesFacts> GetFactsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        Marketplace? marketplace,
        CancellationToken cancellationToken)
    {
        LastFrom = fromDate;
        LastTo = toDate;
        LastMarketplace = marketplace;
        return Task.FromResult(Facts);
    }
}

internal sealed class FakePricesRepository : IPricesRepository
{
    public PricesFacts Facts { get; set; } = new([], []);

    public DateOnly? LastFrom { get; private set; }

    public DateOnly? LastTo { get; private set; }

    public Marketplace? LastMarketplace { get; private set; }

    public Task<PricesFacts> GetFactsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        Marketplace? marketplace,
        CancellationToken cancellationToken)
    {
        LastFrom = fromDate;
        LastTo = toDate;
        LastMarketplace = marketplace;
        return Task.FromResult(Facts);
    }
}
