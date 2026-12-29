using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Analytics;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Core.Reports;
using MpAnalytics.Core.Storage;

namespace MpAnalytics.UnitTests.Reports;

public sealed class ReportProcessorTests
{
    private static readonly Guid WorkspaceId = Guid.Parse("018f6b8e-2f5b-7c34-9c2e-2d3c4b5a6978");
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
        var job = ReportJob.Create("summary", Marketplace.Wb, From, To, null, null, Now, workspaceId: WorkspaceId);
        repository.Jobs.Add(job);
        var processor = CreateProcessor(repository, metricsRepository, exporter, storage, time);

        var result = await processor.ProcessAsync(job.Id, CancellationToken.None);

        Assert.Equal(ReportExecutionStatus.Succeeded, result.Status);
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, result.Content);
        Assert.Null(result.Failure);
        Assert.Equal(ReportStatus.Succeeded, job.Status);
        Assert.Equal($"workspaces/{WorkspaceId:D}/reports/2026/12/{job.Id}.xlsx", job.ObjectKey);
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
    public async Task ProcessAsync_SummaryJob_AppliesCategoryAndSkuFilters()
    {
        var repository = new FakeReportJobRepository();
        var exporter = new StubReportExporter([1]);
        var productA = Guid.CreateVersion7();
        var productB = Guid.CreateVersion7();
        var metricsRepository = new FakeMetricsRepository
        {
            Facts = new MetricsFacts(
                [
                    new OrderLineFact(
                        new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero),
                        1000m,
                        1,
                        false,
                        "order-1",
                        Marketplace.Wb,
                        productA,
                        "SKU-A"),
                    new OrderLineFact(
                        new DateTimeOffset(2026, 12, 2, 11, 0, 0, TimeSpan.Zero),
                        700m,
                        1,
                        false,
                        "order-2",
                        Marketplace.Wb,
                        productB,
                        "SKU-B"),
                ],
                [],
                [
                    new ProductFact(productA, Marketplace.Wb, "wb-a", "SKU-A", "Футболка", "Одежда"),
                    new ProductFact(productB, Marketplace.Wb, "wb-b", "SKU-B", "Кружка", "Посуда"),
                ],
                []),
        };
        var categoryJob = ReportJob.Create(
            ReportJob.SummaryType,
            Marketplace.Wb,
            From,
            To,
            null,
            null,
            Now,
            category: "Одежда", workspaceId: WorkspaceId);
        var skuJob = ReportJob.Create(
            ReportJob.SummaryType,
            Marketplace.Wb,
            From,
            To,
            null,
            null,
            Now,
            sku: "SKU-B", workspaceId: WorkspaceId);
        repository.Jobs.AddRange(categoryJob, skuJob);
        var processor = CreateProcessor(
            repository,
            metricsRepository,
            exporter,
            new FakeFileStorage(),
            new FixedTimeProvider(Now));

        var categoryResult = await processor.ProcessAsync(categoryJob.Id, CancellationToken.None);
        var skuResult = await processor.ProcessAsync(skuJob.Id, CancellationToken.None);

        Assert.Equal(ReportExecutionStatus.Succeeded, categoryResult.Status);
        Assert.Equal(ReportExecutionStatus.Succeeded, skuResult.Status);
        var categoryDocument = exporter.Documents[0];
        Assert.Equal(1000m, categoryDocument.Summary!.Current.GmvOrdered);
        Assert.Equal("SKU-A", Assert.Single(categoryDocument.Summary.BySku).VendorCode);
        var skuDocument = exporter.Documents[1];
        Assert.Equal(700m, skuDocument.Summary!.Current.GmvOrdered);
        Assert.Equal("SKU-B", Assert.Single(skuDocument.Summary.BySku).VendorCode);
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
            sku: "SKU-A", workspaceId: WorkspaceId);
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
            warehouse: "FBO", workspaceId: WorkspaceId);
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
            campaign: "camp-1", workspaceId: WorkspaceId);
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
    public async Task ProcessAsync_FunnelReviewsSearchPricesJobs_BuildExpectedDocuments()
    {
        var repository = new FakeReportJobRepository();
        var exporter = new StubReportExporter([1]);
        var metricsRepository = new FakeMetricsRepository();
        var funnelRepository = new FakeFunnelRepository();
        var reviewsRepository = new FakeReviewsRepository();
        var searchRepository = new FakeSearchRepository();
        var pricesRepository = new FakePricesRepository();
        var processor = CreateProcessor(
            repository,
            metricsRepository,
            exporter,
            new FakeFileStorage(),
            new FixedTimeProvider(Now),
            funnelRepository: funnelRepository,
            reviewsRepository: reviewsRepository,
            searchRepository: searchRepository,
            pricesRepository: pricesRepository);
        var cases = new[]
        {
            ReportJob.FunnelType,
            ReportJob.ReviewsType,
            ReportJob.SearchType,
            ReportJob.PricesType,
        };

        foreach (var type in cases)
        {
            var job = ReportJob.Create(
                type,
                Marketplace.Wb,
                From,
                To,
                null,
                null,
                Now,
                category: "Футболки",
                sku: "SKU-A", workspaceId: WorkspaceId);
            repository.Jobs.Add(job);
            var result = await processor.ProcessAsync(job.Id, CancellationToken.None);

            Assert.Equal(ReportExecutionStatus.Succeeded, result.Status);
            var document = exporter.Documents[^1];
            Assert.Equal(type, document.Type);
            Assert.Equal(new ReportFilters("Футболки", "SKU-A", null, null), document.Filters);
            Assert.Equal($"report-{type}-2026-12-01_2026-12-07-wb.xlsx", job.FileName);
            switch (type)
            {
                case ReportJob.FunnelType:
                    Assert.NotNull(document.Funnel);
                    Assert.Equal("Футболки", document.Funnel.Category);
                    Assert.Equal("SKU-A", document.Funnel.Sku);
                    Assert.Equal(new DateOnly(2026, 11, 24), document.Funnel.PreviousFrom);
                    Assert.Null(document.Reviews);
                    break;
                case ReportJob.ReviewsType:
                    Assert.NotNull(document.Reviews);
                    Assert.Equal("Футболки", document.Reviews.Category);
                    Assert.Equal("SKU-A", document.Reviews.Sku);
                    Assert.Equal(new DateOnly(2026, 11, 24), document.Reviews.PreviousFrom);
                    Assert.Null(document.Funnel);
                    break;
                case ReportJob.SearchType:
                    Assert.NotNull(document.Search);
                    Assert.Equal("Футболки", document.Search.Category);
                    Assert.Equal("SKU-A", document.Search.Sku);
                    Assert.Equal(new DateOnly(2026, 11, 24), document.Search.PreviousFrom);
                    Assert.Null(document.Reviews);
                    break;
                default:
                    Assert.NotNull(document.Prices);
                    Assert.Equal("Футболки", document.Prices.Category);
                    Assert.Equal("SKU-A", document.Prices.Sku);
                    Assert.Null(document.Search);
                    break;
            }
        }

        Assert.Equal(new DateOnly(2026, 11, 24), funnelRepository.LastFrom);
        Assert.Equal(To, funnelRepository.LastTo);
        Assert.Equal(Marketplace.Wb, funnelRepository.LastMarketplace);
        Assert.Equal(new DateOnly(2026, 11, 24), reviewsRepository.LastFrom);
        Assert.Equal(new DateOnly(2026, 11, 24), searchRepository.LastFrom);
        Assert.Equal(new DateOnly(2026, 11, 24), metricsRepository.LastFrom);
        Assert.Equal(From, pricesRepository.LastFrom);
        Assert.Equal(To, pricesRepository.LastTo);
        Assert.Equal(Marketplace.Wb, pricesRepository.LastMarketplace);
    }

    [Fact]
    public async Task ProcessAsync_FinanceAndSuppliesJobs_BuildExpectedDocuments()
    {
        var repository = new FakeReportJobRepository();
        var exporter = new StubReportExporter([1]);
        var metricsRepository = new FakeMetricsRepository();
        var adsRepository = new FakeAdsRepository();
        var financeRepository = new FakeFinanceRepository();
        var suppliesRepository = new FakeSuppliesRepository();
        var processor = CreateProcessor(
            repository,
            metricsRepository,
            exporter,
            new FakeFileStorage(),
            new FixedTimeProvider(Now),
            adsRepository: adsRepository,
            financeRepository: financeRepository,
            suppliesRepository: suppliesRepository);
        var financeJob = ReportJob.Create(
            ReportJob.FinanceType,
            Marketplace.Ozon,
            From,
            To,
            null,
            null,
            Now,
            category: "Футболки",
            sku: "SKU-B", workspaceId: WorkspaceId);
        var suppliesJob = ReportJob.Create(
            ReportJob.SuppliesType,
            Marketplace.Wb,
            From,
            To,
            null,
            null,
            Now,
            warehouse: "Коледино", workspaceId: WorkspaceId);
        repository.Jobs.AddRange(financeJob, suppliesJob);

        var financeResult = await processor.ProcessAsync(financeJob.Id, CancellationToken.None);
        var suppliesResult = await processor.ProcessAsync(suppliesJob.Id, CancellationToken.None);

        Assert.Equal(ReportExecutionStatus.Succeeded, financeResult.Status);
        Assert.Equal(ReportExecutionStatus.Succeeded, suppliesResult.Status);
        var financeDocument = exporter.Documents[0];
        Assert.Equal(ReportJob.FinanceType, financeDocument.Type);
        Assert.Equal(new ReportFilters("Футболки", "SKU-B", null, null), financeDocument.Filters);
        Assert.NotNull(financeDocument.Finance);
        Assert.Equal("SKU-B", financeDocument.Finance.Sku);
        Assert.Equal(new DateOnly(2026, 11, 24), financeDocument.Finance.PreviousFrom);
        Assert.Null(financeDocument.Supplies);
        Assert.Equal(new DateOnly(2026, 11, 24), financeRepository.LastFrom);
        Assert.Equal(new DateOnly(2026, 11, 24), metricsRepository.LastFrom);
        Assert.Equal(new DateOnly(2026, 11, 24), adsRepository.LastFrom);

        var suppliesDocument = exporter.Documents[1];
        Assert.Equal(ReportJob.SuppliesType, suppliesDocument.Type);
        Assert.Equal(new ReportFilters(null, null, "Коледино", null), suppliesDocument.Filters);
        Assert.NotNull(suppliesDocument.Supplies);
        Assert.Equal("Коледино", suppliesDocument.Supplies.Warehouse);
        Assert.Equal(new DateOnly(2026, 11, 24), suppliesDocument.Supplies.PreviousFrom);
        Assert.Null(suppliesDocument.Finance);
        Assert.Equal(new DateOnly(2026, 11, 24), suppliesRepository.LastFrom);
        Assert.Equal(To, suppliesRepository.LastTo);
    }

    [Fact]
    public async Task ProcessAsync_UnknownType_FailsSafelyWithoutUploading()
    {
        var repository = new FakeReportJobRepository();
        var exporter = new StubReportExporter([1]);
        var storage = new FakeFileStorage();
        var job = ReportJob.Create("bogus", null, From, To, null, null, Now, workspaceId: WorkspaceId);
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
        var job = ReportJob.Create("summary", marketplace: null, From, To, null, null, Now, workspaceId: WorkspaceId);

        Assert.Equal("report-summary-2026-12-01_2026-12-07.xlsx", ReportProcessor.BuildFileName(job));
    }

    [Fact]
    public async Task ProcessAsync_WhenExporterFails_MarksFailedWithSafeMessage()
    {
        var repository = new FakeReportJobRepository();
        var storage = new FakeFileStorage();
        var exporter = new StubReportExporter([], new InvalidOperationException("boom-secret"));
        var job = ReportJob.Create("summary", null, From, To, null, null, Now, workspaceId: WorkspaceId);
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
    public async Task ProcessAsync_WhenFinalSaveFails_DeletesUploadedFileAndAttemptsToMarkFailed()
    {
        var repository = new FakeReportJobRepository();
        var storage = new FakeFileStorage();
        var job = ReportJob.Create("summary", null, From, To, null, null, Now, workspaceId: WorkspaceId);
        repository.Jobs.Add(job);
        repository.SaveException = new InvalidOperationException("db down");
        var processor = CreateProcessor(
            repository,
            new FakeMetricsRepository(),
            new StubReportExporter([1, 2]),
            storage,
            new FixedTimeProvider(Now));

        var result = await processor.ProcessAsync(job.Id, CancellationToken.None);

        Assert.Equal(ReportExecutionStatus.Failed, result.Status);
        Assert.IsType<InvalidOperationException>(result.Failure);
        Assert.Equal(1, repository.TryFailCalls);
        Assert.Empty(storage.Objects);
    }

    [Fact]
    public async Task ProcessAsync_WhenStorageFails_MarksFailedWithSafeMessage()
    {
        var repository = new FakeReportJobRepository();
        var storage = new FakeFileStorage
        {
            PutFailure = _ => new StorageException("File storage write failed."),
        };
        var job = ReportJob.Create("summary", null, From, To, null, null, Now, workspaceId: WorkspaceId);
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
        var done = ReportJob.Create("summary", null, From, To, null, null, Now, workspaceId: WorkspaceId);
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
        FakeAdsRepository? adsRepository = null,
        FakeFunnelRepository? funnelRepository = null,
        FakeReviewsRepository? reviewsRepository = null,
        FakeSearchRepository? searchRepository = null,
        FakeFinanceRepository? financeRepository = null,
        FakeSuppliesRepository? suppliesRepository = null,
        FakePricesRepository? pricesRepository = null)
    {
        var ads = adsRepository ?? new FakeAdsRepository();
        return new ReportProcessor(
            repository,
            new SummaryMetricsService(metricsRepository),
            new AssortmentMetricsService(
                assortmentRepository ?? new FakeAssortmentRepository(),
                new AssortmentOptions()),
            new StocksMetricsService(stocksRepository ?? new FakeStocksRepository()),
            new AdsMetricsService(ads, metricsRepository),
            new FunnelMetricsService(funnelRepository ?? new FakeFunnelRepository()),
            new ReviewsMetricsService(reviewsRepository ?? new FakeReviewsRepository()),
            new SearchMetricsService(searchRepository ?? new FakeSearchRepository(), metricsRepository),
            new FinanceMetricsService(
                financeRepository ?? new FakeFinanceRepository(),
                metricsRepository,
                ads),
            new SuppliesMetricsService(suppliesRepository ?? new FakeSuppliesRepository()),
            new PricesMetricsService(pricesRepository ?? new FakePricesRepository()),
            exporter,
            storage,
            new ReportOptions(),
            timeProvider);
    }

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
