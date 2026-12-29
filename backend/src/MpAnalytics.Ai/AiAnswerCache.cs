using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Ai;

namespace MpAnalytics.Ai;

internal sealed class AiAnswerCache
{
    public const int MaxEntries = 500;

    private readonly Dictionary<string, Entry> entries = new(StringComparer.Ordinal);
    private readonly object sync = new();

    public bool TryGet(string key, DateTimeOffset now, out AiAnswer answer)
    {
        lock (sync)
        {
            if (entries.TryGetValue(key, out var entry))
            {
                if (entry.ExpiresAt > now)
                {
                    answer = entry.Answer;
                    return true;
                }

                entries.Remove(key);
            }
        }

        answer = null!;
        return false;
    }

    public void Set(string key, AiAnswer answer, DateTimeOffset now, int ttlMinutes)
    {
        ArgumentNullException.ThrowIfNull(answer);
        var expiresAt = now.AddMinutes(Math.Max(1, ttlMinutes));
        lock (sync)
        {
            if (entries.Count >= MaxEntries)
            {
                RemoveExpiredOrOldest(now);
            }

            entries[key] = new Entry(answer, expiresAt);
        }
    }

    public static string BuildKey(
        Guid workspaceId,
        string question,
        string? context,
        DateOnly from,
        DateOnly to,
        Marketplace? marketplace,
        string model)
    {
        var normalized = string.Join(
            ' ',
            question.Trim().ToLowerInvariant()
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var marketplaceValue = marketplace is { } value
            ? value == Marketplace.Wb ? "wb" : "ozon"
            : "all";
        return string.Join(
            '|',
            workspaceId.ToString("D"),
            model.Trim().ToLowerInvariant(),
            normalized,
            context?.Trim().ToLowerInvariant() ?? string.Empty,
            from.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            to.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            marketplaceValue);
    }

    private void RemoveExpiredOrOldest(DateTimeOffset now)
    {
        var expired = entries
            .Where(pair => pair.Value.ExpiresAt <= now)
            .Select(pair => pair.Key)
            .ToList();
        foreach (var key in expired)
        {
            entries.Remove(key);
        }

        if (entries.Count < MaxEntries)
        {
            return;
        }

        var oldest = entries.MinBy(pair => pair.Value.ExpiresAt).Key;
        entries.Remove(oldest);
    }

    private sealed record Entry(AiAnswer Answer, DateTimeOffset ExpiresAt);
}
