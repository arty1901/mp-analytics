using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MpAnalytics.Ai.Tools;
using MpAnalytics.Core.Ai;
using MpAnalytics.Core.Analytics;
using MpAnalytics.Core.Metrics;

namespace MpAnalytics.Ai;

internal sealed partial class AiAssistant(
    IChatClient chatClient,
    AiToolCatalog toolCatalog,
    AiAnswerCache cache,
    IAiUsageRepository usageRepository,
    IAiMessageRepository messageRepository,
    VarianceAnalysisService varianceAnalysisService,
    AdsMetricsService adsMetricsService,
    StocksMetricsService stocksMetricsService,
    FunnelMetricsService funnelMetricsService,
    ReviewInsightsService reviewInsightsService,
    IOptions<AiOptions> options,
    TimeProvider timeProvider,
    ILogger<AiAssistant> logger) : IAiAssistant, IWeeklyInsightsGenerator
{
    private const string WeeklyDigestContext = "weekly_digest";
    private const string DefaultContextLabel = "не указан";

    public async Task<AiAskResult> AskAsync(
        AiAskCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var settings = options.Value;
        var question = command.Question?.Trim() ?? string.Empty;
        var context = NormalizeContext(command.Context);
        if (!IsValidCommand(command, question, context, settings))
        {
            return AiAskResult.InvalidQuestion();
        }

        var now = timeProvider.GetUtcNow();
        var today = MoscowTime.Today(now);
        var startedAt = Stopwatch.GetTimestamp();
        if (!settings.Enabled)
        {
            LogDisabled(logger);
            return await BuildFallbackAsync(
                command,
                question,
                context,
                settings,
                questionsToday: 0,
                new AiTokenUsage(0, 0, 0),
                [],
                now,
                startedAt,
                cancellationToken);
        }

        var consume = await usageRepository.TryConsumeQuestionAsync(
            command.WorkspaceId,
            command.UserId,
            today,
            settings.DailyQuestionLimit,
            now,
            cancellationToken);
        if (!consume.Allowed)
        {
            return AiAskResult.LimitExceeded();
        }

        var cacheKey = AiAnswerCache.BuildKey(
            command.WorkspaceId,
            question,
            context,
            command.From,
            command.To,
            command.Marketplace,
            settings.Model);
        if (cache.TryGet(cacheKey, now, out var cached))
        {
            var cachedAnswer = cached with
            {
                From = command.From,
                To = command.To,
                Marketplace = command.Marketplace,
                GeneratedAt = now,
                Cached = true,
                Usage = new AiUsageSummary(
                    new AiTokenUsage(0, 0, 0),
                    consume.QuestionsToday,
                    consume.DailyLimit),
            };
            await PersistAskAsync(
                command.WorkspaceId,
                command.UserId,
                today,
                question,
                context,
                cachedAnswer,
                settings.Model,
                ElapsedMilliseconds(startedAt),
                cancellationToken);
            return AiAskResult.Answered(cachedAnswer);
        }

        var session = CreateSession(command);
        var toolsUsed = new List<string>();
        var tokens = new AiTokenUsage(0, 0, 0);
        string? answerText = null;
        AiTable? table = null;
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(settings.TimeoutSeconds));
            var messages = new List<ChatMessage>
            {
                new(
                    ChatRole.System,
                    PromptCatalog.RenderNlqSystemPrompt(
                        today,
                        context ?? DefaultContextLabel,
                        command.From,
                        command.To,
                        AiFormat.MarketplaceLabel(command.Marketplace))),
                new(ChatRole.User, question),
            };
            var chatOptions = new ChatOptions
            {
                ModelId = settings.Model,
                Temperature = 0.2f,
                ToolMode = ChatToolMode.Auto,
                Tools = session.Tools.Cast<AITool>().ToList(),
            };

            for (var iteration = 0; iteration < settings.MaxToolIterations; iteration++)
            {
                var response = await chatClient.GetResponseAsync(messages, chatOptions, timeoutCts.Token);
                AccumulateUsage(response.Usage, ref tokens);
                var responseMessages = response.Messages.Count > 0
                    ? response.Messages.ToList()
                    : [new ChatMessage(ChatRole.Assistant, response.Text ?? string.Empty)];
                messages.AddRange(responseMessages);
                var toolCalls = responseMessages
                    .SelectMany(message => message.Contents)
                    .OfType<FunctionCallContent>()
                    .ToList();
                if (toolCalls.Count == 0)
                {
                    answerText = ExtractResponseText(response, responseMessages);
                    break;
                }

                if (iteration == settings.MaxToolIterations - 1)
                {
                    break;
                }

                foreach (var call in toolCalls)
                {
                    var toolName = call.Name ?? string.Empty;
                    AiToolResult toolResult;
                    if (session.HasTool(toolName))
                    {
                        AddTool(toolsUsed, toolName);
                        try
                        {
                            toolResult = await session.ExecuteAsync(toolName, call.Arguments, timeoutCts.Token);
                        }
                        catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested)
                        {
                            throw;
                        }
                        catch (Exception exception) when (exception is not OperationCanceledException)
                        {
                            LogToolFailed(logger, toolName, exception.GetType().Name);
                            toolResult = AiToolResult.Unavailable($"Инструмент '{toolName}' завершился ошибкой.");
                        }
                    }
                    else
                    {
                        toolResult = AiToolResult.Unavailable($"Инструмент '{toolName}' недоступен.");
                    }

                    table = toolResult.Table;
                    messages.Add(new ChatMessage(
                        ChatRole.Tool,
                        [new FunctionResultContent(call.CallId, toolResult.ToJson())]));
                }
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            LogProviderFailure(logger, "Timeout");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogProviderFailure(logger, exception.GetType().Name);
        }

        if (answerText is not null)
        {
            var answer = new AiAnswer(
                answerText,
                table,
                toolsUsed,
                new AiUsageSummary(tokens, consume.QuestionsToday, consume.DailyLimit),
                Cached: false,
                Fallback: false,
                command.From,
                command.To,
                command.Marketplace,
                now);
            cache.Set(cacheKey, answer, now, settings.CacheTtlMinutes);
            await PersistAskAsync(
                command.WorkspaceId,
                command.UserId,
                today,
                question,
                context,
                answer,
                settings.Model,
                ElapsedMilliseconds(startedAt),
                cancellationToken);
            return AiAskResult.Answered(answer);
        }

        return await BuildFallbackAsync(
            command,
            question,
            context,
            settings,
            consume.QuestionsToday,
            tokens,
            toolsUsed,
            now,
            startedAt,
            cancellationToken);
    }

    public async Task<AiInsightResult> GenerateWeeklyInsightsAsync(
        Guid workspaceId,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken)
    {
        if (workspaceId == Guid.Empty)
        {
            throw new ArgumentException("Workspace id must not be empty.", nameof(workspaceId));
        }

        if (fromDate > toDate)
        {
            throw new ArgumentOutOfRangeException(
                nameof(fromDate),
                fromDate,
                "Period start must not be after period end.");
        }

        if (toDate.DayNumber - fromDate.DayNumber + 1 > MetricsLimits.MaxPeriodDays)
        {
            throw new ArgumentOutOfRangeException(
                nameof(toDate),
                toDate,
                $"Period must not exceed {MetricsLimits.MaxPeriodDays} days.");
        }

        var settings = options.Value;
        var now = timeProvider.GetUtcNow();
        var startedAt = Stopwatch.GetTimestamp();
        var variance = await varianceAnalysisService.GetAsync(
            new VarianceQuery(fromDate, toDate, null),
            cancellationToken);
        var ads = await adsMetricsService.GetAsync(
            new AdsQuery(fromDate, toDate, null, null, null, null),
            cancellationToken);
        var stocks = await stocksMetricsService.GetAsync(
            new StocksQuery(fromDate, toDate, null, null, null, null),
            cancellationToken);
        var funnel = await funnelMetricsService.GetAsync(
            new FunnelQuery(fromDate, toDate, null, null, null),
            cancellationToken);
        var reviews = await reviewInsightsService.GetAsync(
            new ReviewInsightsQuery(fromDate, toDate, null),
            cancellationToken);
        var fallbackText = BuildWeeklyFallbackText(variance, ads, stocks, funnel, reviews);
        var text = fallbackText;
        var fallback = true;
        var tokens = new AiTokenUsage(0, 0, 0);
        if (settings.Enabled)
        {
            var facts = BuildWeeklyFacts(variance, ads, stocks, funnel, reviews, fallbackText);
            var messages = new List<ChatMessage>
            {
                new(ChatRole.System, PromptCatalog.WeeklyInsightsSystemPrompt),
                new(ChatRole.User, facts),
            };
            var chatOptions = new ChatOptions
            {
                ModelId = settings.Model,
                Temperature = 0.2f,
            };
            try
            {
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(TimeSpan.FromSeconds(settings.TimeoutSeconds));
                var response = await chatClient.GetResponseAsync(messages, chatOptions, timeoutCts.Token);
                AccumulateUsage(response.Usage, ref tokens);
                var candidate = response.Text?.Trim();
                if (!string.IsNullOrEmpty(candidate))
                {
                    text = candidate;
                    fallback = false;
                }
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                LogProviderFailure(logger, "Timeout");
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogProviderFailure(logger, exception.GetType().Name);
            }
        }
        else
        {
            LogDisabled(logger);
        }

        var durationMs = ElapsedMilliseconds(startedAt);
        string[] tools =
        [
            AiToolNames.ExplainVariance,
            AiToolNames.GetAdsEfficiency,
            AiToolNames.GetStockHealth,
            AiToolNames.GetFunnel,
            AiToolNames.GetReviewsSummary,
        ];
        await PersistMessageAsync(
            AiMessage.Create(
                workspaceId,
                userId: null,
                $"Недельные инсайты {AiFormat.Period(fromDate, toDate)}",
                WeeklyDigestContext,
                text,
                tools,
                settings.Model,
                tokens,
                cached: false,
                fallback,
                durationMs,
                fromDate,
                toDate,
                marketplace: null,
                now),
            cancellationToken);
        LogWeeklyCompleted(logger, fallback, tokens.TotalTokens, durationMs);
        return new AiInsightResult(text, fallback, tokens);
    }

    private AiToolSession CreateSession(AiAskCommand command)
        => toolCatalog.CreateSession(new AiSessionContext(
            command.WorkspaceId,
            command.UserId,
            command.NotifyChatId,
            command.From,
            command.To,
            command.Marketplace));

    private async Task<AiAskResult> BuildFallbackAsync(
        AiAskCommand command,
        string question,
        string? context,
        AiOptions settings,
        int questionsToday,
        AiTokenUsage tokens,
        IReadOnlyList<string> executedTools,
        DateTimeOffset now,
        long startedAt,
        CancellationToken cancellationToken)
    {
        var session = CreateSession(command);
        var (text, table) = await session.BuildFallbackKpiAsync(cancellationToken);
        var tools = new List<string>(executedTools);
        AddTool(tools, AiToolNames.GetKpi);
        var answer = new AiAnswer(
            text,
            table,
            tools,
            new AiUsageSummary(tokens, questionsToday, settings.DailyQuestionLimit),
            Cached: false,
            Fallback: true,
            command.From,
            command.To,
            command.Marketplace,
            now);
        await PersistAskAsync(
            command.WorkspaceId,
            command.UserId,
            MoscowTime.Today(now),
            question,
            context,
            answer,
            settings.Model,
            ElapsedMilliseconds(startedAt),
            cancellationToken);
        return AiAskResult.Answered(answer);
    }

    private async Task PersistAskAsync(
        Guid workspaceId,
        Guid userId,
        DateOnly day,
        string question,
        string? context,
        AiAnswer answer,
        string model,
        int durationMs,
        CancellationToken cancellationToken)
    {
        LogCompleted(
            logger,
            options.Value.IsMock ? "mock" : "live",
            answer.Cached,
            answer.Fallback,
            answer.Tools.Count,
            answer.Usage.Tokens.TotalTokens,
            durationMs);
        try
        {
            var tokens = answer.Usage.Tokens;
            if (tokens.PromptTokens > 0 || tokens.CompletionTokens > 0)
            {
                await usageRepository.AddTokensAsync(
                    workspaceId,
                    userId,
                    day,
                    tokens.PromptTokens,
                    tokens.CompletionTokens,
                    timeProvider.GetUtcNow(),
                    cancellationToken);
            }

            await messageRepository.AddAsync(
                AiMessage.Create(
                    workspaceId,
                    userId,
                    question,
                    context,
                    answer.Text,
                    answer.Tools,
                    model,
                    tokens,
                    answer.Cached,
                    answer.Fallback,
                    durationMs,
                    answer.From,
                    answer.To,
                    answer.Marketplace,
                    answer.GeneratedAt),
                cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            LogJournalFailed(logger, exception.GetType().Name);
        }
    }

    private async Task PersistMessageAsync(AiMessage message, CancellationToken cancellationToken)
    {
        try
        {
            await messageRepository.AddAsync(message, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            LogJournalFailed(logger, exception.GetType().Name);
        }
    }

    private static string? NormalizeContext(string? context)
    {
        if (string.IsNullOrWhiteSpace(context))
        {
            return null;
        }

        var builder = new StringBuilder(context.Length);
        foreach (var character in context.Trim())
        {
            builder.Append(char.IsControl(character) ? ' ' : character);
        }

        var normalized = builder.ToString().Trim();
        return normalized.Length == 0 ? null : normalized;
    }

    private static bool IsValidCommand(
        AiAskCommand command,
        string question,
        string? context,
        AiOptions settings)
    {
        if (command.WorkspaceId == Guid.Empty)
        {
            return false;
        }

        if (question.Length == 0 || question.Length > settings.MaxQuestionLength)
        {
            return false;
        }

        if (context is not null && context.Length > AiMessage.MaxContextLength)
        {
            return false;
        }

        if (command.From > command.To)
        {
            return false;
        }

        return command.To.DayNumber - command.From.DayNumber + 1 <= MetricsLimits.MaxPeriodDays;
    }

    private static string? ExtractResponseText(
        ChatResponse response,
        IReadOnlyList<ChatMessage> responseMessages)
    {
        var text = response.Text?.Trim();
        if (!string.IsNullOrEmpty(text))
        {
            return text;
        }

        var combined = string.Join(
            ' ',
            responseMessages
                .Select(message => message.Text?.Trim())
                .Where(value => !string.IsNullOrWhiteSpace(value)));
        return string.IsNullOrEmpty(combined) ? null : combined;
    }

    private static void AccumulateUsage(UsageDetails? usage, ref AiTokenUsage tokens)
    {
        if (usage is null)
        {
            return;
        }

        var prompt = ToInt(usage.InputTokenCount);
        var completion = ToInt(usage.OutputTokenCount);
        var total = usage.TotalTokenCount is null ? prompt + completion : ToInt(usage.TotalTokenCount);
        tokens = new AiTokenUsage(
            ClampAdd(tokens.PromptTokens, prompt),
            ClampAdd(tokens.CompletionTokens, completion),
            ClampAdd(tokens.TotalTokens, total));
    }

    private static int ToInt(long? value)
        => value is { } number ? (int)Math.Clamp(number, 0, int.MaxValue) : 0;

    private static int ClampAdd(int left, int right)
        => (int)Math.Min(int.MaxValue, (long)left + right);

    private static void AddTool(List<string> tools, string name)
    {
        if (!tools.Contains(name, StringComparer.Ordinal))
        {
            tools.Add(name);
        }
    }

    private static int ElapsedMilliseconds(long startedAt)
    {
        var elapsed = Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds;
        return (int)Math.Clamp(
            Math.Round(elapsed, MidpointRounding.AwayFromZero),
            0d,
            int.MaxValue);
    }

    private static string BuildWeeklyFacts(
        VarianceAnalysisResult variance,
        AdsMetricsResult ads,
        StocksMetricsResult stocks,
        FunnelMetricsResult funnel,
        ReviewInsightsResult reviews,
        string fallbackText)
    {
        var facts = new
        {
            period = new
            {
                from = variance.From,
                to = variance.To,
                previousFrom = variance.PreviousFrom,
                previousTo = variance.PreviousTo,
            },
            summary = fallbackText,
            current = variance.Current,
            previous = variance.Previous,
            delta = variance.Delta,
            topSku = variance.BySku
                .Take(3)
                .Select(row => new
                {
                    label = row.Label,
                    gmvBoughtCurrent = row.GmvBoughtCurrent,
                    gmvBoughtPrevious = row.GmvBoughtPrevious,
                    gmvBoughtDelta = row.GmvBoughtDelta,
                    grossProfitDelta = row.GrossProfitDelta,
                })
                .ToList(),
            topCategories = variance.ByCategory
                .Take(3)
                .Select(row => new
                {
                    label = row.Label,
                    gmvBoughtCurrent = row.GmvBoughtCurrent,
                    gmvBoughtDelta = row.GmvBoughtDelta,
                    grossProfitDelta = row.GrossProfitDelta,
                })
                .ToList(),
            marketplaces = variance.ByMarketplace
                .Select(row => new
                {
                    label = row.Label,
                    gmvBoughtCurrent = row.GmvBoughtCurrent,
                    gmvBoughtDelta = row.GmvBoughtDelta,
                    grossProfitDelta = row.GrossProfitDelta,
                })
                .ToList(),
            ads = new
            {
                current = ads.Current,
                previous = ads.Previous,
            },
            stocks = new
            {
                totalStockUnits = stocks.TotalStockUnits,
                zeroStockSkuCount = stocks.ZeroStockSkuCount,
                totalOosDays = stocks.TotalOosDays,
                lostSalesUnits = stocks.LostSalesUnits,
                lostSalesEstimate = stocks.LostSalesEstimate,
                topRisks = stocks.BySku
                    .OrderByDescending(row => row.LostSalesEstimate)
                    .ThenByDescending(row => row.OosDays)
                    .ThenBy(row => row.DaysOfCover ?? decimal.MaxValue)
                    .Take(3)
                    .Select(row => new
                    {
                        label = AiFormat.SkuLabel(row.VendorCode, row.Title, row.ProductId),
                        currentStock = row.CurrentStock,
                        daysOfCover = row.DaysOfCover,
                        oosDays = row.OosDays,
                        lostSalesEstimate = row.LostSalesEstimate,
                    })
                    .ToList(),
            },
            funnel = new
            {
                current = funnel.Current,
                previous = funnel.Previous,
            },
            reviews = new
            {
                available = reviews.Available,
                totalCount = reviews.TotalCount,
                averageRating = reviews.AverageRating,
                positiveCount = reviews.PositiveCount,
                negativeCount = reviews.NegativeCount,
                neutralCount = reviews.NeutralCount,
            },
        };
        return AiJson.Serialize(facts);
    }

    private static string BuildWeeklyFallbackText(
        VarianceAnalysisResult variance,
        AdsMetricsResult ads,
        StocksMetricsResult stocks,
        FunnelMetricsResult funnel,
        ReviewInsightsResult reviews)
    {
        var builder = new StringBuilder();
        builder.Append("Изменения за ")
            .Append(AiFormat.Period(variance.From, variance.To))
            .Append(" к ")
            .Append(AiFormat.Period(variance.PreviousFrom, variance.PreviousTo))
            .Append(": GMV выкупленный ")
            .Append(AiFormat.Money(variance.Current.GmvBought))
            .Append(" (Δ ")
            .Append(AiFormat.SignedMoney(variance.Delta.GmvBoughtDelta))
            .Append("); валовая прибыль ")
            .Append(AiFormat.Money(variance.Current.GrossProfit))
            .Append(" (Δ ")
            .Append(AiFormat.SignedMoney(variance.Delta.GrossProfitDelta))
            .Append("); заказы ")
            .Append(AiFormat.Count(variance.Current.Orders))
            .Append(" (Δ ")
            .Append(AiFormat.SignedCount(variance.Delta.OrdersDelta))
            .Append(").");

        var drivers = new List<string>();
        foreach (var row in variance.BySku.Take(2))
        {
            drivers.Add(
                $"SKU {row.Label} (ΔGMV {AiFormat.SignedMoney(row.GmvBoughtDelta)}, Δприбыль {AiFormat.SignedMoney(row.GrossProfitDelta)})");
        }

        if (variance.ByCategory.Count > 0)
        {
            var topCategory = variance.ByCategory[0];
            drivers.Add($"категория {topCategory.Label} (ΔGMV {AiFormat.SignedMoney(topCategory.GmvBoughtDelta)})");
        }

        if (drivers.Count > 0)
        {
            builder.Append(" Вклад: ")
                .Append(string.Join("; ", drivers))
                .Append('.');
        }

        if (ads.Current.Impressions > 0
            || ads.Current.Spend > 0m
            || ads.Previous.Spend > 0m)
        {
            builder.Append(" Реклама: расход ")
                .Append(AiFormat.Money(ads.Current.Spend))
                .Append(" (Δ ")
                .Append(AiFormat.SignedPercent(AiFormat.ChangePercent(ads.Current.Spend, ads.Previous.Spend)))
                .Append("), ДРР ")
                .Append(AiFormat.Percent(ads.Current.DrrPercent))
                .Append('.');
        }
        else
        {
            builder.Append(" Реклама: данных за период нет.");
        }

        if (funnel.Current.Views > 0
            || funnel.Current.Orders > 0
            || funnel.Current.Buyouts > 0)
        {
            builder.Append(" Воронка: просмотры ")
                .Append(AiFormat.Count(funnel.Current.Views))
                .Append(", заказы ")
                .Append(AiFormat.Count(funnel.Current.Orders))
                .Append(", выкупы ")
                .Append(AiFormat.Count(funnel.Current.Buyouts))
                .Append(", сквозная конверсия ")
                .Append(AiFormat.Percent(funnel.Current.OverallConversionPercent))
                .Append('.');
        }
        else
        {
            builder.Append(" Воронка: данных за период нет.");
        }

        if (reviews.Available)
        {
            builder.Append(" Отзывы: ")
                .Append(AiFormat.Count(reviews.TotalCount))
                .Append(", средний рейтинг ")
                .Append(AiFormat.Number(reviews.AverageRating))
                .Append(", негативных ")
                .Append(AiFormat.Count(reviews.NegativeCount))
                .Append('.');
        }
        else
        {
            builder.Append(" Отзывы: данных за период нет.");
        }

        builder.Append(" Риски: OOS-дней ")
            .Append(AiFormat.Count(stocks.TotalOosDays))
            .Append(", упущенные продажи ")
            .Append(AiFormat.Money(stocks.LostSalesEstimate))
            .Append(", SKU без остатка ")
            .Append(AiFormat.Count(stocks.ZeroStockSkuCount))
            .Append('.');
        var risk = stocks.BySku
            .OrderByDescending(row => row.LostSalesEstimate)
            .ThenByDescending(row => row.OosDays)
            .FirstOrDefault(row => row.OosDays > 0 || row.LostSalesEstimate > 0m || row.CurrentStock == 0);
        if (risk is not null)
        {
            builder.Append(" В зоне риска: ")
                .Append(AiFormat.SkuLabel(risk.VendorCode, risk.Title, risk.ProductId))
                .Append(" (остаток ")
                .Append(AiFormat.Count(risk.CurrentStock))
                .Append(", OOS ")
                .Append(AiFormat.Count(risk.OosDays))
                .Append(" дн., упущено ")
                .Append(AiFormat.Money(risk.LostSalesEstimate))
                .Append(").");
        }

        return builder.ToString();
    }

    [LoggerMessage(
        EventId = 2130,
        Level = LogLevel.Information,
        Message = "AI request completed: mode={Mode}, cached={Cached}, fallback={Fallback}, tools={ToolCount}, tokens={TotalTokens}, durationMs={DurationMs}")]
    private static partial void LogCompleted(
        ILogger logger,
        string mode,
        bool cached,
        bool fallback,
        int toolCount,
        int totalTokens,
        int durationMs);

    [LoggerMessage(
        EventId = 2131,
        Level = LogLevel.Warning,
        Message = "AI provider request failed ({Failure}); returning deterministic fallback.")]
    private static partial void LogProviderFailure(ILogger logger, string failure);

    [LoggerMessage(
        EventId = 2132,
        Level = LogLevel.Warning,
        Message = "AI tool '{ToolName}' failed ({Failure}).")]
    private static partial void LogToolFailed(ILogger logger, string toolName, string failure);

    [LoggerMessage(
        EventId = 2133,
        Level = LogLevel.Error,
        Message = "AI journal write failed ({Failure}).")]
    private static partial void LogJournalFailed(ILogger logger, string failure);

    [LoggerMessage(
        EventId = 2134,
        Level = LogLevel.Information,
        Message = "Weekly insights generated: fallback={Fallback}, tokens={TotalTokens}, durationMs={DurationMs}.")]
    private static partial void LogWeeklyCompleted(
        ILogger logger,
        bool fallback,
        int totalTokens,
        int durationMs);

    [LoggerMessage(
        EventId = 2135,
        Level = LogLevel.Information,
        Message = "AI disabled by configuration; returning deterministic fallback.")]
    private static partial void LogDisabled(ILogger logger);
}
