using MpAnalytics.Core.Metrics;

namespace MpAnalytics.UnitTests.Metrics;

public sealed class MetricRegistryTests
{
    [Fact]
    public void All_CodesAreUnique()
    {
        var codes = MetricRegistry.All.Select(metric => metric.Code).ToList();

        Assert.Equal(codes.Count, codes.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void All_ContainsImplementedSprint3Metrics()
    {
        var codes = MetricRegistry.All.Select(metric => metric.Code).ToHashSet(StringComparer.Ordinal);

        string[] expected =
        [
            "gmv_ordered",
            "gmv_bought",
            "orders",
            "buyouts",
            "cancellations",
            "returns",
            "units_ordered",
            "units_bought",
            "average_check",
            "cogs",
            "gross_profit",
            "gross_margin_percent",
            "units_without_cost",
        ];

        foreach (var code in expected)
        {
            var metric = Assert.Single(MetricRegistry.All, item => item.Code == code);
            Assert.True(metric.Available, $"{code} must be available");
            Assert.False(string.IsNullOrWhiteSpace(metric.Title));
            Assert.False(string.IsNullOrWhiteSpace(metric.Formula));
            Assert.False(string.IsNullOrWhiteSpace(metric.Source));
            Assert.False(string.IsNullOrWhiteSpace(metric.Granularity));
        }
    }

    [Fact]
    public void All_ContainsImplementedSprint5Metrics()
    {
        string[] expected =
        [
            "ads",
            "drr",
            "roas",
            "ctr",
            "cpc",
            "abc_class",
            "xyz_class",
            "days_of_cover",
            "oos_days",
            "lost_sales_estimate",
            "turnover_days",
        ];

        foreach (var code in expected)
        {
            var metric = Assert.Single(MetricRegistry.All, item => item.Code == code);
            Assert.True(metric.Available, $"{code} must be available");
            Assert.False(string.IsNullOrWhiteSpace(metric.Formula));
            Assert.False(string.IsNullOrWhiteSpace(metric.Source));
        }
    }

    [Theory]
    [InlineData("commission")]
    [InlineData("logistics")]
    [InlineData("storage")]
    [InlineData("acquiring")]
    [InlineData("net_revenue")]
    [InlineData("contribution_margin")]
    public void All_UnavailableMetricsAreMarkedWithReason(string code)
    {
        var metric = Assert.Single(MetricRegistry.All, item => item.Code == code);

        Assert.False(metric.Available);
        Assert.NotNull(metric.Note);
        Assert.Contains("нет данных", metric.Note, StringComparison.Ordinal);
    }

    [Fact]
    public void Unavailable_ReturnsOnlyUnavailableDefinitions()
    {
        var unavailable = MetricRegistry.Unavailable;

        Assert.NotEmpty(unavailable);
        Assert.All(unavailable, metric => Assert.False(metric.Available));
    }
}
