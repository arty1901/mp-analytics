using System.Threading.Channels;
using MpAnalytics.Core.Reports;

namespace MpAnalytics.Api.Reports;

public sealed class ReportJobDispatcher : IReportJobEnqueuer
{
    private readonly Channel<Guid> channel = Channel.CreateUnbounded<Guid>();

    public bool TryEnqueue(Guid reportId)
        => channel.Writer.TryWrite(reportId);

    public IAsyncEnumerable<Guid> ReadAllAsync(CancellationToken cancellationToken)
        => channel.Reader.ReadAllAsync(cancellationToken);
}
