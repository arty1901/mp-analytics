using System.Text.Json;
using System.Text.RegularExpressions;
using MpAnalytics.Ai;
using MpAnalytics.Ai.Tools;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Ai;

namespace MpAnalytics.UnitTests.Ai;

public sealed partial class AiEvalTests
{
    private const string EvalResource = "MpAnalytics.UnitTests.Ai.Eval.ai-eval-set.json";

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    [Fact]
    public async Task EvalSet_AllQuestions_MatchDeterministicReferenceNumbers()
    {
        var cases = LoadCases();
        Assert.Equal(28, cases.Count);
        Assert.Equal(cases.Count, cases.Select(item => item.Id).Distinct(StringComparer.Ordinal).Count());

        var failures = new List<string>();
        var comparedNumbers = 0;
        foreach (var evalCase in cases)
        {
            try
            {
                comparedNumbers += await RunCaseAsync(evalCase);
            }
            catch (Exception exception)
            {
                failures.Add($"{evalCase.Id}: {exception.Message}");
            }
        }

        Assert.True(comparedNumbers > 0);
        Assert.True(
            failures.Count == 0,
            "Eval failures:" + Environment.NewLine + string.Join(Environment.NewLine, failures));
    }

    private static async Task<int> RunCaseAsync(AiEvalCase evalCase)
    {
        var contextMarketplace = ParseMarketplace(evalCase.Marketplace);
        var harness = new AiTestHarness();
        var assistant = harness.CreateAssistant(new MockChatClient());
        var result = await assistant.AskAsync(
            new AiAskCommand(
                AiTestData.WorkspaceId,
                AiTestData.UserId,
                evalCase.Question,
                evalCase.Context,
                AiTestData.From,
                AiTestData.To,
                contextMarketplace,
                NotifyChatId: null),
            CancellationToken.None);

        Assert.Equal(AiAskStatus.Answered, result.Status);
        Assert.NotNull(result.Answer);
        var answer = result.Answer!;
        Assert.False(answer.Fallback);
        Assert.False(answer.Cached);
        Assert.Equal([evalCase.ExpectedTool], answer.Tools.ToArray());
        Assert.Single(harness.Messages.Messages);

        var referenceHarness = new AiTestHarness();
        var referenceSession = referenceHarness.CreateSession(marketplace: contextMarketplace);
        var reference = await referenceSession.ExecuteAsync(
            evalCase.ExpectedTool,
            BuildArguments(evalCase.Args),
            CancellationToken.None);
        var isReport = evalCase.ExpectedTool == AiToolNames.GenerateReport;
        if (isReport)
        {
            Assert.Equal(NormalizeReportIds(reference.Summary), NormalizeReportIds(answer.Text));
            AssertTableEqual(reference.Table, answer.Table, ignoreIdColumn: true);
        }
        else
        {
            Assert.Equal(reference.Summary, answer.Text);
            AssertTableEqual(reference.Table, answer.Table, ignoreIdColumn: false);
        }

        var normalizedText = isReport ? NormalizeReportIds(answer.Text) : answer.Text;
        var numbers = ExtractNumbers(normalizedText, answer.Table, ignoreIdColumn: isReport).ToList();
        Assert.NotEmpty(evalCase.ExpectedNumbers);
        Assert.Equal(evalCase.ExpectedNumbers, numbers);
        return numbers.Count;
    }

    private static Marketplace? ParseMarketplace(string? value)
        => value?.ToLowerInvariant() switch
        {
            null or "" or "all" => null,
            "wb" => Marketplace.Wb,
            "ozon" => Marketplace.Ozon,
            _ => throw new InvalidOperationException($"Unknown eval marketplace '{value}'."),
        };

    private static Dictionary<string, object?> BuildArguments(
        IReadOnlyDictionary<string, JsonElement> values)
    {
        var arguments = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (key, value) in values)
        {
            arguments[key] = value.ValueKind switch
            {
                JsonValueKind.String => value.GetString(),
                JsonValueKind.Number => value.GetInt32(),
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                JsonValueKind.Null => null,
                _ => value.GetRawText(),
            };
        }

        return arguments;
    }

    private static void AssertTableEqual(AiTable? expected, AiTable? actual, bool ignoreIdColumn)
    {
        if (expected is null)
        {
            Assert.Null(actual);
            return;
        }

        Assert.NotNull(actual);
        Assert.Equal(expected.Title, actual!.Title);
        Assert.Equal(expected.Columns.Count, actual.Columns.Count);
        for (var index = 0; index < expected.Columns.Count; index++)
        {
            Assert.Equal(expected.Columns[index], actual.Columns[index]);
        }

        Assert.Equal(expected.Rows.Count, actual.Rows.Count);
        for (var rowIndex = 0; rowIndex < expected.Rows.Count; rowIndex++)
        {
            var expectedRow = expected.Rows[rowIndex];
            var actualRow = actual.Rows[rowIndex];
            Assert.Equal(expectedRow.Count, actualRow.Count);
            foreach (var (key, value) in expectedRow)
            {
                if (ignoreIdColumn && key == "id")
                {
                    continue;
                }

                Assert.True(actualRow.TryGetValue(key, out var actualValue), $"Missing key '{key}'.");
                Assert.Equal(value, actualValue);
            }
        }
    }

    private static string NormalizeReportIds(string text)
        => GuidPattern().Replace(text, "{id}");

    private static IEnumerable<string> ExtractNumbers(
        string text,
        AiTable? table,
        bool ignoreIdColumn)
    {
        var numbers = DigitPattern().Matches(text).Select(match => match.Value).ToList();
        if (table is not null)
        {
            foreach (var row in table.Rows)
            {
                foreach (var (key, value) in row)
                {
                    if (ignoreIdColumn && key == "id")
                    {
                        continue;
                    }

                    numbers.AddRange(DigitPattern().Matches(value).Select(match => match.Value));
                }
            }
        }

        return numbers.OrderBy(value => value, StringComparer.Ordinal);
    }

    private static List<AiEvalCase> LoadCases()
    {
        var assembly = typeof(AiEvalTests).Assembly;
        using var stream = assembly.GetManifestResourceStream(EvalResource)
            ?? throw new InvalidOperationException($"Eval resource '{EvalResource}' was not found.");
        using var reader = new StreamReader(stream);
        return JsonSerializer.Deserialize<List<AiEvalCase>>(
                reader.ReadToEnd(),
                SerializerOptions)
            ?? throw new InvalidOperationException("Eval set could not be parsed.");
    }

    [GeneratedRegex(@"\d+")]
    private static partial Regex DigitPattern();

    [GeneratedRegex(@"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")]
    private static partial Regex GuidPattern();

    private sealed class AiEvalCase
    {
        public string Id { get; init; } = string.Empty;

        public string Question { get; init; } = string.Empty;

        public string? Context { get; init; }

        public string? Marketplace { get; init; }

        public string ExpectedTool { get; init; } = string.Empty;

        public Dictionary<string, JsonElement> Args { get; init; } = [];

        public List<string> ExpectedNumbers { get; init; } = [];
    }
}
