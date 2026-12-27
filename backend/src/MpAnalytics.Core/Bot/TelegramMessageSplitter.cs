namespace MpAnalytics.Core.Bot;

public static class TelegramMessageSplitter
{
    public const int MaxMessageLength = 4096;

    public static IReadOnlyList<string> Split(string? text, int maxLength = MaxMessageLength)
    {
        if (maxLength <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxLength), maxLength, "Max length must be positive.");
        }

        if (string.IsNullOrEmpty(text))
        {
            return [];
        }

        var normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal);
        if (normalized.Length <= maxLength)
        {
            return [normalized];
        }

        var chunks = new List<string>();
        var remaining = normalized;
        while (remaining.Length > maxLength)
        {
            var cut = FindCut(remaining, maxLength);
            var chunk = remaining[..cut].TrimEnd();
            if (chunk.Length > 0)
            {
                chunks.Add(chunk);
            }

            remaining = remaining[cut..].TrimStart('\n', ' ');
        }

        if (remaining.Length > 0)
        {
            chunks.Add(remaining);
        }

        return chunks;
    }

    private static int FindCut(string text, int maxLength)
    {
        var window = text[..maxLength];
        var paragraphBreak = window.LastIndexOf("\n\n", StringComparison.Ordinal);
        if (paragraphBreak > 0)
        {
            return paragraphBreak + 2;
        }

        var lineBreak = window.LastIndexOf('\n');
        if (lineBreak > 0)
        {
            return lineBreak + 1;
        }

        var space = window.LastIndexOf(' ');
        if (space > 0)
        {
            return space + 1;
        }

        return maxLength;
    }
}
