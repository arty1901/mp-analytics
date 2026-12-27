namespace MpAnalytics.Core.Reports;

public interface IReportJobEnqueuer
{
    bool TryEnqueue(Guid reportId);
}
