using System.Globalization;
using MpAnalytics.Core.Analytics;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Core.Storage;

namespace MpAnalytics.Core.Reports;

public sealed class ReportProcessor(
    IReportJobRepository repository,
    SummaryMetricsService metricsService,
    AssortmentMetricsService assortmentMetricsService,
    StocksMetricsService stocksMetricsService,
    AdsMetricsService adsMetricsService,
    FunnelMetricsService funnelMetricsService,
    ReviewsMetricsService reviewsMetricsService,
    SearchMetricsService searchMetricsService,
    FinanceMetricsService financeMetricsService,
    SuppliesMetricsService suppliesMetricsService,
    PricesMetricsService pricesMetricsService,
    IReportExporter exporter,
    IFileStorage storage,
    ReportOptions options,
    TimeProvider timeProvider)
{
    public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public async Task<ReportExecutionResult> ProcessAsync(
        Guid jobId,
        CancellationToken cancellationToken)
    {
        var job = await repository.FindByIdAsync(jobId, cancellationToken);
        if (job is null)
        {
            return new ReportExecutionResult(ReportExecutionStatus.NotFound, null, null);
        }

        if (job.Status != ReportStatus.Queued)
        {
            return new ReportExecutionResult(ReportExecutionStatus.Skipped, job, null);
        }

        var startedAt = timeProvider.GetUtcNow();
        job.Start(startedAt);
        await repository.SaveChangesAsync(cancellationToken);

        try
        {
            var document = await BuildDocumentAsync(job, startedAt, cancellationToken);
            var content = exporter.Export(document);
            var completedAt = timeProvider.GetUtcNow();
            var objectKey = BuildObjectKey(job, completedAt);
            await storage.PutAsync(objectKey, content, ContentType, cancellationToken);
            job.Complete(
                objectKey,
                BuildFileName(job),
                content.LongLength,
                completedAt.AddDays(options.RetentionDays),
                completedAt);
            await repository.SaveChangesAsync(cancellationToken);
            return new ReportExecutionResult(ReportExecutionStatus.Succeeded, job, content);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            job.Fail(ReportJob.DefaultFailureMessage, timeProvider.GetUtcNow());
            await repository.SaveChangesAsync(CancellationToken.None);
            return new ReportExecutionResult(ReportExecutionStatus.Failed, job, null, exception);
        }
    }

    private async Task<ReportDocument> BuildDocumentAsync(
        ReportJob job,
        DateTimeOffset generatedAt,
        CancellationToken cancellationToken)
    {
        var filters = new ReportFilters(job.Category, job.Sku, job.Warehouse, job.Campaign);
        return job.Type switch
        {
            ReportJob.SummaryType => new ReportDocument(
                job.Type,
                job.PeriodFrom,
                job.PeriodTo,
                job.Marketplace,
                filters,
                generatedAt,
                await metricsService.GetSummaryAsync(
                    new MetricsQuery(
                        job.PeriodFrom,
                        job.PeriodTo,
                        job.Marketplace,
                        job.Category,
                        job.Sku),
                    cancellationToken),
                null,
                null,
                null),
            ReportJob.AssortmentType => new ReportDocument(
                job.Type,
                job.PeriodFrom,
                job.PeriodTo,
                job.Marketplace,
                filters,
                generatedAt,
                null,
                await assortmentMetricsService.GetAsync(
                    new AssortmentQuery(
                        job.PeriodFrom,
                        job.PeriodTo,
                        job.Marketplace,
                        job.Category,
                        job.Sku),
                    cancellationToken),
                null,
                null),
            ReportJob.StocksType => new ReportDocument(
                job.Type,
                job.PeriodFrom,
                job.PeriodTo,
                job.Marketplace,
                filters,
                generatedAt,
                null,
                null,
                await stocksMetricsService.GetAsync(
                    new StocksQuery(
                        job.PeriodFrom,
                        job.PeriodTo,
                        job.Marketplace,
                        job.Category,
                        job.Sku,
                        job.Warehouse),
                    cancellationToken),
                null),
            ReportJob.AdsType => new ReportDocument(
                job.Type,
                job.PeriodFrom,
                job.PeriodTo,
                job.Marketplace,
                filters,
                generatedAt,
                null,
                null,
                null,
                await adsMetricsService.GetAsync(
                    new AdsQuery(
                        job.PeriodFrom,
                        job.PeriodTo,
                        job.Marketplace,
                        job.Category,
                        job.Sku,
                        job.Campaign),
                    cancellationToken)),
            ReportJob.FunnelType => new ReportDocument(
                job.Type,
                job.PeriodFrom,
                job.PeriodTo,
                job.Marketplace,
                filters,
                generatedAt,
                null,
                null,
                null,
                null,
                Funnel: await funnelMetricsService.GetAsync(
                    new FunnelQuery(
                        job.PeriodFrom,
                        job.PeriodTo,
                        job.Marketplace,
                        job.Category,
                        job.Sku),
                    cancellationToken)),
            ReportJob.ReviewsType => new ReportDocument(
                job.Type,
                job.PeriodFrom,
                job.PeriodTo,
                job.Marketplace,
                filters,
                generatedAt,
                null,
                null,
                null,
                null,
                Reviews: await reviewsMetricsService.GetAsync(
                    new ReviewsQuery(
                        job.PeriodFrom,
                        job.PeriodTo,
                        job.Marketplace,
                        job.Category,
                        job.Sku),
                    cancellationToken)),
            ReportJob.SearchType => new ReportDocument(
                job.Type,
                job.PeriodFrom,
                job.PeriodTo,
                job.Marketplace,
                filters,
                generatedAt,
                null,
                null,
                null,
                null,
                Search: await searchMetricsService.GetAsync(
                    new SearchQuery(
                        job.PeriodFrom,
                        job.PeriodTo,
                        job.Marketplace,
                        job.Category,
                        job.Sku),
                    cancellationToken)),
            ReportJob.FinanceType => new ReportDocument(
                job.Type,
                job.PeriodFrom,
                job.PeriodTo,
                job.Marketplace,
                filters,
                generatedAt,
                null,
                null,
                null,
                null,
                Finance: await financeMetricsService.GetAsync(
                    new FinanceQuery(
                        job.PeriodFrom,
                        job.PeriodTo,
                        job.Marketplace,
                        job.Category,
                        job.Sku),
                    cancellationToken)),
            ReportJob.SuppliesType => new ReportDocument(
                job.Type,
                job.PeriodFrom,
                job.PeriodTo,
                job.Marketplace,
                filters,
                generatedAt,
                null,
                null,
                null,
                null,
                Supplies: await suppliesMetricsService.GetAsync(
                    new SuppliesQuery(
                        job.PeriodFrom,
                        job.PeriodTo,
                        job.Marketplace,
                        job.Warehouse),
                    cancellationToken)),
            ReportJob.PricesType => new ReportDocument(
                job.Type,
                job.PeriodFrom,
                job.PeriodTo,
                job.Marketplace,
                filters,
                generatedAt,
                null,
                null,
                null,
                null,
                Prices: await pricesMetricsService.GetAsync(
                    new PricesQuery(
                        job.PeriodFrom,
                        job.PeriodTo,
                        job.Marketplace,
                        job.Category,
                        job.Sku),
                    cancellationToken)),
            _ => throw new InvalidOperationException($"Unsupported report type '{job.Type}'."),
        };
    }

    public static string BuildFileName(ReportJob job)
    {
        var marketplaceSuffix = job.Marketplace is { } marketplace
            ? $"-{marketplace.ToString().ToLowerInvariant()}"
            : string.Empty;
        var from = job.PeriodFrom.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var to = job.PeriodTo.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return $"report-{job.Type}-{from}_{to}{marketplaceSuffix}.xlsx";
    }

    private static string BuildObjectKey(ReportJob job, DateTimeOffset now)
    {
        var year = now.UtcDateTime.ToString("yyyy", CultureInfo.InvariantCulture);
        var month = now.UtcDateTime.ToString("MM", CultureInfo.InvariantCulture);
        return $"reports/{year}/{month}/{job.Id}.xlsx";
    }
}
