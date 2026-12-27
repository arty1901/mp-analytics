using System.Text;

namespace MpAnalytics.Ai;

internal static class PromptCatalog
{
    private const string NlqResource = "MpAnalytics.Ai.Prompts.nlq-system.md";
    private const string WeeklyResource = "MpAnalytics.Ai.Prompts.weekly-insights.md";

    public static string RenderNlqSystemPrompt(
        DateOnly today,
        string context,
        DateOnly from,
        DateOnly to,
        string marketplace)
    {
        var template = Load(NlqResource);
        return template
            .Replace("{{today}}", today.ToString("dd.MM.yyyy", System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{{context}}", context, StringComparison.Ordinal)
            .Replace("{{from}}", from.ToString("dd.MM.yyyy", System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{{to}}", to.ToString("dd.MM.yyyy", System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{{marketplace}}", marketplace, StringComparison.Ordinal);
    }

    public static string WeeklyInsightsSystemPrompt => Load(WeeklyResource);

    private static string Load(string resourceName)
    {
        var assembly = typeof(PromptCatalog).Assembly;
        using var stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Prompt resource '{resourceName}' was not found.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
