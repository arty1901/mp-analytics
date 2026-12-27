using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Auth;
using MpAnalytics.Core.Costs;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Core.Ozon;
using MpAnalytics.Core.Reports;
using MpAnalytics.Core.Storage;
using MpAnalytics.Core.Sync;
using MpAnalytics.Core.Wb;
using MpAnalytics.Infrastructure.Persistence;

namespace MpAnalytics.Api.Startup;

public static class DevelopmentDataInitializer
{
    public static async Task InitializeDevelopmentDataAsync(this WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await dbContext.Database.MigrateAsync();

        var timeProvider = scope.ServiceProvider.GetRequiredService<TimeProvider>();
        var loggerFactory = scope.ServiceProvider.GetRequiredService<ILoggerFactory>();
        var logger = loggerFactory.CreateLogger(nameof(DevelopmentDataInitializer));

        var syncRunRepository = scope.ServiceProvider.GetRequiredService<ISyncRunRepository>();
        var abandonedRuns = await syncRunRepository.FailAbandonedAsync(
            timeProvider.GetUtcNow(),
            CancellationToken.None);
        if (abandonedRuns > 0)
        {
            DevelopmentDataInitializerLog.AbandonedSyncRuns(logger, abandonedRuns);
        }

        var repository = scope.ServiceProvider.GetRequiredService<IAllowlistRepository>();
        var devOptions = scope.ServiceProvider.GetRequiredService<IOptions<DevOptions>>().Value;
        var username = TelegramUsername.Normalize(devOptions.AllowlistUsername)
            ?? throw new InvalidOperationException(
                "Dev:AllowlistUsername must contain a valid username.");

        await repository.GetOrCreateAsync(
            username,
            timeProvider.GetUtcNow(),
            CancellationToken.None);

        await SeedMockWbAccountAsync(scope.ServiceProvider, devOptions, logger);
        await SeedMockOzonAccountAsync(scope.ServiceProvider, devOptions, logger);
        await SeedMockCostsAsync(scope.ServiceProvider, devOptions, timeProvider, logger);
        await EnsureStorageBucketAsync(scope.ServiceProvider, logger);
    }

    private static async Task EnsureStorageBucketAsync(IServiceProvider services, ILogger logger)
    {
        var storage = services.GetRequiredService<IFileStorage>();
        await storage.EnsureBucketAsync(CancellationToken.None);
        var reportsOptions = services.GetRequiredService<IOptions<ReportOptions>>().Value;
        try
        {
            await storage.SetPrefixExpirationAsync(
                "reports/",
                reportsOptions.RetentionDays,
                CancellationToken.None);
        }
        catch (StorageException)
        {
            DevelopmentDataInitializerLog.StorageLifecycleFailed(logger);
        }

        var reportJobs = services.GetRequiredService<IReportJobRepository>();
        var timeProvider = services.GetRequiredService<TimeProvider>();
        var abandonedJobs = await reportJobs.FailAbandonedAsync(
            timeProvider.GetUtcNow(),
            CancellationToken.None);
        if (abandonedJobs > 0)
        {
            DevelopmentDataInitializerLog.AbandonedReportJobs(logger, abandonedJobs);
        }

        DevelopmentDataInitializerLog.StorageBucketReady(logger);
    }

    private static async Task SeedMockWbAccountAsync(
        IServiceProvider services,
        DevOptions devOptions,
        ILogger logger)
    {
        if (!devOptions.SeedMockWbAccount)
        {
            return;
        }

        var wbOptions = services.GetRequiredService<IOptions<WbOptions>>().Value;
        if (!wbOptions.IsMock)
        {
            return;
        }

        var tokenService = services.GetRequiredService<WbTokenService>();
        var status = await tokenService.GetStatusAsync(CancellationToken.None);
        if (status.Configured)
        {
            return;
        }

        var result = await tokenService.SetTokenAsync("dev-mock-wb-token", CancellationToken.None);
        if (result.Status == WbTokenUpdateStatus.Updated)
        {
            DevelopmentDataInitializerLog.SeededMockWbAccount(logger);
        }
    }

