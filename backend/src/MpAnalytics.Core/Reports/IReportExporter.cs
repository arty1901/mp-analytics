namespace MpAnalytics.Core.Reports;

public interface IReportExporter
{
    byte[] Export(ReportDocument document);
}
