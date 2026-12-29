using System.Security.Claims;
using Microsoft.Extensions.Options;
using MpAnalytics.Api.Sync;
using MpAnalytics.Api.Workspaces;
using MpAnalytics.Contracts.Ai;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Ai;
using MpAnalytics.Core.Auth;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Core.Workspaces;

namespace MpAnalytics.Api.Ai;

public static partial class AiEndpoints
{
    private const int DefaultPeriodDays = 7;

    public static RouteGroupBuilder MapAiEndpoints(this RouteGroupBuilder group)
    {
        var ai = group.MapGroup("/ai").RequireAuthorization();

        ai.MapPost("/ask", AskAsync)
            .RequireWorkspaceRole(WorkspaceRole.Editor)
            .WithName("AskAi")
            .WithTags("AI");

        return group;
    }

    private static async Task<IResult> AskAsync(
        AskAiRequest? request,
        ClaimsPrincipal principal,
        IAiAssistant assistant,
        IWorkspaceContext workspaceContext,
        IOptions<AiOptions> options,
        TimeProvider timeProvider,
        ILogger<AiLogCategory> logger,
        CancellationToken cancellationToken)
    {
        var userId = GetActorUserId(principal);
        if (userId is null)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Требуется авторизация");
        }

        if (!workspaceContext.IsScoped || workspaceContext.WorkspaceId is not { } workspaceId)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Не указано рабочее пространство",
                extensions: new Dictionary<string, object?> { ["code"] = "workspace_required" });
        }

        if (request is null)
        {
            return BadRequest("Некорректный запрос");
        }

        var settings = options.Value;
        var question = request.Question?.Trim() ?? string.Empty;
        if (question.Length == 0)
        {
            return BadRequest("Вопрос не должен быть пустым");
        }

        if (question.Length > settings.MaxQuestionLength)
        {
            return BadRequest(
                "Слишком длинный вопрос",
                $"Максимальная длина вопроса — {settings.MaxQuestionLength} символов.");
        }

        var context = string.IsNullOrWhiteSpace(request.Context) ? null : request.Context.Trim();
        if (context is not null && context.Length > AiMessage.MaxContextLength)
        {
            return BadRequest(
                "Слишком длинный контекст",
                $"Максимальная длина контекста — {AiMessage.MaxContextLength} символов.");
        }

        var today = MoscowTime.Today(timeProvider.GetUtcNow());
        var toDate = today;
        if (!string.IsNullOrWhiteSpace(request.To)
            && !MetricsValidation.TryParseDate(request.To, out toDate))
        {
            return BadRequest("Некорректная дата");
        }

        var fromDate = toDate.AddDays(-(DefaultPeriodDays - 1));
        if (!string.IsNullOrWhiteSpace(request.From)
            && !MetricsValidation.TryParseDate(request.From, out fromDate))
        {
            return BadRequest("Некорректная дата");
        }

        var periodError = MetricsValidation.ValidatePeriod(fromDate, toDate);
        if (periodError is not null)
        {
            return BadRequest(periodError);
        }

        if (!TryParseMarketplace(request.Marketplace, out var marketplace))
        {
            return BadRequest("Неизвестный маркетплейс");
        }

        var result = await assistant.AskAsync(
            new AiAskCommand(
                workspaceId,
                userId.Value,
                question,
                context,
                fromDate,
                toDate,
                marketplace,
                NotifyChatId: null),
            cancellationToken);
        switch (result.Status)
        {
            case AiAskStatus.Answered:
                var answer = result.Answer!;
                var toolCount = answer.Tools.Count;
                var totalTokens = answer.Usage.Tokens.TotalTokens;
                var marketplaceValue = MarketplaceLogValue(marketplace);
                LogAnswered(
                    logger,
                    fromDate,
                    toDate,
                    marketplaceValue,
                    answer.Cached,
                    answer.Fallback,
                    toolCount,
                    totalTokens);
                return Results.Ok(AiResponseMapper.ToResponse(answer));
            case AiAskStatus.LimitExceeded:
                LogLimitExceeded(logger, fromDate, toDate);
                return Results.Problem(
                    statusCode: StatusCodes.Status429TooManyRequests,
                    title: "Дневной лимит вопросов ИИ исчерпан",
                    detail: $"Можно задать не более {settings.DailyQuestionLimit} вопросов в день (МСК).");
            default:
                return BadRequest("Некорректный вопрос");
        }
    }

    private static Guid? GetActorUserId(ClaimsPrincipal principal)
    {
        var subject = principal.FindFirst(JwtClaimNames.Subject)?.Value;
        return Guid.TryParse(subject, out var userId) && userId != Guid.Empty ? userId : null;
    }

    private static bool TryParseMarketplace(string? value, out Marketplace? marketplace)
    {
        marketplace = null;
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        switch (value.Trim().ToLowerInvariant())
        {
            case "all":
                return true;
            case "wb":
                marketplace = Marketplace.Wb;
                return true;
            case "ozon":
                marketplace = Marketplace.Ozon;
                return true;
            default:
                return false;
        }
    }

    private static string MarketplaceLogValue(Marketplace? marketplace)
        => marketplace is { } selected ? SyncResponseMapper.ToApiValue(selected) : "all";

    private static IResult BadRequest(string title, string? detail = null)
        => Results.Problem(
            statusCode: StatusCodes.Status400BadRequest,
            title: title,
            detail: detail);

    [LoggerMessage(
        EventId = 2140,
        Level = LogLevel.Information,
        Message = "AI ask answered: from={From}, to={To}, marketplace={Marketplace}, cached={Cached}, fallback={Fallback}, tools={ToolCount}, totalTokens={TotalTokens}")]
    private static partial void LogAnswered(
        ILogger logger,
        DateOnly from,
        DateOnly to,
        string marketplace,
        bool cached,
        bool fallback,
        int toolCount,
        int totalTokens);

    [LoggerMessage(
        EventId = 2141,
        Level = LogLevel.Warning,
        Message = "AI daily question limit exceeded: from={From}, to={To}")]
    private static partial void LogLimitExceeded(ILogger logger, DateOnly from, DateOnly to);
}

internal sealed class AiLogCategory;

internal static class AiResponseMapper
{
    public static AskAiResponse ToResponse(AiAnswer answer)
    {
        ArgumentNullException.ThrowIfNull(answer);

        return new AskAiResponse(
            answer.Text,
            answer.Table is null
                ? null
                : new AiTableResponse(
                    answer.Table.Title,
                    answer.Table.Columns
                        .Select(column => new AiTableColumnResponse(
                            column.Key,
                            column.Label,
                            FormatName(column.Format)))
                        .ToList(),
                    answer.Table.Rows),
            answer.Tools.ToList(),
            new AiUsageResponse(
                answer.Usage.Tokens.PromptTokens,
                answer.Usage.Tokens.CompletionTokens,
                answer.Usage.Tokens.TotalTokens,
                answer.Usage.QuestionsToday,
                answer.Usage.DailyLimit),
            answer.Cached,
            answer.Fallback,
            answer.From,
            answer.To,
            answer.Marketplace is { } marketplace
                ? SyncResponseMapper.ToApiValue(marketplace)
                : null,
            answer.GeneratedAt);
    }

    private static string FormatName(AiColumnFormat format)
        => format switch
        {
            AiColumnFormat.Text => "text",
            AiColumnFormat.Money => "money",
            AiColumnFormat.Count => "count",
            AiColumnFormat.Percent => "percent",
            AiColumnFormat.Number => "number",
            AiColumnFormat.Date => "date",
            _ => "text",
        };
}
