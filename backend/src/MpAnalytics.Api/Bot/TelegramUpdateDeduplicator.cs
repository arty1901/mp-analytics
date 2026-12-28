using System.Collections.Concurrent;

namespace MpAnalytics.Api.Bot;

public sealed class TelegramUpdateDeduplicator(TimeProvider timeProvider)
{
    private const int MaxEntries = 10_000;
    private static readonly TimeSpan Retention = TimeSpan.FromMinutes(10);

    private readonly ConcurrentDictionary<long, DateTimeOffset> seen = new();

    public bool TryBegin(long updateId)
    {
        var now = timeProvider.GetUtcNow();
        if (seen.TryGetValue(updateId, out var expiresAt) && expiresAt > now)
        {
            return false;
        }

        if (seen.Count >= MaxEntries)
        {
            Prune(now);
        }

        seen[updateId] = now.Add(Retention);
        return true;
    }

    public void Forget(long updateId) => seen.TryRemove(updateId, out _);

    private void Prune(DateTimeOffset now)
    {
        foreach (var (updateId, expiresAt) in seen)
        {
            if (expiresAt <= now)
            {
                seen.TryRemove(updateId, out _);
            }
        }

        if (seen.Count < MaxEntries)
        {
            return;
        }

        var oldest = seen.OrderBy(entry => entry.Value).Take(seen.Count - (MaxEntries / 2));
        foreach (var (updateId, _) in oldest)
        {
            seen.TryRemove(updateId, out _);
        }
    }
}
