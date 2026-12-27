using System.Threading.Channels;
using MpAnalytics.Core.Bot;

namespace MpAnalytics.Api.Bot;

public sealed class TelegramUpdateDispatcher
{
    private readonly Channel<TelegramIncomingUpdate> channel =
        Channel.CreateUnbounded<TelegramIncomingUpdate>();

    public bool TryEnqueue(TelegramIncomingUpdate update)
        => channel.Writer.TryWrite(update);

    public IAsyncEnumerable<TelegramIncomingUpdate> ReadAllAsync(CancellationToken cancellationToken)
        => channel.Reader.ReadAllAsync(cancellationToken);
}
