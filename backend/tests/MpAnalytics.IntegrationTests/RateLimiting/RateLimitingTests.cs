using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace MpAnalytics.IntegrationTests.RateLimiting;

[Collection(ApiTestGroup.Name)]
public sealed class RateLimitingTests(ApiFactory factory)
{
    [Fact]
    public async Task AuthEndpoint_WhenRateLimitExceeded_Returns429ProblemDetails()
    {
        using var limitedFactory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["RateLimiting:AuthPermitLimit"] = "2",
                    ["RateLimiting:AuthWindowSeconds"] = "60",
                    ["RateLimiting:WebhookPermitLimit"] = "10000",
                    ["RateLimiting:ApiPermitLimit"] = "100000",
                })));
        using var client = limitedFactory.CreateClient();

        using var first = await client.PostAsJsonAsync("/api/v1/auth/telegram", new { initData = "bad" });
        using var second = await client.PostAsJsonAsync("/api/v1/auth/telegram", new { initData = "bad" });
        using var third = await client.PostAsJsonAsync("/api/v1/auth/telegram", new { initData = "bad" });

        Assert.Equal(HttpStatusCode.Unauthorized, first.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, second.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, third.StatusCode);
        Assert.Equal("application/problem+json", third.Content.Headers.ContentType?.MediaType);
        using var body = JsonDocument.Parse(await third.Content.ReadAsStringAsync());
        Assert.Equal("Слишком много запросов. Попробуйте позже.", body.RootElement.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Webhook_WhenRateLimitExceeded_Returns429ProblemDetails()
    {
        using var limitedFactory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["RateLimiting:AuthPermitLimit"] = "10000",
                    ["RateLimiting:WebhookPermitLimit"] = "1",
                    ["RateLimiting:WebhookWindowSeconds"] = "60",
                    ["RateLimiting:ApiPermitLimit"] = "100000",
                })));
        using var client = limitedFactory.CreateClient();
        var payload = new
        {
            update_id = 999_001,
            callback_query = new { id = "noop", from = new { id = 1 }, data = "noop" },
        };

        using var first = await Bot.BotTestApi.PostUpdateAsync(client, payload);
        using var second = await Bot.BotTestApi.PostUpdateAsync(client, payload);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, second.StatusCode);
        Assert.Equal("application/problem+json", second.Content.Headers.ContentType?.MediaType);
        using var body = JsonDocument.Parse(await second.Content.ReadAsStringAsync());
        Assert.Equal("Слишком много запросов. Попробуйте позже.", body.RootElement.GetProperty("title").GetString());
    }

    [Fact]
    public async Task AuthEndpoint_UsesForwardedClientIpForPartitions()
    {
        using var limitedFactory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["RateLimiting:AuthPermitLimit"] = "2",
                    ["RateLimiting:AuthWindowSeconds"] = "60",
                    ["RateLimiting:WebhookPermitLimit"] = "10000",
                    ["RateLimiting:ApiPermitLimit"] = "100000",
                })));
        using var client = limitedFactory.CreateClient();

        async Task<HttpResponseMessage> SendAsync(string forwardedFor)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/telegram")
            {
                Content = JsonContent.Create(new { initData = "bad" }),
            };
            request.Headers.Add("X-Forwarded-For", forwardedFor);
            return await client.SendAsync(request);
        }

        using var firstA = await SendAsync("198.51.100.10");
        using var secondA = await SendAsync("198.51.100.10");
        using var thirdA = await SendAsync("198.51.100.10");
        using var firstB = await SendAsync("198.51.100.11");

        Assert.Equal(HttpStatusCode.Unauthorized, firstA.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, secondA.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, thirdA.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, firstB.StatusCode);
    }

    [Fact]
    public async Task Request_WithExcessiveContentLength_Returns413ProblemDetails()
    {
        using var limitedFactory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["RateLimiting:AuthPermitLimit"] = "10000",
                    ["RateLimiting:WebhookPermitLimit"] = "10000",
                    ["RateLimiting:ApiPermitLimit"] = "100000",
                    ["RateLimiting:MaxRequestBodyBytes"] = "128",
                })));
        using var client = limitedFactory.CreateClient();

        using var response = await client.PostAsJsonAsync(
            "/api/v1/auth/telegram",
            new { initData = new string('a', 512) });

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Слишком большой запрос.", body.RootElement.GetProperty("title").GetString());
    }
}
