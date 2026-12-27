using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.AI;

namespace MpAnalytics.Ai;

internal sealed partial class MockChatClient : IChatClient
{
    private static readonly string[] ToolsWithDays =
    [
        "get_kpi",
        "get_sales_by_sku",
        "get_stock_health",
        "get_ads_efficiency",
        "get_reviews_summary",
        "get_funnel",
        "explain_variance",
        "generate_report",
    ];

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(messages);
        cancellationToken.ThrowIfCancellationRequested();
        var list = messages.ToList();
        var last = list.LastOrDefault();
        if (last is null)
        {
            return Task.FromResult(TextResponse("Не удалось сформировать вопрос."));
        }

        if (last.Role == ChatRole.Tool)
        {
            return Task.FromResult(BuildToolAnswerResponse(last));
        }

        var userText = last.Text?.Trim() ?? string.Empty;
        if (userText.StartsWith('{'))
        {
            return Task.FromResult(BuildContextAnswerResponse(userText));
        }

        var availableTools = options?.Tools?
            .Select(tool => tool.Name)
            .Where(name => ToolsWithDays.Contains(name, StringComparer.Ordinal))
            .ToHashSet(StringComparer.Ordinal)
            ?? [];
        if (availableTools.Count == 0)
        {
            return Task.FromResult(TextResponse(
                "Я могу отвечать на вопросы по данным сводки, стоков, рекламы и отзывов."));
        }

