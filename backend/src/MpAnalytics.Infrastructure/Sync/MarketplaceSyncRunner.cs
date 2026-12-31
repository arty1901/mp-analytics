using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Catalog;
using MpAnalytics.Core.Ozon;
using MpAnalytics.Core.Raw;
using MpAnalytics.Core.Sync;
using MpAnalytics.Core.Wb;
using MpAnalytics.Infrastructure.Persistence;

namespace MpAnalytics.Infrastructure.Sync;

internal sealed class SyncProgress
{
    private readonly List<SyncIssue> issues = [];

    public SyncCounts Counts { get; private set; } = SyncCounts.Zero;

    public IReadOnlyList<SyncIssue> Issues => issues;

    public void Set(SyncCounts counts) => Counts = counts;

    public void AddIssue(SyncIssue issue)
    {
        if (!issues.Contains(issue))
        {
            issues.Add(issue);
        }
    }
}

internal abstract partial class MarketplaceSyncRunner(
    AppDbContext dbContext,
    IAccountRepository accountRepository,
    ISyncRunRepository syncRunRepository,
    IAccountCredentialProtector credentialProtector,
    SyncUpsertStore upsertStore,
    ProductCatalogService catalogService,
    IOptions<SyncOptions> syncOptions,
    TimeProvider timeProvider,
    ILogger logger) : ISyncRunner
{
    public abstract Marketplace Marketplace { get; }

    protected abstract string DisplayName { get; }

    protected AppDbContext DbContext => dbContext;

    protected SyncUpsertStore Store => upsertStore;

    protected SyncOptions Options => syncOptions.Value;

    protected TimeProvider Time => timeProvider;

    public Task<SyncStartResult> StartAsync(
        SyncRunType type,
        SyncTrigger trigger,
        CancellationToken cancellationToken)
        => StartCoreAsync(type, blocks: null, trigger, cancellationToken);

    public Task<SyncStartResult> StartAsync(
        IReadOnlyList<string> blocks,
        SyncTrigger trigger,
        CancellationToken cancellationToken)
    {
        if (!SyncBlockCatalog.TryNormalize(
                Marketplace,
                blocks,
                out var normalized,
                out var invalid))
        {
            return Task.FromResult(new SyncStartResult(
                SyncStartStatus.InvalidBlocks,
                null,
                null,
                $"Неизвестный блок синхронизации: {string.Join(", ", invalid)}."));
        }

        if (normalized.Count == 0)
        {
            return Task.FromResult(new SyncStartResult(
                SyncStartStatus.InvalidBlocks,
                null,
                null,
                "Не выбран ни один блок синхронизации."));
        }

        return StartCoreAsync(SyncRunType.Selected, normalized, trigger, cancellationToken);
    }

    public async Task<SyncStartResult> RunNowAsync(
        SyncRunType type,
        SyncTrigger trigger,
        CancellationToken cancellationToken)
    {
        var startResult = await StartAsync(type, trigger, cancellationToken);
        if (startResult.Status == SyncStartStatus.Started && startResult.Run is not null)
        {
            await ExecuteAsync(startResult.Run.Id, cancellationToken);
        }

        return startResult;
    }

    public async Task<SyncStartResult> RunNowAsync(
        IReadOnlyList<string> blocks,
        SyncTrigger trigger,
        CancellationToken cancellationToken)
    {
        var startResult = await StartAsync(blocks, trigger, cancellationToken);
        if (startResult.Status == SyncStartStatus.Started && startResult.Run is not null)
        {
            await ExecuteAsync(startResult.Run.Id, cancellationToken);
        }

        return startResult;
    }

    private async Task<SyncStartResult> StartCoreAsync(
        SyncRunType type,
        IReadOnlyList<string>? blocks,
        SyncTrigger trigger,
        CancellationToken cancellationToken)
    {
        var account = await accountRepository.FindDefaultAsync(Marketplace, cancellationToken);
        if (account is null || !account.IsActive || !account.HasCredentials)
        {
            return new SyncStartResult(SyncStartStatus.NotConfigured, null, null);
        }

        if (blocks is { Count: > 0 }
            && TryDecryptCredentials(account, out var credentialsJson)
            && FindUnavailableBlockReason(blocks, credentialsJson) is { } unavailableReason)
        {
            return new SyncStartResult(
                SyncStartStatus.InvalidBlocks,
                null,
                null,
                unavailableReason);
        }

        var now = timeProvider.GetUtcNow();
        var run = blocks is { Count: > 0 }
            ? await syncRunRepository.TryStartSelectedAsync(
                account.Id,
                blocks,
                trigger,
                now,
                cancellationToken)
            : await syncRunRepository.TryStartAsync(
                account.Id,
                type,
                trigger,
                now,
                cancellationToken);
        if (run is null)
        {
            var activeRun = await syncRunRepository.GetActiveAsync(account.Id, cancellationToken);
            return new SyncStartResult(SyncStartStatus.AlreadyRunning, null, activeRun);
        }

        return new SyncStartResult(SyncStartStatus.Started, run, null);
    }

    public async Task ExecuteAsync(Guid runId, CancellationToken cancellationToken)
    {
        var progress = new SyncProgress();
        SyncRun? run = null;
        try
        {
            run = await syncRunRepository.GetAsync(runId, cancellationToken);
            if (run is null)
            {
                throw new InvalidOperationException($"Sync run '{runId}' was not found.");
            }

            if (run.Status != SyncRunStatus.Running)
            {
                return;
            }

            var account = await accountRepository.FindByIdAsync(run.AccountId, cancellationToken);
            if (account is null || !account.HasCredentials)
            {
                await TryFailRunAsync(
                    run,
                    $"{DisplayName} account credentials are not configured.",
                    SyncCounts.Zero);
                return;
            }

            if (!TryDecryptCredentials(account, out var credentialsJson))
            {
                await TryFailRunAsync(run, $"{DisplayName} credentials cannot be decrypted.", SyncCounts.Zero);
                return;
            }

            var now = timeProvider.GetUtcNow();
            var orderWindows = await ComputeOrderWindowsAsync(
                run,
                account.Id,
                now,
                cancellationToken);
            LogSyncStarted(logger, DisplayName, run.Id, account.Id, run.Type, run.Trigger);

            await ExecuteStagesAsync(
                run,
                account,
                credentialsJson,
                orderWindows,
                progress,
                cancellationToken);
            if (run.Type == SyncRunType.Full)
            {
                var matchResult = await catalogService.AutoMatchAsync(cancellationToken);
                LogAutoMatch(
                    logger,
                    DisplayName,
                    matchResult.Suggested,
                    matchResult.AmbiguousSkipped,
                    matchResult.DismissedSkipped);
            }

            var counts = progress.Counts;
            var finishedAt = timeProvider.GetUtcNow();
            foreach (var issue in progress.Issues)
            {
                run.AddIssue(issue);
            }

            run.Complete(counts, finishedAt);
            await syncRunRepository.SaveAsync(run, cancellationToken);
            LogSyncSucceeded(
                logger,
                DisplayName,
                run.Id,
                counts.Products,
                counts.Prices,
                counts.Stocks,
                counts.Orders,
                counts.Sales,
                counts.Ads,
                (long)(finishedAt - run.StartedAt).TotalMilliseconds);
        }
        catch (Exception exception)
        {
            var errorMessage = DescribeError(exception, cancellationToken);
            LogSyncFailed(logger, exception, DisplayName, run?.Id ?? runId, errorMessage);
            await HandleFailureAsync(runId, errorMessage, progress.Counts, progress.Issues);
        }
    }

    private async Task<IReadOnlyDictionary<string, DateTimeOffset>> ComputeOrderWindowsAsync(
        SyncRun run,
        Guid accountId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var blocks = BlocksForRun(run);
        var windows = new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal);
        foreach (var definition in SyncBlockCatalog.For(Marketplace))
        {
            if (!definition.UsesOrdersWindow || !blocks.Contains(definition.Key))
            {
                continue;
            }

            var lastSuccessfulFinishedAt = await syncRunRepository.GetLastSuccessfulFinishedAtAsync(
                accountId,
                [definition.Key],
                cancellationToken);
            windows[definition.Key] = SyncWindow.ComputeOrdersFrom(
                now,
                lastSuccessfulFinishedAt,
                Options);
        }

        return windows;
    }

    private HashSet<string> BlocksForRun(SyncRun run)
    {
        var keys = run.Type switch
        {
            SyncRunType.Full => SyncBlockCatalog.For(Marketplace).Select(block => block.Key),
            SyncRunType.OrdersStocks => SyncBlockCatalog.OrdersStocksBlocks(Marketplace),
            SyncRunType.Selected => run.Blocks,
            _ => [],
        };
        return keys.ToHashSet(StringComparer.Ordinal);
    }

    protected bool ShouldRunBlock(SyncRun run, string blockKey)
    {
        var blocks = BlocksForRun(run);
        return blocks.Contains(blockKey);
    }

    protected virtual string? FindUnavailableBlockReason(
        IReadOnlyList<string> blocks,
        string credentialsJson)
        => null;

    protected void AddWarning(SyncProgress progress, string blockKey, string message)
    {
        var title = SyncBlockCatalog.TryGet(Marketplace, blockKey, out var definition)
            ? definition.Title
            : blockKey;
        progress.AddIssue(new SyncIssue(blockKey, title, "warning", message));
    }

    protected void AddWarnings(
        SyncProgress progress,
        string blockKey,
        IReadOnlyList<string>? warnings)
    {
        if (warnings is null)
        {
            return;
        }

        foreach (var warning in warnings)
        {
            if (!string.IsNullOrWhiteSpace(warning))
            {
                AddWarning(progress, blockKey, warning);
            }
        }
    }

    protected abstract bool TryValidateCredentialsJson(string credentialsJson);

    protected abstract Task ExecuteStagesAsync(
        SyncRun run,
        Account account,
        string credentialsJson,
        IReadOnlyDictionary<string, DateTimeOffset> orderWindows,
        SyncProgress progress,
        CancellationToken cancellationToken);

    protected void StoreRawPayload(
        SyncRun run,
        Account account,
        string endpoint,
        string? requestKey,
        string payload)
    {
        var fetchedAt = timeProvider.GetUtcNow();
        var expiresAt = fetchedAt.AddDays(Options.RawRetentionDays);
        dbContext.RawPayloads.Add(RawPayload.Create(
            account.Id,
            run.Id,
            endpoint,
            requestKey,
            payload,
            fetchedAt,
            expiresAt));
    }

    protected void LogAdsAccessDenied(Guid runId, int statusCode)
        => LogAdsAccessDeniedCore(logger, DisplayName, runId, statusCode);

    protected void LogAdsKeyMissing(Guid runId)
        => LogAdsKeyMissingCore(logger, DisplayName, runId);

    protected void LogStockHistoryBackfilled(Guid runId, int days, int snapshots)
        => LogStockHistoryBackfilledCore(logger, DisplayName, runId, days, snapshots);

    private bool TryDecryptCredentials(Account account, out string credentialsJson)
    {
        credentialsJson = string.Empty;
        if (!AccountCredentialAccess.TryUnprotect(credentialProtector, account, out var json)
            || !TryValidateCredentialsJson(json))
        {
            return false;
        }

        credentialsJson = json;
        return true;
    }

    protected void LogAnalyticsSkipped(Guid runId, string stage, int statusCode)
        => LogAnalyticsStageSkippedCore(logger, DisplayName, stage, runId, statusCode);

    private async Task TryFailRunAsync(SyncRun run, string errorMessage, SyncCounts counts)
    {
        LogSyncCannotStart(logger, DisplayName, run.Id, errorMessage);
        try
        {
            run.Fail(errorMessage, counts, timeProvider.GetUtcNow());
            await syncRunRepository.SaveAsync(run, CancellationToken.None);
        }
        catch (Exception exception)
        {
            LogSyncFailureUpdateFailed(logger, exception, DisplayName, run.Id);
        }
    }

    private async Task HandleFailureAsync(
        Guid runId,
        string errorMessage,
        SyncCounts counts,
        IReadOnlyList<SyncIssue> issues)
    {
        try
        {
            dbContext.ChangeTracker.Clear();
            var run = await syncRunRepository.GetAsync(runId, CancellationToken.None);
            if (run is null || run.Status != SyncRunStatus.Running)
            {
                return;
            }

            foreach (var issue in issues)
            {
                run.AddIssue(issue);
            }

            run.Fail(errorMessage, counts, timeProvider.GetUtcNow());
            await syncRunRepository.SaveAsync(run, CancellationToken.None);
        }
        catch (Exception exception)
        {
            LogSyncFailureUpdateFailed(logger, exception, DisplayName, runId);
        }
    }

    private static string DescribeError(Exception exception, CancellationToken cancellationToken)
        => exception switch
        {
            OperationCanceledException when cancellationToken.IsCancellationRequested =>
                "Sync run was cancelled.",
            WbApiException wbException => wbException.Message,
            OzonApiException ozonException => ozonException.Message,
            _ => $"{exception.GetType().Name}: {exception.Message}",
        };

    [LoggerMessage(EventId = 2010, Level = LogLevel.Information,
        Message = "{Marketplace} sync run {RunId} started for account {AccountId}: type={SyncType}, trigger={Trigger}")]
    private static partial void LogSyncStarted(
        ILogger logger,
        string marketplace,
        Guid runId,
        Guid accountId,
        SyncRunType syncType,
        SyncTrigger trigger);

    [LoggerMessage(EventId = 2011, Level = LogLevel.Information,
        Message = "{Marketplace} sync run {RunId} succeeded: products={Products}, prices={Prices}, stocks={Stocks}, orders={Orders}, sales={Sales}, ads={Ads}, durationMs={DurationMs}")]
    private static partial void LogSyncSucceeded(
        ILogger logger,
        string marketplace,
        Guid runId,
        int products,
        int prices,
        int stocks,
        int orders,
        int sales,
        int ads,
        long durationMs);

    [LoggerMessage(EventId = 2012, Level = LogLevel.Error,
        Message = "{Marketplace} sync run {RunId} failed: {Error}")]
    private static partial void LogSyncFailed(
        ILogger logger,
        Exception exception,
        string marketplace,
        Guid runId,
        string error);

    [LoggerMessage(EventId = 2013, Level = LogLevel.Warning,
        Message = "{Marketplace} sync run {RunId} cannot start: {Error}")]
    private static partial void LogSyncCannotStart(
        ILogger logger,
        string marketplace,
        Guid runId,
        string error);

    [LoggerMessage(EventId = 2014, Level = LogLevel.Error,
        Message = "Failed to persist failed status for {Marketplace} sync run {RunId}")]
    private static partial void LogSyncFailureUpdateFailed(
        ILogger logger,
        Exception exception,
        string marketplace,
        Guid runId);

    [LoggerMessage(EventId = 2015, Level = LogLevel.Information,
        Message = "{Marketplace} full sync auto-match: suggested={Suggested}, ambiguous={Ambiguous}, dismissed={Dismissed}")]
    private static partial void LogAutoMatch(
        ILogger logger,
        string marketplace,
        int suggested,
        int ambiguous,
        int dismissed);

    [LoggerMessage(EventId = 2016, Level = LogLevel.Warning,
        Message = "{Marketplace} ads sync skipped for run {RunId}: access denied (status {StatusCode})")]
    private static partial void LogAdsAccessDeniedCore(
        ILogger logger,
        string marketplace,
        Guid runId,
        int statusCode);

    [LoggerMessage(EventId = 2017, Level = LogLevel.Information,
        Message = "{Marketplace} ads sync skipped for run {RunId}: performance API key is not configured")]
    private static partial void LogAdsKeyMissingCore(
        ILogger logger,
        string marketplace,
        Guid runId);

    [LoggerMessage(EventId = 2018, Level = LogLevel.Information,
        Message = "{Marketplace} stock history backfilled for run {RunId}: days={Days}, snapshots={Snapshots}")]
    private static partial void LogStockHistoryBackfilledCore(
        ILogger logger,
        string marketplace,
        Guid runId,
        int days,
        int snapshots);

    [LoggerMessage(EventId = 2019, Level = LogLevel.Warning,
        Message = "{Marketplace} analytics stage '{Stage}' skipped for run {RunId}: access denied or unavailable (status {StatusCode})")]
    private static partial void LogAnalyticsStageSkippedCore(
        ILogger logger,
        string marketplace,
        string stage,
        Guid runId,
        int statusCode);
}
