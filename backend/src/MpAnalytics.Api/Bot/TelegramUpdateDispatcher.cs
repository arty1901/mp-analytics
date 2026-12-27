using System.Threading.Channels;
using MpAnalytics.Core.Bot;

namespace MpAnalytics.Api.Bot;

public sealed class TelegramUpdateDispatcher : IHostedService
{
    public const int DefaultCapacity = 256;

    private readonly Channel<TelegramIncomingUpdate> channel;

    [ActivatorUtilitiesConstructor]
    public TelegramUpdateDispatcher()
        : this(DefaultCapacity)
    {
    }

    public TelegramUpdateDispatcher(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);
        channel = Channel.CreateBounded<TelegramIncomingUpdate>(new BoundedChannelOptions(capacity)
        {
            SingleReader = true,
            SingleWriter = false,
            FullMode = BoundedChannelFullMode.Wait,
        });
    }

    public bool TryEnqueue(TelegramIncomingUpdate update)
        => channel.Writer.TryWrite(update);

    public IAsyncEnumerable<TelegramIncomingUpdate> ReadAllAsync(CancellationToken cancellationToken)
        => channel.Reader.ReadAllAsync(cancellationToken);

    public bool TryDequeue(out TelegramIncomingUpdate? update)
        => channel.Reader.TryRead(out update);

    public Task StartAsync(CancellationToken cancellationToken)
        => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken)
    {
        channel.Writer.TryComplete();
        return Task.CompletedTask;
    }
}
