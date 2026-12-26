using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Options;

namespace MpAnalytics.IntegrationTests;

[Collection(ApiTestGroup.Name)]
public sealed class LoggingTests(ApiFactory factory)
{
    [Fact]
    public void Logging_UsesJsonConsoleFormatter()
    {
        var options = factory.Services
            .GetRequiredService<IOptionsMonitor<ConsoleLoggerOptions>>()
            .CurrentValue;

        Assert.Equal(ConsoleFormatterNames.Json, options.FormatterName);
    }
}
