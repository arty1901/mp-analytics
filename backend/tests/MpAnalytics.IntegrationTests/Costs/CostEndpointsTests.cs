using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MpAnalytics.IntegrationTests.Ozon;

namespace MpAnalytics.IntegrationTests.Costs;

[Collection(ApiTestGroup.Name)]
public sealed class CostEndpointsTests(ApiFactory factory)
{
    [Fact]
    public async Task CostEndpoints_WithoutToken_ReturnUnauthorized()
    {
        using var client = factory.CreateClient();
        var sku = NewSku();

        using var getList = await client.GetAsync("/api/v1/costs");
        using var getSku = await client.GetAsync($"/api/v1/costs/{sku}");
        using var put = await client.PutAsJsonAsync(
            $"/api/v1/costs/{sku}",
            new { cost = 10m, packagingCost = 0m, otherCosts = 0m });

        Assert.Equal(HttpStatusCode.Unauthorized, getList.StatusCode);
        Assert.Equal("application/problem+json", getList.Content.Headers.ContentType?.MediaType);
        Assert.Equal(HttpStatusCode.Unauthorized, getSku.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, put.StatusCode);
    }

    [Fact]
    public async Task PutCost_CreatesNormalizesAndUpdatesSameEffectiveDateVersion()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var d1 = today.AddMonths(-2);
        var d2 = today.AddMonths(-1);
        var d3 = today.AddDays(30);
        var skuLower = NewSku();
        var skuUpper = skuLower.ToUpperInvariant();
        using var client = await OzonTestApi.CreateAuthorizedClientAsync(factory);
        var devUserId = await GetDevUserIdAsync(client);

        using var createResponse = await client.PutAsJsonAsync(
            $"/api/v1/costs/{skuLower}",
            new
            {
                cost = 100.50m,
                packagingCost = 10m,
                otherCosts = 5m,
                effectiveFrom = FormatDate(d1),
                note = "  initial  ",
            });
        Assert.Equal(HttpStatusCode.OK, createResponse.StatusCode);
        using var createdBody = JsonDocument.Parse(await createResponse.Content.ReadAsStringAsync());
        var created = createdBody.RootElement.Clone();
        var firstId = created.GetProperty("id").GetGuid();
        Assert.Equal(skuUpper, created.GetProperty("sku").GetString());
        Assert.Equal(100.50m, created.GetProperty("cost").GetDecimal());
        Assert.Equal(10m, created.GetProperty("packagingCost").GetDecimal());
        Assert.Equal(5m, created.GetProperty("otherCosts").GetDecimal());
        Assert.Equal(115.50m, created.GetProperty("totalUnitCost").GetDecimal());
        Assert.Equal(FormatDate(d1), created.GetProperty("effectiveFrom").GetString());
        Assert.Equal("initial", created.GetProperty("note").GetString());
        Assert.Equal(devUserId, created.GetProperty("createdBy").GetGuid());
        Assert.Equal(JsonValueKind.String, created.GetProperty("createdAt").ValueKind);
        Assert.Equal(JsonValueKind.Null, created.GetProperty("updatedAt").ValueKind);

        using var secondResponse = await client.PutAsJsonAsync(
            $"/api/v1/costs/{skuLower}",
            new
            {
                cost = 120m,
                packagingCost = 0m,
                otherCosts = 0m,
                effectiveFrom = FormatDate(d2),
            });
        Assert.Equal(HttpStatusCode.OK, secondResponse.StatusCode);
        using var secondBody = JsonDocument.Parse(await secondResponse.Content.ReadAsStringAsync());
        var second = secondBody.RootElement.Clone();
        var secondId = second.GetProperty("id").GetGuid();
        Assert.NotEqual(firstId, secondId);
        Assert.Equal(JsonValueKind.Null, second.GetProperty("note").ValueKind);
        var secondCreatedAt = second.GetProperty("createdAt").GetDateTimeOffset();

