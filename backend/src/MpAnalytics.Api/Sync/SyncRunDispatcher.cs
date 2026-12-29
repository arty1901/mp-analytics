using System.Threading.Channels;
using MpAnalytics.Core.Accounts;

namespace MpAnalytics.Api.Sync;

public readonly record struct SyncQueueItem(
    Guid RunId,
    Marketplace Marketplace,
    Guid WorkspaceId = default);

public sealed class SyncRunDispatcher : IHostedService
{
    public const int DefaultCapacityPerMarketplace = 16;

    private readonly Channel<SyncQueueItem> wbChannel;
    private readonly Channel<SyncQueueItem> ozonChannel;

    [ActivatorUtilitiesConstructor]
    public SyncRunDispatcher()
        : this(DefaultCapacityPerMarketplace)
    {
    }

    public SyncRunDispatcher(int capacityPerMarketplace)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacityPerMarketplace, 1);
        wbChannel = CreateChannel(capacityPerMarketplace);
        ozonChannel = CreateChannel(capacityPerMarketplace);
    }

    public bool TryEnqueue(
        Guid syncRunId,
        Marketplace marketplace,
        Guid workspaceId = default)
        => ChannelFor(marketplace).Writer.TryWrite(
            new SyncQueueItem(syncRunId, marketplace, workspaceId));

    public IAsyncEnumerable<SyncQueueItem> ReadAllAsync(
        Marketplace marketplace,
        CancellationToken cancellationToken)
        => ChannelFor(marketplace).Reader.ReadAllAsync(cancellationToken);

    public bool TryDequeue(Marketplace marketplace, out SyncQueueItem item)
        => ChannelFor(marketplace).Reader.TryRead(out item);

    public Task StartAsync(CancellationToken cancellationToken)
        => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken)
    {
        wbChannel.Writer.TryComplete();
        ozonChannel.Writer.TryComplete();
        return Task.CompletedTask;
    }

    private Channel<SyncQueueItem> ChannelFor(Marketplace marketplace)
        => marketplace switch
        {
            Marketplace.Wb => wbChannel,
            Marketplace.Ozon => ozonChannel,
            _ => throw new InvalidOperationException($"Unknown marketplace '{marketplace}'."),
        };

    private static Channel<SyncQueueItem> CreateChannel(int capacity)
        => Channel.CreateBounded<SyncQueueItem>(new BoundedChannelOptions(capacity)
        {
            SingleReader = true,
            SingleWriter = false,
            FullMode = BoundedChannelFullMode.Wait,
        });
}
