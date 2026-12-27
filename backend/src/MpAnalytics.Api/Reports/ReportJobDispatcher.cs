using System.Threading.Channels;
using MpAnalytics.Core.Reports;

namespace MpAnalytics.Api.Reports;

public sealed class ReportJobDispatcher : IReportJobEnqueuer, IHostedService
{
    public const int DefaultCapacity = 100;

    private readonly Channel<Guid> channel;

    [ActivatorUtilitiesConstructor]
    public ReportJobDispatcher()
        : this(DefaultCapacity)
    {
    }

    public ReportJobDispatcher(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);
        channel = Channel.CreateBounded<Guid>(new BoundedChannelOptions(capacity)
        {
            SingleReader = true,
            SingleWriter = false,
            FullMode = BoundedChannelFullMode.Wait,
        });
    }

    public bool TryEnqueue(Guid reportId)
        => channel.Writer.TryWrite(reportId);

    public IAsyncEnumerable<Guid> ReadAllAsync(CancellationToken cancellationToken)
        => channel.Reader.ReadAllAsync(cancellationToken);

    public bool TryDequeue(out Guid reportId)
        => channel.Reader.TryRead(out reportId);

    public Task StartAsync(CancellationToken cancellationToken)
        => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken)
    {
        channel.Writer.TryComplete();
        return Task.CompletedTask;
    }
}