        using var updateResponse = await client.PutAsJsonAsync(
            $"/api/v1/costs/{skuUpper}",
            new
            {
                cost = 125m,
                packagingCost = 2m,
                otherCosts = 1m,
                effectiveFrom = FormatDate(d2),
                note = "fix",
            });
        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);
        using var updateBody = JsonDocument.Parse(await updateResponse.Content.ReadAsStringAsync());
        var updated = updateBody.RootElement.Clone();
        Assert.Equal(secondId, updated.GetProperty("id").GetGuid());
        Assert.Equal(125m, updated.GetProperty("cost").GetDecimal());
        Assert.Equal(2m, updated.GetProperty("packagingCost").GetDecimal());
        Assert.Equal(1m, updated.GetProperty("otherCosts").GetDecimal());
        Assert.Equal(128m, updated.GetProperty("totalUnitCost").GetDecimal());
        Assert.Equal("fix", updated.GetProperty("note").GetString());
        Assert.Equal(devUserId, updated.GetProperty("createdBy").GetGuid());
        Assert.Equal(secondCreatedAt, updated.GetProperty("createdAt").GetDateTimeOffset());
        Assert.Equal(JsonValueKind.String, updated.GetProperty("updatedAt").ValueKind);

        using var getResponse = await client.GetAsync($"/api/v1/costs/{skuUpper}");
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);
        using var getBody = JsonDocument.Parse(await getResponse.Content.ReadAsStringAsync());
        var view = getBody.RootElement;
        Assert.Equal(skuUpper, view.GetProperty("sku").GetString());
        Assert.Equal(125m, view.GetProperty("current").GetProperty("cost").GetDecimal());
        Assert.Equal(FormatDate(d2), view.GetProperty("current").GetProperty("effectiveFrom").GetString());
        var history = view.GetProperty("history").EnumerateArray().ToList();
        Assert.Equal(
            [FormatDate(d2), FormatDate(d1)],
            history.Select(entry => entry.GetProperty("effectiveFrom").GetString()));
        Assert.Equal(100.50m, history[1].GetProperty("cost").GetDecimal());

        var onFirstDate = await GetCurrentCostAsync(client, FormatDate(d1), skuUpper);
        Assert.Equal(100.50m, onFirstDate);
        var onSecondDate = await GetCurrentCostAsync(client, FormatDate(d2), skuUpper);
        Assert.Equal(125m, onSecondDate);
        var beforeFirstDate = await LoadCurrentCostsAsync(client, FormatDate(d1.AddDays(-1)));
        Assert.DoesNotContain(beforeFirstDate, entry =>
            entry.GetProperty("sku").GetString() == skuUpper);

        using var futureResponse = await client.PutAsJsonAsync(
            $"/api/v1/costs/{skuLower}",
            new
            {
                cost = 200m,
                packagingCost = 0m,
                otherCosts = 0m,
                effectiveFrom = FormatDate(d3),
            });
        Assert.Equal(HttpStatusCode.OK, futureResponse.StatusCode);

        using var viewAfterFuture = await client.GetAsync($"/api/v1/costs/{skuUpper}");
        using var viewAfterFutureBody = JsonDocument.Parse(
            await viewAfterFuture.Content.ReadAsStringAsync());
        Assert.Equal(
            125m,
            viewAfterFutureBody.RootElement.GetProperty("current").GetProperty("cost").GetDecimal());
        Assert.Equal(
            3,
            viewAfterFutureBody.RootElement.GetProperty("history").GetArrayLength());
        Assert.Equal(125m, await GetCurrentCostAsync(client, FormatDate(today), skuUpper));
        Assert.Equal(200m, await GetCurrentCostAsync(client, FormatDate(d3), skuUpper));
    }

    [Fact]
    public async Task PutCost_InvalidValuesAndUnknownSku_ReturnErrors()
    {
        using var client = await OzonTestApi.CreateAuthorizedClientAsync(factory);
        var sku = NewSku();

        using var negative = await client.PutAsJsonAsync(
            $"/api/v1/costs/{sku}",
            new { cost = -1m, packagingCost = 0m, otherCosts = 0m });
        Assert.Equal(HttpStatusCode.BadRequest, negative.StatusCode);
        Assert.Equal("application/problem+json", negative.Content.Headers.ContentType?.MediaType);

        using var tooPrecise = await client.PutAsJsonAsync(
            $"/api/v1/costs/{sku}",
            new { cost = 10m, packagingCost = 1.234m, otherCosts = 0m });
        Assert.Equal(HttpStatusCode.BadRequest, tooPrecise.StatusCode);
        Assert.Equal("application/problem+json", tooPrecise.Content.Headers.ContentType?.MediaType);

        using var tooLarge = await client.PutAsJsonAsync(
            $"/api/v1/costs/{sku}",
            new { cost = 10m, packagingCost = 0m, otherCosts = 10000000000000000m });
        Assert.Equal(HttpStatusCode.BadRequest, tooLarge.StatusCode);

        var tooLongSku = new string('x', 129);
        using var tooLong = await client.PutAsJsonAsync(
            $"/api/v1/costs/{tooLongSku}",
            new { cost = 10m, packagingCost = 0m, otherCosts = 0m });
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.Equal("application/problem+json", tooLong.Content.Headers.ContentType?.MediaType);

        using var notFoundGet = await client.GetAsync($"/api/v1/costs/{sku}");
        Assert.Equal(HttpStatusCode.NotFound, notFoundGet.StatusCode);
        Assert.Equal(
            "application/problem+json",
            notFoundGet.Content.Headers.ContentType?.MediaType);

        using var invalidDate = await client.GetAsync("/api/v1/costs?effectiveOn=not-a-date");
        Assert.Equal(HttpStatusCode.BadRequest, invalidDate.StatusCode);
        Assert.Equal("application/problem+json", invalidDate.Content.Headers.ContentType?.MediaType);

        using var unknownSku = await client.GetAsync($"/api/v1/costs/{NewSku()}");
        Assert.Equal(HttpStatusCode.NotFound, unknownSku.StatusCode);
        Assert.Equal("application/problem+json", unknownSku.Content.Headers.ContentType?.MediaType);
    }

    private static string NewSku() => $"cost-{Guid.NewGuid():N}";

    private static string FormatDate(DateOnly value)
        => value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static async Task<List<JsonElement>> LoadCurrentCostsAsync(HttpClient client, string effectiveOn)
    {
        using var response = await client.GetAsync($"/api/v1/costs?effectiveOn={effectiveOn}");
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.EnumerateArray().Select(element => element.Clone()).ToList();
    }

    private static async Task<decimal?> GetCurrentCostAsync(
        HttpClient client,
        string effectiveOn,
        string sku)
    {
        var costs = await LoadCurrentCostsAsync(client, effectiveOn);
        var entry = costs.FirstOrDefault(item => item.GetProperty("sku").GetString() == sku);
        return entry.ValueKind == JsonValueKind.Undefined
            ? null
            : entry.GetProperty("cost").GetDecimal();
    }

    private static async Task<Guid> GetDevUserIdAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/api/v1/me");
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("id").GetGuid();
    }
}
