using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Auth;
using MpAnalytics.Core.Ozon;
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
}
