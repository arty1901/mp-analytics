using System.Threading.Channels;
using MpAnalytics.Core.Accounts;

namespace MpAnalytics.Api.Sync;

public readonly record struct SyncQueueItem(Guid RunId, Marketplace Marketplace);

public sealed class SyncRunDispatcher
{
    private readonly Channel<SyncQueueItem> channel = Channel.CreateUnbounded<SyncQueueItem>(
        new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false,
        });

    public bool TryEnqueue(Guid syncRunId, Marketplace marketplace)
        => channel.Writer.TryWrite(new SyncQueueItem(syncRunId, marketplace));

    public IAsyncEnumerable<SyncQueueItem> ReadAllAsync(CancellationToken cancellationToken)
        => channel.Reader.ReadAllAsync(cancellationToken);
}
