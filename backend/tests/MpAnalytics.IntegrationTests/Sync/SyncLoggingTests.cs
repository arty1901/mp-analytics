using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using MpAnalytics.IntegrationTests.Ozon;
using MpAnalytics.IntegrationTests.Wb;

namespace MpAnalytics.IntegrationTests.Sync;

[Collection(ApiTestGroup.Name)]
public sealed class SyncLoggingTests(ApiFactory factory)
{
    [Fact]
    public async Task TokenAndSyncFlow_DoesNotLogOrReturnToken()
    {
        const string token = "secret-token-that-must-not-leak";
        var capture = new CapturingLoggerProvider();
        using var loggingFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Sync:Scheduling:Enabled"] = "false",
                }));
            builder.ConfigureLogging(logging => logging.AddProvider(capture));
        });
        using var client = loggingFactory.CreateClient();
        var accessToken = await WbTestApi.SignInAsDevAsync(client);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using var putResponse = await client.PutAsJsonAsync(
            "/api/v1/settings/wb/token",
            new { token });
        Assert.True(putResponse.IsSuccessStatusCode);
        var putContent = await putResponse.Content.ReadAsStringAsync();
        Assert.DoesNotContain(token, putContent, StringComparison.Ordinal);

        using var statusResponse = await client.GetAsync("/api/v1/settings/wb/token");
        Assert.DoesNotContain(
            token,
            await statusResponse.Content.ReadAsStringAsync(),
            StringComparison.Ordinal);

        await WbTestApi.WaitForIdleAsync(client);
        using var syncResponse = await client.PostAsJsonAsync("/api/v1/sync", new { type = "full" });
        Assert.Equal(System.Net.HttpStatusCode.Accepted, syncResponse.StatusCode);
        using var syncBody = JsonDocument.Parse(await syncResponse.Content.ReadAsStringAsync());
        var runId = syncBody.RootElement.GetProperty("runId").GetGuid();
        var run = await WbTestApi.WaitForRunCompletionAsync(client, runId);
        Assert.Equal("succeeded", run.GetProperty("status").GetString());

        var messages = capture.Messages.ToArray();
        Assert.NotEmpty(messages);
        Assert.DoesNotContain(messages, message => message.Contains(token, StringComparison.Ordinal));
        Assert.Contains(messages, message => message.Contains("WB token updated", StringComparison.Ordinal));
        Assert.Contains(messages, message => message.Contains(
            $"WB sync run {runId} started",
            StringComparison.Ordinal));
        Assert.Contains(messages, message => message.Contains(
            $"WB sync run {runId} succeeded",
            StringComparison.Ordinal));

        using var syncStatusResponse = await client.GetAsync("/api/v1/sync/status");
        Assert.DoesNotContain(
            token,
            await syncStatusResponse.Content.ReadAsStringAsync(),
            StringComparison.Ordinal);

        await WbTestApi.EnsureWbTokenConfiguredAsync(client);
    }

    [Fact]
    public async Task OzonCredentialsAndSyncFlow_DoesNotLogOrReturnSecrets()
    {
        const string clientId = "ozon-log-client-123";
        const string apiKey = "ozon-secret-key-must-not-leak";
        const string performanceKey = "ozon-performance-secret-must-not-leak";
        var capture = new CapturingLoggerProvider();
        using var loggingFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Sync:Scheduling:Enabled"] = "false",
                }));
            builder.ConfigureLogging(logging => logging.AddProvider(capture));
        });
        using var client = loggingFactory.CreateClient();
        var accessToken = await WbTestApi.SignInAsDevAsync(client);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        try
        {
            using var putResponse = await client.PutAsJsonAsync(
                "/api/v1/settings/ozon/credentials",
                new { clientId, apiKey, performanceApiKey = performanceKey });
            Assert.True(putResponse.IsSuccessStatusCode);
            var putContent = await putResponse.Content.ReadAsStringAsync();
            Assert.DoesNotContain(clientId, putContent, StringComparison.Ordinal);
            Assert.DoesNotContain(apiKey, putContent, StringComparison.Ordinal);
            Assert.DoesNotContain(performanceKey, putContent, StringComparison.Ordinal);

            using var statusResponse = await client.GetAsync("/api/v1/settings/ozon/credentials");
            var statusContent = await statusResponse.Content.ReadAsStringAsync();
            Assert.DoesNotContain(clientId, statusContent, StringComparison.Ordinal);
            Assert.DoesNotContain(apiKey, statusContent, StringComparison.Ordinal);
            Assert.DoesNotContain(performanceKey, statusContent, StringComparison.Ordinal);

            await OzonTestApi.ResetOzonSyncRunsAsync(factory);
            await OzonTestApi.WaitForIdleAsync(client);
            using var syncResponse = await client.PostAsJsonAsync(
                "/api/v1/sync",
                new { type = "full", marketplace = "ozon" });
            Assert.Equal(System.Net.HttpStatusCode.Accepted, syncResponse.StatusCode);
            using var syncBody = JsonDocument.Parse(await syncResponse.Content.ReadAsStringAsync());
            var runId = syncBody.RootElement.GetProperty("runId").GetGuid();
            var run = await OzonTestApi.WaitForRunCompletionAsync(client, runId);
            Assert.Equal("succeeded", run.GetProperty("status").GetString());

            var messages = capture.Messages.ToArray();
            Assert.NotEmpty(messages);
            Assert.DoesNotContain(messages, message =>
                message.Contains(clientId, StringComparison.Ordinal)
                || message.Contains(apiKey, StringComparison.Ordinal)
                || message.Contains(performanceKey, StringComparison.Ordinal));
            Assert.Contains(messages, message => message.Contains("Ozon credentials updated", StringComparison.Ordinal));
            Assert.Contains(messages, message => message.Contains(
                $"Ozon sync run {runId} started",
                StringComparison.Ordinal));
            Assert.Contains(messages, message => message.Contains(
                $"Ozon sync run {runId} succeeded",
                StringComparison.Ordinal));

            using var syncStatusResponse = await client.GetAsync("/api/v1/sync/status?marketplace=ozon");
            var syncStatusContent = await syncStatusResponse.Content.ReadAsStringAsync();
            Assert.DoesNotContain(clientId, syncStatusContent, StringComparison.Ordinal);
            Assert.DoesNotContain(apiKey, syncStatusContent, StringComparison.Ordinal);
        }
        finally
        {
            await OzonTestApi.EnsureOzonCredentialsConfiguredAsync(client);
        }
    }

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        public ConcurrentQueue<string> Messages { get; } = new();

        public ILogger CreateLogger(string categoryName) => new CapturingLogger(Messages);

        public void Dispose()
        {
        }

        private sealed class CapturingLogger(ConcurrentQueue<string> messages) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull
                => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
                => messages.Enqueue(formatter(state, exception));
        }
    }
}