    private static async Task SeedMockOzonAccountAsync(
        IServiceProvider services,
        DevOptions devOptions,
        ILogger logger)
    {
        if (!devOptions.SeedMockOzonAccount)
        {
            return;
        }

        var ozonOptions = services.GetRequiredService<IOptions<OzonOptions>>().Value;
        if (!ozonOptions.IsMock)
        {
            return;
        }

        var credentialsService = services.GetRequiredService<OzonCredentialsService>();
        var status = await credentialsService.GetStatusAsync(CancellationToken.None);
        if (status.Configured)
        {
            return;
        }

        var result = await credentialsService.SetCredentialsAsync(
            "dev-mock-ozon-client",
            "dev-mock-ozon-api-key",
            "dev-mock-ozon-performance-key",
            CancellationToken.None);
        if (result.Status == OzonCredentialsUpdateStatus.Updated)
        {
            DevelopmentDataInitializerLog.SeededMockOzonAccount(logger);
        }
    }

    private static readonly (string Sku, decimal Cost)[] MockCosts =
    [
        ("TSH-BASIC-01", 516m),
        ("TSH-GRAPHIC-02", 596m),
        ("TSH-LONGSLEEVE-03", 676m),
        ("HD-BASIC-01", 1316m),
        ("HD-ZIP-02", 1596m),
        ("MUG-CERAMIC-01", 236m),
        ("MUG-COLOR-02", 276m),
        ("THERMO-500-01", 756m),
        ("THERMO-350-02", 596m),
        ("BAG-CANVAS-01", 196m),
        ("CAP-BASE-01", 396m),
        ("CAP-WINTER-02", 516m),
        ("OZON-MUG-COLOR-450", 276m),
        ("OZON-EXCLUSIVE-01", 636m),
    ];

    private static async Task SeedMockCostsAsync(
        IServiceProvider services,
        DevOptions devOptions,
        TimeProvider timeProvider,
        ILogger logger)
    {
        if (!devOptions.SeedMockCosts)
        {
            return;
        }

        var wbOptions = services.GetRequiredService<IOptions<WbOptions>>().Value;
        var ozonOptions = services.GetRequiredService<IOptions<OzonOptions>>().Value;
        if (!wbOptions.IsMock || !ozonOptions.IsMock)
        {
            return;
        }

        var costService = services.GetRequiredService<CostHistoryService>();
        var effectiveFrom = MoscowTime.ToDate(timeProvider.GetUtcNow()).AddDays(-60);
        foreach (var (sku, cost) in MockCosts)
        {
            await costService.SetCostAsync(
                sku,
                cost,
                45m,
                25m,
                effectiveFrom,
                "dev mock",
                actorUserId: null,
                CancellationToken.None);
        }

        DevelopmentDataInitializerLog.SeededMockCosts(logger, MockCosts.Length);
    }
}

internal static partial class DevelopmentDataInitializerLog
{
    [LoggerMessage(EventId = 2030, Level = LogLevel.Warning,
        Message = "Marked {Count} abandoned sync runs as failed")]
    public static partial void AbandonedSyncRuns(ILogger logger, int count);

    [LoggerMessage(EventId = 2031, Level = LogLevel.Information,
        Message = "Seeded mock WB account for development")]
    public static partial void SeededMockWbAccount(ILogger logger);

    [LoggerMessage(EventId = 2032, Level = LogLevel.Information,
        Message = "Seeded mock Ozon account for development")]
    public static partial void SeededMockOzonAccount(ILogger logger);

    [LoggerMessage(EventId = 2033, Level = LogLevel.Information,
        Message = "Seeded mock costs for {Count} SKUs for development")]
    public static partial void SeededMockCosts(ILogger logger, int count);

    [LoggerMessage(EventId = 2034, Level = LogLevel.Information,
        Message = "Storage bucket is ready")]
    public static partial void StorageBucketReady(ILogger logger);

    [LoggerMessage(EventId = 2035, Level = LogLevel.Warning,
        Message = "Failed to configure storage lifecycle for reports")]
    public static partial void StorageLifecycleFailed(ILogger logger);

    [LoggerMessage(EventId = 2095, Level = LogLevel.Warning,
        Message = "Marked {Count} abandoned report jobs as failed")]
    public static partial void AbandonedReportJobs(ILogger logger, int count);
}