        var toolName = ChooseTool(userText, availableTools);
        var arguments = BuildArguments(userText, toolName);
        var call = new FunctionCallContent("mock-call-1", toolName, arguments);
        var message = new ChatMessage(ChatRole.Assistant, [call]);
        return Task.FromResult(new ChatResponse(message)
        {
            Usage = new UsageDetails
            {
                InputTokenCount = 120,
                OutputTokenCount = 30,
                TotalTokenCount = 150,
            },
        });
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options,
        CancellationToken cancellationToken)
        => throw new NotSupportedException("Streaming is not supported in mock AI mode.");

    public object? GetService(Type serviceType, object? serviceKey = null)
    {
        ArgumentNullException.ThrowIfNull(serviceType);
        return serviceType.IsInstanceOfType(this) ? this : null;
    }

    public void Dispose()
    {
    }

    private static ChatResponse TextResponse(string text)
        => new(new ChatMessage(ChatRole.Assistant, text))
        {
            Usage = new UsageDetails
            {
                InputTokenCount = 80,
                OutputTokenCount = 20,
                TotalTokenCount = 100,
            },
        };

    private static ChatResponse BuildToolAnswerResponse(ChatMessage toolMessage)
    {
        var result = toolMessage.Contents.OfType<FunctionResultContent>().LastOrDefault();
        var resultText = result?.Result switch
        {
            string text => text,
            JsonElement element => element.GetRawText(),
            _ => string.Empty,
        };
        var summary = ExtractSummary(resultText);
        return TextResponse(string.IsNullOrWhiteSpace(summary)
            ? "Готово. Данные рассчитаны детерминированным слоем."
            : summary);
    }

    private static ChatResponse BuildContextAnswerResponse(string userText)
    {
        string? summary = null;
        try
        {
            using var document = JsonDocument.Parse(userText);
            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("summary", out var summaryElement)
                && summaryElement.ValueKind == JsonValueKind.String)
            {
                summary = summaryElement.GetString();
            }
        }
        catch (JsonException)
        {
            // Fall through to the generic deterministic answer.
        }

        return TextResponse(string.IsNullOrWhiteSpace(summary)
            ? "Инсайт сформирован по детерминированным данным."
            : summary);
    }

    private static string? ExtractSummary(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("summary", out var summary)
                && summary.ValueKind == JsonValueKind.String
                ? summary.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string ChooseTool(string question, HashSet<string> available)
    {
        var lower = question.ToLowerInvariant();
        string preferred;
        if (ContainsAny(lower, "отчёт", "отчет", "xlsx", "выгруз", "сформир"))
        {
            preferred = "generate_report";
        }
        else if (ContainsAny(lower, "отзыв", "рейтинг"))
        {
            preferred = "get_reviews_summary";
        }
        else if (ContainsAny(lower, "воронк", "конверс"))
        {
            preferred = "get_funnel";
        }
        else if (ContainsAny(lower, "реклам", "дрр", "roas", "ctr", "cpc", "кампани"))
        {
            preferred = "get_ads_efficiency";
        }
        else if (ContainsAny(lower, "остат", "сток", "oos", "склад", "запас", "оборач", "неликвид", "упущен"))
        {
            preferred = "get_stock_health";
        }
        else if (ContainsAny(lower, "почему", "упал", "выросл", "изменен", "отклонен", "динамик", "причин"))
        {
            preferred = "explain_variance";
        }
        else if (ContainsAny(lower, "топ", "sku", "марж", "прибыл", "артикул"))
        {
            preferred = "get_sales_by_sku";
        }
        else
        {
            preferred = "get_kpi";
        }

        if (available.Contains(preferred))
        {
            return preferred;
        }

        return available.OrderBy(name => name, StringComparer.Ordinal).First();
    }

    private static Dictionary<string, object?> BuildArguments(string question, string toolName)
    {
        var lower = question.ToLowerInvariant();
        var arguments = new Dictionary<string, object?>(StringComparer.Ordinal);
        var days = ExtractDays(lower);
        if (days is not null)
        {
            arguments["days"] = days.Value;
        }

        if (ContainsAny(lower, "wildberries", " wb", "вб", "вайлдберриз"))
        {
            arguments["marketplace"] = "wb";
        }
        else if (ContainsAny(lower, "ozon", "озон"))
        {
            arguments["marketplace"] = "ozon";
        }

        var top = TopPattern().Match(lower);
        if (top.Success
            && int.TryParse(top.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var limit))
        {
            arguments["limit"] = Math.Clamp(limit, 1, 20);
        }

        if (toolName == "get_sales_by_sku")
        {
            if (ContainsAny(lower, "прибыл", "марж"))
            {
                arguments["sort_by"] = "gross_profit";
            }
            else if (ContainsAny(lower, "единиц", "штук", "количеств"))
            {
                arguments["sort_by"] = "units_bought";
            }
        }
        else if (toolName == "get_ads_efficiency" && ContainsAny(lower, "sku", "товар", "артикул"))
        {
            arguments["group_by"] = "sku";
        }
        else if (toolName == "generate_report")
        {
            var type = ContainsAny(lower, "ассортимент", "abc", "xyz")
                ? "assortment"
                : ContainsAny(lower, "остат", "сток")
                    ? "stocks"
                    : ContainsAny(lower, "реклам", "дрр")
                        ? "ads"
                        : ContainsAny(lower, "воронк", "конверс")
                            ? "funnel"
                            : ContainsAny(lower, "отзыв", "рейтинг", "вопрос")
                                ? "reviews"
                                : ContainsAny(lower, "поиск", "запрос", "позици")
                                    ? "search"
                                    : ContainsAny(lower, "финанс", "сверк", "юнит", "выплат")
                                        ? "finance"
                                        : ContainsAny(lower, "поставк", "приёмк", "приемк")
                                            ? "supplies"
                                            : ContainsAny(lower, "цен", "конкурент")
                                                ? "prices"
                                                : "summary";
            arguments["type"] = type;
        }

        return arguments;
    }

    private static int? ExtractDays(string lower)
    {
        var match = DaysPattern().Match(lower);
        if (match.Success
            && int.TryParse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var days))
        {
            return Math.Clamp(days, 1, 366);
        }

        if (lower.Contains("недел", StringComparison.Ordinal))
        {
            return 7;
        }

        if (lower.Contains("месяц", StringComparison.Ordinal))
        {
            return 30;
        }

        if (lower.Contains("квартал", StringComparison.Ordinal))
        {
            return 90;
        }

        return null;
    }

    private static bool ContainsAny(string value, params string[] terms)
        => terms.Any(term => value.Contains(term, StringComparison.Ordinal));

    [GeneratedRegex(@"(\d+)\s*(?:дн|день|дня|days)")]
    private static partial Regex DaysPattern();

    [GeneratedRegex(@"топ[-\s]*(\d+)")]
    private static partial Regex TopPattern();
}
