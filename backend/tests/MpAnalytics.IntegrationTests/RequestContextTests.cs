using System.Net;
using System.Text.RegularExpressions;

namespace MpAnalytics.IntegrationTests;

[Collection(ApiTestGroup.Name)]
public sealed partial class RequestContextTests(ApiFactory factory)
{
    [Fact]
    public async Task RequestContext_AcceptsValidCorrelationId_AndAddsSecurityHeaders()
    {
        const string correlationId = "corr-test_123.abc";
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health");
        request.Headers.Add("X-Correlation-Id", correlationId);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            correlationId,
            Assert.Single(response.Headers.GetValues("X-Correlation-Id")));
        Assert.Equal(
            "nosniff",
            Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal(
            "strict-origin-when-cross-origin",
            Assert.Single(response.Headers.GetValues("Referrer-Policy")));
    }

    [Fact]
    public async Task RequestContext_ReplacesUnsafeCorrelationId()
    {
        const string unsafeCorrelationId = "<script>alert(1)</script>";
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health");
        request.Headers.TryAddWithoutValidation("X-Correlation-Id", unsafeCorrelationId);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var resolved = Assert.Single(response.Headers.GetValues("X-Correlation-Id"));
        Assert.NotEqual(unsafeCorrelationId, resolved);
        Assert.Matches(GeneratedCorrelationIdRegex(), resolved);
    }

    [Fact]
    public async Task ApiRequests_ReturnNoStoreCacheControl()
    {
        using var client = factory.CreateClient();
        using var response = await client.PostAsync("/api/v1/auth/dev", content: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
    }

    [GeneratedRegex("^[0-9a-f]{32}$")]
    private static partial Regex GeneratedCorrelationIdRegex();
}
