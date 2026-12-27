using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Core.Reports;
using MpAnalytics.Core.Storage;

namespace MpAnalytics.UnitTests.Reports;

public sealed class ReportProcessorTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly From = new(2026, 12, 1);
    private static readonly DateOnly To = new(2026, 12, 7);

    [Fact]
    public async Task ProcessAsync_QueuedJob_GeneratesFileAndUploadsIt()
    {
        var repository = new FakeReportJobRepository();
        var metricsRepository = new FakeMetricsRepository();
        var storage = new FakeFileStorage();
        var exporter = new StubReportExporter([1, 2, 3, 4]);
        var time = new FixedTimeProvider(Now);
        var job = ReportJob.Create("summary", Marketplace.Wb, From, To, null, null, Now);
        repository.Jobs.Add(job);
        var processor = CreateProcessor(repository, metricsRepository, exporter, storage, time);

        var result = await processor.ProcessAsync(job.Id, CancellationToken.None);

        Assert.Equal(ReportExecutionStatus.Succeeded, result.Status);
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, result.Content);
        Assert.Null(result.Failure);
        Assert.Equal(ReportStatus.Succeeded, job.Status);
        Assert.Equal($"reports/2026/12/{job.Id}.xlsx", job.ObjectKey);
        Assert.Equal("report-summary-2026-12-01_2026-12-07-wb.xlsx", job.FileName);
        Assert.Equal(4, job.SizeBytes);
        Assert.Equal(Now, job.StartedAt);
        Assert.Equal(Now, job.CompletedAt);
        Assert.Equal(Now.AddDays(30), job.ExpiresAt);
        Assert.Equal(2, repository.SaveChangesCalls);

        var document = Assert.Single(exporter.Documents);
        Assert.Equal(ReportJob.SummaryType, document.Type);
        Assert.Equal(From, document.From);
        Assert.Equal(To, document.To);
        Assert.Equal(Marketplace.Wb, document.Marketplace);
        Assert.Equal(new ReportFilters(null, null, null, null), document.Filters);
        Assert.Equal(Now, document.GeneratedAt);
        Assert.NotNull(document.Summary);
        Assert.Null(document.Assortment);
        Assert.Null(document.Stocks);
        Assert.Null(document.Ads);
        var key = Assert.Single(storage.Keys);
        Assert.Equal(job.ObjectKey, key);
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, storage.Objects[key]);
        Assert.Equal(new DateOnly(2026, 11, 24), metricsRepository.LastFrom);
        Assert.Equal(To, metricsRepository.LastTo);
        Assert.Equal(Marketplace.Wb, metricsRepository.LastMarketplace);
    }

    [Fact]
    public async Task ProcessAsync_AssortmentJob_BuildsAssortmentDocumentWithFilters()
    {
        var repository = new FakeReportJobRepository();
        var exporter = new StubReportExporter([1]);
        var assortmentRepository = new FakeAssortmentRepository();
        var job = ReportJob.Create(
            ReportJob.AssortmentType,
            Marketplace.Wb,
            From,
            To,
            null,
            null,
            Now,
            category: "Футболки",
            sku: "SKU-A");
        repository.Jobs.Add(job);
        var processor = CreateProcessor(
            repository,
            new FakeMetricsRepository(),
            exporter,
            new FakeFileStorage(),
            new FixedTimeProvider(Now),
            assortmentRepository: assortmentRepository);

        var result = await processor.ProcessAsync(job.Id, CancellationToken.None);

        Assert.Equal(ReportExecutionStatus.Succeeded, result.Status);
        var document = Assert.Single(exporter.Documents);
        Assert.Equal(ReportJob.AssortmentType, document.Type);
        Assert.Equal(new ReportFilters("Футболки", "SKU-A", null, null), document.Filters);
        Assert.Null(document.Summary);
        Assert.NotNull(document.Assortment);
        Assert.Equal("Футболки", document.Assortment.Category);
        Assert.Equal("SKU-A", document.Assortment.Sku);
        Assert.Null(document.Stocks);
        Assert.Null(document.Ads);
        Assert.Equal(From, assortmentRepository.LastFrom);
        Assert.Equal(To, assortmentRepository.LastTo);
        Assert.Equal(Marketplace.Wb, assortmentRepository.LastMarketplace);
        Assert.Equal("report-assortment-2026-12-01_2026-12-07-wb.xlsx", job.FileName);
    }

    [Fact]
    public async Task ProcessAsync_StocksJob_BuildsStocksDocumentWithWarehouseFilter()
    {
        var repository = new FakeReportJobRepository();
        var exporter = new StubReportExporter([1]);
        var stocksRepository = new FakeStocksRepository();
        var job = ReportJob.Create(
            ReportJob.StocksType,
            Marketplace.Ozon,
            From,
            To,
            null,
            null,
            Now,
            category: "Кружки",
            sku: "SKU-B",
            warehouse: "FBO");
        repository.Jobs.Add(job);
        var processor = CreateProcessor(
            repository,
            new FakeMetricsRepository(),
            exporter,
            new FakeFileStorage(),
            new FixedTimeProvider(Now),
            stocksRepository: stocksRepository);

        var result = await processor.ProcessAsync(job.Id, CancellationToken.None);

        Assert.Equal(ReportExecutionStatus.Succeeded, result.Status);
        var document = Assert.Single(exporter.Documents);
        Assert.Equal(ReportJob.StocksType, document.Type);
        Assert.Equal(new ReportFilters("Кружки", "SKU-B", "FBO", null), document.Filters);
        Assert.Null(document.Summary);
        Assert.Null(document.Assortment);
        Assert.NotNull(document.Stocks);
        Assert.Equal("Кружки", document.Stocks.Category);
        Assert.Equal("SKU-B", document.Stocks.Sku);
        Assert.Equal("FBO", document.Stocks.Warehouse);
        Assert.Null(document.Ads);
        Assert.Equal(From, stocksRepository.LastFrom);
        Assert.Equal(To, stocksRepository.LastTo);
        Assert.Equal(Marketplace.Ozon, stocksRepository.LastMarketplace);
    }

    [Fact]
    public async Task ProcessAsync_AdsJob_BuildsAdsDocumentWithCampaignFilterAndPreviousPeriod()
    {
        var repository = new FakeReportJobRepository();
        var exporter = new StubReportExporter([1]);
        var metricsRepository = new FakeMetricsRepository();
        var adsRepository = new FakeAdsRepository();
        var job = ReportJob.Create(
            ReportJob.AdsType,
            null,
            From,
            To,
            null,
            null,
            Now,
            category: "Футболки",
            sku: "SKU-A",
            campaign: "camp-1");
        repository.Jobs.Add(job);
        var processor = CreateProcessor(
            repository,
            metricsRepository,
            exporter,
            new FakeFileStorage(),
            new FixedTimeProvider(Now),
            adsRepository: adsRepository);

        var result = await processor.ProcessAsync(job.Id, CancellationToken.None);

        Assert.Equal(ReportExecutionStatus.Succeeded, result.Status);
        var document = Assert.Single(exporter.Documents);
        Assert.Equal(ReportJob.AdsType, document.Type);
        Assert.Equal(new ReportFilters("Футболки", "SKU-A", null, "camp-1"), document.Filters);
        Assert.Null(document.Summary);
        Assert.Null(document.Assortment);
        Assert.Null(document.Stocks);
        Assert.NotNull(document.Ads);
        Assert.Equal("Футболки", document.Ads.Category);
        Assert.Equal("SKU-A", document.Ads.Sku);
        Assert.Equal("camp-1", document.Ads.Campaign);
        Assert.Equal(new DateOnly(2026, 11, 24), document.Ads.PreviousFrom);
        Assert.Equal(new DateOnly(2026, 11, 30), document.Ads.PreviousTo);
        Assert.Equal(new DateOnly(2026, 11, 24), adsRepository.LastFrom);
        Assert.Equal(To, adsRepository.LastTo);
        Assert.Null(adsRepository.LastMarketplace);
        Assert.Equal(new DateOnly(2026, 11, 24), metricsRepository.LastFrom);
        Assert.Equal(To, metricsRepository.LastTo);
    }

    [Fact]
    public async Task ProcessAsync_UnknownType_FailsSafelyWithoutUploading()
    {
        var repository = new FakeReportJobRepository();
        var exporter = new StubReportExporter([1]);
        var storage = new FakeFileStorage();
        var job = ReportJob.Create("bogus", null, From, To, null, null, Now);
        repository.Jobs.Add(job);
        var processor = CreateProcessor(
            repository,
            new FakeMetricsRepository(),
            exporter,
            storage,
            new FixedTimeProvider(Now));

        var result = await processor.ProcessAsync(job.Id, CancellationToken.None);

        Assert.Equal(ReportExecutionStatus.Failed, result.Status);
        Assert.Equal(ReportStatus.Failed, job.Status);
        Assert.Equal(ReportJob.DefaultFailureMessage, job.Error);
        Assert.Empty(exporter.Documents);
        Assert.Empty(storage.Keys);
    }

    [Fact]
    public void BuildFileName_OmitsMarketplaceSuffixWhenNotFiltered()
    {
        var job = ReportJob.Create("summary", marketplace: null, From, To, null, null, Now);

        Assert.Equal("report-summary-2026-12-01_2026-12-07.xlsx", ReportProcessor.BuildFileName(job));
    }

    [Fact]
    public async Task ProcessAsync_WhenExporterFails_MarksFailedWithSafeMessage()
    {
        var repository = new FakeReportJobRepository();
        var storage = new FakeFileStorage();
        var exporter = new StubReportExporter([], new InvalidOperationException("boom-secret"));
        var job = ReportJob.Create("summary", null, From, To, null, null, Now);
        repository.Jobs.Add(job);
        var processor = CreateProcessor(
            repository,
            new FakeMetricsRepository(),
            exporter,
            storage,
            new FixedTimeProvider(Now));

        var result = await processor.ProcessAsync(job.Id, CancellationToken.None);

        Assert.Equal(ReportExecutionStatus.Failed, result.Status);
        Assert.Null(result.Content);
        Assert.IsType<InvalidOperationException>(result.Failure);
        Assert.Equal(ReportStatus.Failed, job.Status);
        Assert.Equal(ReportJob.DefaultFailureMessage, job.Error);
        Assert.DoesNotContain("boom-secret", job.Error, StringComparison.Ordinal);
        Assert.Equal(Now, job.CompletedAt);
        Assert.Empty(storage.Keys);
        Assert.Equal(2, repository.SaveChangesCalls);
    }

    [Fact]
    public async Task ProcessAsync_WhenStorageFails_MarksFailedWithSafeMessage()
    {
        var repository = new FakeReportJobRepository();
        var storage = new FakeFileStorage
        {
            PutFailure = _ => new StorageException("File storage write failed."),
        };
        var job = ReportJob.Create("summary", null, From, To, null, null, Now);
        repository.Jobs.Add(job);
        var processor = CreateProcessor(
            repository,
            new FakeMetricsRepository(),
            new StubReportExporter([9, 9]),
            storage,
            new FixedTimeProvider(Now));

        var result = await processor.ProcessAsync(job.Id, CancellationToken.None);

        Assert.Equal(ReportExecutionStatus.Failed, result.Status);
        Assert.Equal(ReportStatus.Failed, job.Status);
        Assert.Equal(ReportJob.DefaultFailureMessage, job.Error);
        Assert.Empty(storage.Keys);
        Assert.Equal(2, repository.SaveChangesCalls);
    }

    [Fact]
    public async Task ProcessAsync_AlreadyProcessedOrMissingJob_DoesNothing()
    {
        var repository = new FakeReportJobRepository();
        var exporter = new StubReportExporter([1]);
        var storage = new FakeFileStorage();
        var time = new FixedTimeProvider(Now);
        var done = ReportJob.Create("summary", null, From, To, null, null, Now);
        done.Start(Now);
        done.Complete("reports/a.xlsx", "a.xlsx", 1, Now.AddDays(1), Now);
        repository.Jobs.Add(done);
        var processor = CreateProcessor(repository, new FakeMetricsRepository(), exporter, storage, time);
        var savesBefore = repository.SaveChangesCalls;

        var skipped = await processor.ProcessAsync(done.Id, CancellationToken.None);
        var missing = await processor.ProcessAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.Equal(ReportExecutionStatus.Skipped, skipped.Status);
        Assert.Equal(ReportExecutionStatus.NotFound, missing.Status);
        Assert.Empty(exporter.Documents);
        Assert.Empty(storage.Keys);
        Assert.Equal(savesBefore, repository.SaveChangesCalls);
    }

    private static ReportProcessor CreateProcessor(
        FakeReportJobRepository repository,
        FakeMetricsRepository metricsRepository,
        StubReportExporter exporter,
        FakeFileStorage storage,
        FixedTimeProvider timeProvider,
        FakeAssortmentRepository? assortmentRepository = null,
        FakeStocksRepository? stocksRepository = null,
        FakeAdsRepository? adsRepository = null)
        => new(
            repository,
            new SummaryMetricsService(metricsRepository),
            new AssortmentMetricsService(
                assortmentRepository ?? new FakeAssortmentRepository(),
                new AssortmentOptions()),
            new StocksMetricsService(stocksRepository ?? new FakeStocksRepository()),
            new AdsMetricsService(adsRepository ?? new FakeAdsRepository(), metricsRepository),
            exporter,
            storage,
            new ReportOptions(),
            timeProvider);

    private sealed class StubReportExporter(byte[] bytes, Exception? failure = null) : IReportExporter
    {
        public List<ReportDocument> Documents { get; } = [];

        public byte[] Export(ReportDocument document)
        {
            Documents.Add(document);
            if (failure is not null)
            {
                throw failure;
            }

            return bytes;
        }
    }
}
