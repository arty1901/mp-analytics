using System.Collections.Concurrent;

namespace MpAnalytics.Core.Bot;

public sealed class TelegramWorkspaceSelectionStore
{
    private const int MaxEntries = 10_000;

    private readonly ConcurrentDictionary<long, Guid> selections = new();

    public Guid? Get(long telegramUserId)
        => selections.TryGetValue(telegramUserId, out var workspaceId) ? workspaceId : null;

    public void Set(long telegramUserId, Guid workspaceId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(telegramUserId);

        if (workspaceId == Guid.Empty)
        {
            throw new ArgumentException("Workspace id must not be empty.", nameof(workspaceId));
        }

        if (selections.Count >= MaxEntries && !selections.ContainsKey(telegramUserId))
        {
            selections.Clear();
        }

        selections[telegramUserId] = workspaceId;
    }
}
