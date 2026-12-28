using MpAnalytics.Infrastructure.Integrations.Common;

namespace MpAnalytics.UnitTests.Analytics;

public sealed class AnalyticsJsonParserTests
{
    [Fact]
    public void ParseFunnel_TimestampDate_IsConvertedToMoscowDate()
    {
        var records = AnalyticsJsonParser.ParseFunnel(
            """[{"date":"2026-12-27T22:30:00Z","productId":"p1","views":10}]""");

        var record = Assert.Single(records);
        Assert.Equal(new DateOnly(2026, 12, 28), record.Date);
        Assert.Equal("p1", record.ProductExternalId);
        Assert.Equal(10, record.Views);
    }
}
