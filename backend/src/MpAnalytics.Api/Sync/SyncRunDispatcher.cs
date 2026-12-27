using System.Threading.Channels;

namespace MpAnalytics.Api.Sync;

public sealed class SyncRunDispatcher
{
    private readonly Channel<Guid> channel = Channel.CreateUnbounded<Guid>(
        new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false,
        });

    public bool TryEnqueue(Guid syncRunId) => channel.Writer.TryWrite(syncRunId);

    public IAsyncEnumerable<Guid> ReadAllAsync(CancellationToken cancellationToken)
        => channel.Reader.ReadAllAsync(cancellationToken);
}
