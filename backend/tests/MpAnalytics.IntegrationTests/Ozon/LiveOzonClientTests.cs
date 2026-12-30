using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MpAnalytics.Core.Analytics;
using MpAnalytics.Core.Ozon;
using MpAnalytics.Infrastructure.Integrations.Ozon;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;

namespace MpAnalytics.IntegrationTests.Ozon;

public sealed class LiveOzonClientTests
{
    private const string ClientId = "ozon-client-77";
    private const string ApiKey = "ozon-api-key-secret-123";
    private static readonly OzonCredentials Credentials = new(ClientId, ApiKey, "performance-secret-key");

    [Fact]
    public async Task ValidateCredentialsAsync_Valid_SendsHeadersAndReturnsTrue()
    {
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create()
                .WithPath("/v3/product/list")
                .WithHeader("Client-Id", ClientId)
                .WithHeader("Api-Key", ApiKey)
                .UsingPost())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithBody("""{"result":{"items":[],"total":0,"last_id":""}}"""));
        var rateLimiter = new RecordingRateLimiter();
        var client = CreateClient(server, rateLimiter: rateLimiter);

        var result = await client.ValidateCredentialsAsync(Credentials, CancellationToken.None);

        Assert.True(result);
        var entry = Assert.Single(server.LogEntries);
        Assert.Equal(ClientId, entry.RequestMessage!.Headers!["Client-Id"]!.Single());
        Assert.Equal(ApiKey, entry.RequestMessage.Headers["Api-Key"]!.Single());
        Assert.Equal([OzonRateLimitedMethod.Products], rateLimiter.Calls);
        using var body = JsonDocument.Parse(entry.RequestMessage.Body ?? string.Empty);
        Assert.Equal(1, body.RootElement.GetProperty("limit").GetInt32());
        Assert.Equal("ALL", body.RootElement.GetProperty("filter").GetProperty("visibility").GetString());
    }

    [Fact]
    public async Task ValidateCredentialsAsync_Unauthorized_ReturnsFalseWithoutRetry()
    {
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create().WithPath("/v3/product/list").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(401));
        var client = CreateClient(server);

        Assert.False(await client.ValidateCredentialsAsync(Credentials, CancellationToken.None));
        Assert.Single(server.LogEntries);
    }

    [Fact]
    public async Task ValidateCredentialsAsync_Forbidden_ReturnsFalse()
    {
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create().WithPath("/v3/product/list").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(403));
        var client = CreateClient(server);

        Assert.False(await client.ValidateCredentialsAsync(Credentials, CancellationToken.None));
        Assert.Single(server.LogEntries);
    }

    [Fact]
    public async Task ValidateCredentialsAsync_ServerError_RetriesThenThrowsSanitizedException()
    {
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create().WithPath("/v3/product/list").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(500).WithBody("internal error"));
        var client = CreateClient(server, options => options.MaxRetries = 2);

        var exception = await Assert.ThrowsAsync<OzonApiException>(
            () => client.ValidateCredentialsAsync(Credentials, CancellationToken.None));

        Assert.Equal(500, exception.StatusCode);
        Assert.DoesNotContain(ApiKey, exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(ClientId, exception.Message, StringComparison.Ordinal);
        Assert.Equal(3, server.LogEntries.Count);
    }

    [Fact]
    public async Task GetProductsAsync_SendsCursorAndParsesResponse()
    {
        const string responseBody = """
            {
              "result": {
                "items": [
                  { "product_id": 300001, "offer_id": "ART-1", "archived": false },
                  { "product_id": 300002, "offer_id": "ART-2", "archived": true }
                ],
                "total": 5,
                "last_id": "300002"
              }
            }
            """;
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create()
                .WithPath("/v3/product/list")
                .WithHeader("Client-Id", ClientId)
                .WithHeader("Api-Key", ApiKey)
                .UsingPost())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(responseBody));
        var rateLimiter = new RecordingRateLimiter();
        var client = CreateClient(server, rateLimiter: rateLimiter);

        var page = await client.GetProductsAsync(Credentials, lastId: "300000", limit: 2, CancellationToken.None);

        Assert.Equal(2, page.Items.Count);
        Assert.Equal(new OzonProductListItem(300001, "ART-1", Archived: false), page.Items[0]);
        Assert.Equal(new OzonProductListItem(300002, "ART-2", Archived: true), page.Items[1]);
        Assert.Equal("300002", page.NextLastId);
        Assert.Equal(responseBody, page.RawJson);
        Assert.Equal([OzonRateLimitedMethod.Products], rateLimiter.Calls);

        using var requestBody = JsonDocument.Parse(server.LogEntries.Single().RequestMessage!.Body ?? string.Empty);
        Assert.Equal("300000", requestBody.RootElement.GetProperty("last_id").GetString());
        Assert.Equal(2, requestBody.RootElement.GetProperty("limit").GetInt32());
        Assert.Equal("ALL", requestBody.RootElement.GetProperty("filter").GetProperty("visibility").GetString());
    }

    [Fact]
    public async Task GetProductsAsync_LastPage_ReturnsNullNextLastIdAndSendsEmptyCursor()
    {
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create().WithPath("/v3/product/list").UsingPost())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithBody("""{"result":{"items":[{"product_id":1,"offer_id":"A","archived":false}],"total":1,"last_id":""}}"""));
        var client = CreateClient(server);

        var page = await client.GetProductsAsync(Credentials, lastId: null, limit: 100, CancellationToken.None);

        Assert.Single(page.Items);
        Assert.Null(page.NextLastId);
        using var requestBody = JsonDocument.Parse(server.LogEntries.Single().RequestMessage!.Body ?? string.Empty);
        Assert.Equal(string.Empty, requestBody.RootElement.GetProperty("last_id").GetString());
    }

    [Fact]
    public async Task GetProductInfoAsync_SendsProductIdsAndParsesDetails()
    {
        const string responseBody = """
            {
              "items": [
                {
                  "id": 300001,
                  "offer_id": "ART-1",
                  "sku": 170300001,
                  "name": "Футболка",
                  "brand": "Vladawa",
                  "barcodes": ["3000000000001", "3000000000099"],
                  "category_id": 1701
                },
                {
                  "id": 300002,
                  "offer_id": "ART-2",
                  "sku": "170300002",
                  "name": "Кружка",
                  "barcode": "3000000000002",
                  "brand": "Vladawa Home",
                  "category_name": "Кружки"
                }
              ]
            }
            """;
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create().WithPath("/v3/product/info/list").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(responseBody));
        var rateLimiter = new RecordingRateLimiter();
        var client = CreateClient(server, rateLimiter: rateLimiter);

        var page = await client.GetProductInfoAsync(Credentials, [300001, 300002], CancellationToken.None);

        Assert.Equal(2, page.Items.Count);
        var first = page.Items[0];
        Assert.Equal(300001, first.ProductId);
        Assert.Equal("ART-1", first.OfferId);
        Assert.Equal(170300001, first.Sku);
        Assert.Equal("Футболка", first.Name);
        Assert.Equal("Vladawa", first.Brand);
        Assert.Equal(["3000000000001", "3000000000099"], first.Barcodes);
        Assert.Equal("1701", first.Category);
        var second = page.Items[1];
        Assert.Equal(170300002, second.Sku);
        Assert.Equal(["3000000000002"], second.Barcodes);
        Assert.Equal("Кружки", second.Category);
        Assert.Equal(responseBody, page.RawJson);
        Assert.Equal([OzonRateLimitedMethod.ProductInfo], rateLimiter.Calls);

        using var requestBody = JsonDocument.Parse(server.LogEntries.Single().RequestMessage!.Body ?? string.Empty);
        var ids = requestBody.RootElement.GetProperty("product_id")
            .EnumerateArray()
            .Select(element => element.GetString() ?? string.Empty)
            .ToArray();
        Assert.Equal(["300001", "300002"], ids);
    }

    [Fact]
    public async Task GetProductInfoAsync_EmptyIds_ReturnsEmptyPageWithoutRequest()
    {
        using var server = WireMockServer.Start();
        var client = CreateClient(server);

        var page = await client.GetProductInfoAsync(Credentials, [], CancellationToken.None);

        Assert.Empty(page.Items);
        Assert.Empty(server.LogEntries);
        using var raw = JsonDocument.Parse(page.RawJson);
        Assert.Equal(JsonValueKind.Object, raw.RootElement.ValueKind);
    }

    [Fact]
    public async Task GetPricesAsync_SendsCursorAndParsesPriceVariants()
    {
        const string responseBody = """
            {
              "cursor": "next-cursor",
              "items": [
                {
                  "product_id": 300001,
                  "offer_id": "ART-1",
                  "price": { "price": "1161.00", "old_price": "1290.00", "currency_code": "RUB" }
                },
                {
                  "product_id": 300002,
                  "offer_id": "ART-2",
                  "price": { "price": 100, "old_price": "0" }
                },
                {
                  "product_id": 300003,
                  "offer_id": "ART-3",
                  "price": { "price": "50.50", "old_price": null }
                }
              ],
              "total": 5
            }
            """;
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create()
                .WithPath("/v5/product/info/prices")
                .WithHeader("Client-Id", ClientId)
                .WithHeader("Api-Key", ApiKey)
                .UsingPost())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(responseBody));
        var rateLimiter = new RecordingRateLimiter();
        var client = CreateClient(server, rateLimiter: rateLimiter);

        var page = await client.GetPricesAsync(Credentials, cursor: "from-cursor", limit: 3, CancellationToken.None);

        Assert.Equal(3, page.Items.Count);
        Assert.Equal(new OzonPrice(300001, "ART-1", 1290m, 10m, 1161m, "RUB"), page.Items[0]);
        Assert.Equal(new OzonPrice(300002, "ART-2", 100m, 0m, 100m, "RUB"), page.Items[1]);
        Assert.Equal(new OzonPrice(300003, "ART-3", 50.5m, 0m, 50.5m, "RUB"), page.Items[2]);
        Assert.Equal("next-cursor", page.NextCursor);
        Assert.Equal(responseBody, page.RawJson);
        Assert.Equal([OzonRateLimitedMethod.Prices], rateLimiter.Calls);

        using var requestBody = JsonDocument.Parse(server.LogEntries.Single().RequestMessage!.Body ?? string.Empty);
        Assert.Equal("from-cursor", requestBody.RootElement.GetProperty("cursor").GetString());
        Assert.Equal(3, requestBody.RootElement.GetProperty("limit").GetInt32());
        Assert.Equal("ALL", requestBody.RootElement.GetProperty("filter").GetProperty("visibility").GetString());
    }

    [Fact]
    public async Task GetPricesAsync_EmptyCursor_ReturnsNullNextCursor()
    {
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create().WithPath("/v5/product/info/prices").UsingPost())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithBody("""{"cursor":"","items":[{"product_id":1,"offer_id":"A","price":{"price":"10.00","old_price":"10.00"}}]}"""));
        var client = CreateClient(server);

        var page = await client.GetPricesAsync(Credentials, cursor: null, limit: 1000, CancellationToken.None);

        Assert.Single(page.Items);
        Assert.Null(page.NextCursor);
        using var requestBody = JsonDocument.Parse(server.LogEntries.Single().RequestMessage!.Body ?? string.Empty);
        Assert.Equal(string.Empty, requestBody.RootElement.GetProperty("cursor").GetString());
    }

    [Fact]
    public async Task GetStocksAsync_ParsesFboFbsAndSkipsUnknownTypes()
    {
        const string responseBody = """
            {
              "cursor": "",
              "items": [
                {
                  "product_id": 300001,
                  "offer_id": "ART-1",
                  "stocks": [
                    { "type": "fbo", "present": 10, "reserved": 2 },
                    { "type": "fbs", "present": 0, "reserved": 0 }
                  ]
                },
                {
                  "product_id": 300002,
                  "offer_id": "ART-2",
                  "stocks": [
                    { "type": "fbs", "present": 7, "reserved": 1 },
                    { "type": "unknown", "present": 99, "reserved": 0 }
                  ]
                }
              ]
            }
            """;
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create().WithPath("/v4/product/info/stocks").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(responseBody));
        var rateLimiter = new RecordingRateLimiter();
        var client = CreateClient(server, rateLimiter: rateLimiter);

        var page = await client.GetStocksAsync(Credentials, cursor: null, limit: 1000, CancellationToken.None);

        Assert.Equal(3, page.Items.Count);
        Assert.Equal(new OzonProductStock(300001, "ART-1", "FBO", 10), page.Items[0]);
        Assert.Equal(new OzonProductStock(300001, "ART-1", "FBS", 0), page.Items[1]);
        Assert.Equal(new OzonProductStock(300002, "ART-2", "FBS", 7), page.Items[2]);
        Assert.Null(page.NextCursor);
        Assert.Equal(responseBody, page.RawJson);
        Assert.Equal([OzonRateLimitedMethod.Stocks], rateLimiter.Calls);
    }

    [Fact]
    public async Task GetPostingsAsync_Fbo_UsesCursorAndTopLevelPostingsResponse()
    {
        const string responseBody = """
            {
              "cursor": "next-cursor",
              "has_next": true,
              "postings": [
                {
                  "posting_number": "P-1",
                  "status": "delivered",
                  "in_process_at": "2026-12-20T10:00:00Z",
                  "shipment_date": "2026-12-20T11:00:00Z",
                  "delivering_date": "2026-12-21T10:00:00Z",
                  "products": [
                    {
                      "product_id": 300001,
                      "offer_id": "ART-1",
                      "sku": 170300001,
                      "name": "Футболка",
                      "quantity": 2,
                      "price": { "amount": "1161.00", "currency": "RUB" }
                    }
                  ]
                }
              ]
            }
            """;
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create()
                .WithPath("/v3/posting/fbo/list")
                .WithHeader("Client-Id", ClientId)
                .WithHeader("Api-Key", ApiKey)
                .UsingPost())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(responseBody));
        var rateLimiter = new RecordingRateLimiter();
        var client = CreateClient(server, rateLimiter: rateLimiter);
        var since = new DateTimeOffset(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);
        var to = new DateTimeOffset(2026, 12, 27, 12, 0, 0, TimeSpan.Zero);

        var page = await client.GetPostingsAsync(
            Credentials,
            OzonPostingType.Fbo,
            since,
            to,
            cursor: "cursor-1",
            limit: 100,
            CancellationToken.None);

        Assert.True(page.HasMore);
        Assert.Equal("next-cursor", page.NextCursor);
        var posting = Assert.Single(page.Items);
        Assert.Equal("P-1", posting.PostingNumber);
        Assert.Equal("delivered", posting.Status);
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero), posting.InProcessAt);
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 11, 0, 0, TimeSpan.Zero), posting.ShipmentDate);
        Assert.Equal(new DateTimeOffset(2026, 12, 21, 10, 0, 0, TimeSpan.Zero), posting.DeliveringDate);
        var item = Assert.Single(posting.Items);
        Assert.Equal(new OzonPostingItem(300001, "ART-1", 170300001, "Футболка", 2, 1161m), item);
        Assert.Equal(responseBody, page.RawJson);
        Assert.Equal([OzonRateLimitedMethod.Postings], rateLimiter.Calls);

        using var requestBody = JsonDocument.Parse(server.LogEntries.Single().RequestMessage!.Body ?? string.Empty);
        var root = requestBody.RootElement;
        Assert.Equal("cursor-1", root.GetProperty("cursor").GetString());
        Assert.Equal("ASC", root.GetProperty("sort_dir").GetString());
        Assert.Equal(100, root.GetProperty("limit").GetInt32());
        Assert.False(root.TryGetProperty("dir", out _));
        Assert.False(root.TryGetProperty("offset", out _));
        Assert.Equal("2026-11-27T12:00:00Z", root.GetProperty("filter").GetProperty("since").GetString());
        Assert.Equal("2026-12-27T12:00:00Z", root.GetProperty("filter").GetProperty("to").GetString());
        Assert.False(root.GetProperty("with").GetProperty("analytics_data").GetBoolean());
        Assert.False(root.GetProperty("with").GetProperty("financial_data").GetBoolean());
    }

    [Fact]
    public async Task GetPostingsAsync_Fbo_ListWithoutHasNext_ReturnsNullCursorAndClampsLimit()
    {
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create().WithPath("/v3/posting/fbo/list").UsingPost())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithBody("""{"cursor":"","has_next":false,"postings":[{"posting_number":"P-1","status":"delivered","in_process_at":"2026-12-20T10:00:00Z","products":[]}]}"""));
        var client = CreateClient(server);

        var page = await client.GetPostingsAsync(
            Credentials,
            OzonPostingType.Fbo,
            DateTimeOffset.UtcNow.AddDays(-1),
            DateTimeOffset.UtcNow,
            cursor: null,
            limit: 1000,
            CancellationToken.None);

        Assert.Single(page.Items);
        Assert.False(page.HasMore);
        Assert.Null(page.NextCursor);
        using var requestBody = JsonDocument.Parse(server.LogEntries.Single().RequestMessage!.Body ?? string.Empty);
        Assert.Equal(100, requestBody.RootElement.GetProperty("limit").GetInt32());
        Assert.Equal(string.Empty, requestBody.RootElement.GetProperty("cursor").GetString());
    }

    [Fact]
    public async Task GetPostingsAsync_Fbs_ParsesTopLevelResponseAndUsesV4Request()
    {
        const string responseBody = """
            {
              "cursor": "next-fbs",
              "has_next": true,
              "postings": [
                {
                  "posting_number": "P-2",
                  "status": "cancelled",
                  "in_process_at": "2026-12-20T10:00:00Z",
                  "products": [
                    {
                      "offer_id": "ART-2",
                      "sku": 170300002,
                      "quantity": 1,
                      "price": { "amount": "500", "currency": "RUB" }
                    }
                  ]
                }
              ]
            }
            """;
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create().WithPath("/v4/posting/fbs/list").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(responseBody));
        var client = CreateClient(server);

        var page = await client.GetPostingsAsync(
            Credentials,
            OzonPostingType.Fbs,
            DateTimeOffset.UtcNow.AddDays(-1),
            DateTimeOffset.UtcNow,
            cursor: "fbs-cursor",
            limit: 50,
            CancellationToken.None);

        Assert.Equal("next-fbs", page.NextCursor);
        Assert.True(page.HasMore);
        var posting = Assert.Single(page.Items);
        Assert.Equal("P-2", posting.PostingNumber);
        Assert.Equal("cancelled", posting.Status);
        var item = Assert.Single(posting.Items);
        Assert.Equal(170300002, item.ProductId);
        Assert.Equal("ART-2", item.OfferId);
        Assert.Equal(170300002, item.Sku);
        Assert.Equal(1, item.Quantity);
        Assert.Equal(500m, item.Price);

        using var requestBody = JsonDocument.Parse(server.LogEntries.Single().RequestMessage!.Body ?? string.Empty);
        Assert.Equal("fbs-cursor", requestBody.RootElement.GetProperty("cursor").GetString());
        Assert.Equal(50, requestBody.RootElement.GetProperty("limit").GetInt32());
        Assert.Equal("ASC", requestBody.RootElement.GetProperty("sort_dir").GetString());
    }

    [Fact]
    public async Task GetAdStatsAsync_UsesPerformanceKeyAndParsesCampaignAndSkuRows()
    {
        const string performanceKey = "performance-secret-key";
        const string campaignsBody = """
            {
              "campaigns": [
                { "campaignId": 901, "name": "Поиск" },
                { "campaignId": 902, "title": "Каталог" }
              ]
            }
            """;
        const string statisticsBody = """
            {
              "rows": [
                {
                  "campaignId": 901,
                  "date": "2026-12-26",
                  "sku": "300001",
                  "views": 1000,
                  "clicks": 50,
                  "expense": "1200.50",
                  "sum": "4500.25",
                  "orders": 3
                },
                {
                  "campaignId": 902,
                  "date": "2026-12-26",
                  "views": 200,
                  "clicks": 10,
                  "moneySpent": 300,
                  "revenue": 900.5,
                  "orders": 1
                }
              ]
            }
            """;
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create()
                .WithPath("/api/client/campaign")
                .WithHeader("Client-Id", ClientId)
                .WithHeader("Api-Key", performanceKey)
                .UsingPost())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(campaignsBody));
        server
            .Given(Request.Create()
                .WithPath("/api/client/statistics")
                .WithHeader("Client-Id", ClientId)
                .WithHeader("Api-Key", performanceKey)
                .UsingPost())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(statisticsBody));
        var rateLimiter = new RecordingRateLimiter();
        var client = CreateClient(server, rateLimiter: rateLimiter);
        var credentials = Credentials with { PerformanceApiKey = performanceKey };

        var page = await client.GetAdStatsAsync(
            credentials,
            new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.FromHours(3)),
            new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.FromHours(3)),
            CancellationToken.None);

        Assert.Equal(2, page.Items.Count);
        var first = page.Items[0];
        Assert.Equal(new DateOnly(2026, 12, 26), first.Date);
        Assert.Equal("901", first.CampaignExternalId);
        Assert.Equal("Поиск", first.CampaignName);
        Assert.Equal("300001", first.ProductExternalId);
        Assert.Equal(1000, first.Impressions);
        Assert.Equal(50, first.Clicks);
        Assert.Equal(1200.5m, first.Spend);
        Assert.Equal(4500.25m, first.AttributedRevenue);
        Assert.Equal(3, first.Orders);
        var second = page.Items[1];
        Assert.Equal("902", second.CampaignExternalId);
        Assert.Equal("Каталог", second.CampaignName);
        Assert.Null(second.ProductExternalId);
        Assert.Equal(300m, second.Spend);
        Assert.Equal(900.5m, second.AttributedRevenue);
        Assert.Equal([OzonRateLimitedMethod.Ads, OzonRateLimitedMethod.Ads], rateLimiter.Calls);
        using var raw = JsonDocument.Parse(page.RawJson);
        Assert.Equal(JsonValueKind.Object, raw.RootElement.GetProperty("campaigns").ValueKind);
        Assert.Equal(2, raw.RootElement.GetProperty("statistics").GetProperty("rows").GetArrayLength());
        Assert.Equal(2, server.LogEntries.Count);
        Assert.All(server.LogEntries, entry =>
        {
            Assert.Equal(performanceKey, entry.RequestMessage!.Headers!["Api-Key"]!.Single());
            Assert.DoesNotContain(ApiKey, entry.RequestMessage.Headers["Api-Key"]!.Single(), StringComparison.Ordinal);
        });

        using var statsRequest = JsonDocument.Parse(
            server.LogEntries.Single(entry => entry.RequestMessage!.Path == "/api/client/statistics")
                .RequestMessage!.Body ?? string.Empty);
        var statsBody = statsRequest.RootElement;
        Assert.Equal([901L, 902L], statsBody.GetProperty("campaignId").EnumerateArray().Select(item => item.GetInt64()));
        Assert.Equal("2026-12-26", statsBody.GetProperty("dateFrom").GetString());
        Assert.Equal("2026-12-26", statsBody.GetProperty("dateTo").GetString());
        Assert.Equal("DATE", statsBody.GetProperty("groupBy").GetString());
    }

    [Fact]
    public async Task GetAdStatsAsync_WithoutPerformanceKey_ReturnsEmptyWithoutRequests()
    {
        using var server = WireMockServer.Start();
        var client = CreateClient(server);

        var page = await client.GetAdStatsAsync(
            new OzonCredentials(ClientId, ApiKey),
            new DateTimeOffset(2026, 12, 25, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 12, 26, 0, 0, 0, TimeSpan.Zero),
            CancellationToken.None);

        Assert.Empty(page.Items);
        Assert.Empty(server.LogEntries);
        using var raw = JsonDocument.Parse(page.RawJson);
        Assert.Equal(JsonValueKind.Object, raw.RootElement.ValueKind);
    }

    [Fact]
    public async Task GetAdStatsAsync_Forbidden_ThrowsOzonApiExceptionWithoutKey()
    {
        const string performanceKey = "performance-secret-key";
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create().WithPath("/api/client/campaign").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(403));
        var client = CreateClient(server);

        var exception = await Assert.ThrowsAsync<OzonApiException>(
            () => client.GetAdStatsAsync(
                Credentials with { PerformanceApiKey = performanceKey },
                new DateTimeOffset(2026, 12, 25, 0, 0, 0, TimeSpan.Zero),
                new DateTimeOffset(2026, 12, 26, 0, 0, 0, TimeSpan.Zero),
                CancellationToken.None));

        Assert.Equal(403, exception.StatusCode);
        Assert.DoesNotContain(performanceKey, exception.Message, StringComparison.Ordinal);
        Assert.Single(server.LogEntries);
    }

    [Fact]
    public async Task GetStocksAsync_TooManyRequestsWithRetryAfter_RetriesAndSucceeds()
    {
        var handler = new SequenceHandler(
            _ =>
            {
                var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
                response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(1));
                return response;
            },
            _ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"cursor":"","items":[]}"""),
            });
        var timeProvider = new RecordingTimeProvider(
            new DateTimeOffset(2026, 12, 28, 0, 0, 0, TimeSpan.Zero));
        var client = CreateClient(handler, options => options.MaxRetries = 1, timeProvider);

        var page = await client.GetStocksAsync(Credentials, cursor: null, limit: 100, CancellationToken.None);

        Assert.Empty(page.Items);
        Assert.Equal(2, handler.RequestCount);
        Assert.Equal([TimeSpan.FromSeconds(1)], timeProvider.Delays);
        Assert.All(handler.ClientIdHeaders, header => Assert.Equal(ClientId, header));
        Assert.All(handler.ApiKeyHeaders, header => Assert.Equal(ApiKey, header));
    }

    [Fact]
    public async Task ValidateCredentialsAsync_NetworkError_RetriesThenThrowsWithoutCredentials()
    {
        var handler = new SequenceHandler(_ => throw new HttpRequestException("connection refused"));
        var client = CreateClient(handler, options => options.MaxRetries = 1);

        var exception = await Assert.ThrowsAsync<OzonApiException>(
            () => client.ValidateCredentialsAsync(Credentials, CancellationToken.None));

        Assert.Null(exception.StatusCode);
        Assert.DoesNotContain(ApiKey, exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(ClientId, exception.Message, StringComparison.Ordinal);
        Assert.Equal(2, handler.RequestCount);
    }

    [Fact]
    public async Task GetProductsAsync_InvalidJson_ThrowsOzonApiException()
    {
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create().WithPath("/v3/product/list").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody("not json"));
        var client = CreateClient(server);

        var exception = await Assert.ThrowsAsync<OzonApiException>(
            () => client.GetProductsAsync(Credentials, null, 10, CancellationToken.None));

        Assert.DoesNotContain(ApiKey, exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(ClientId, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetFunnelAsync_UsesAnalyticsDataEndpointAndParsesDimensions()
    {
        const string responseBody = """
            {
              "result": {
                "data": [
                  {
                    "dimensions": [
                      { "id": "300001", "name": "Футболка" },
                      { "id": "2026-12-20", "name": "" }
                    ],
                    "metrics": [80, 16, 8, 6]
                  }
                ],
                "totals": [80, 16, 8, 6]
              },
              "timestamp": "2026-12-21 00:00:00"
            }
            """;
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create()
                .WithPath("/v1/analytics/data")
                .WithHeader("Client-Id", ClientId)
                .WithHeader("Api-Key", ApiKey)
                .UsingPost())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(responseBody));
        var rateLimiter = new RecordingRateLimiter();
        var client = CreateClient(server, rateLimiter: rateLimiter);

        var page = await client.GetFunnelAsync(
            Credentials,
            new DateOnly(2026, 12, 20),
            new DateOnly(2026, 12, 21),
            CancellationToken.None);

        var item = Assert.Single(page.Items);
        Assert.Equal(new DateOnly(2026, 12, 20), item.Date);
        Assert.Equal("300001", item.ProductExternalId);
        Assert.Equal(80, item.Views);
        Assert.Equal(16, item.AddToCart);
        Assert.Equal(8, item.Orders);
        Assert.Equal(6, item.Buyouts);
        Assert.Equal([OzonRateLimitedMethod.Funnel], rateLimiter.Calls);
        using var body = JsonDocument.Parse(
            server.LogEntries.Single().RequestMessage!.Body ?? string.Empty);
        var root = body.RootElement;
        Assert.Equal("2026-12-20", root.GetProperty("date_from").GetString());
        Assert.Equal("2026-12-21", root.GetProperty("date_to").GetString());
        Assert.Equal(
            ["sku", "day"],
            root.GetProperty("dimension").EnumerateArray().Select(value => value.GetString()));
        Assert.Equal(
            ["hits_view", "hits_tocart", "ordered_units", "delivered_units"],
            root.GetProperty("metrics").EnumerateArray().Select(value => value.GetString()));
        Assert.Equal(1000, root.GetProperty("limit").GetInt64());
        Assert.Equal(0, root.GetProperty("offset").GetInt64());
    }

    [Fact]
    public async Task GetReviewsAsync_UsesV2EndpointWithPublishedFilterAndParsesReviews()
    {
        const string responseBody = """
            {
              "reviews": [
                {
                  "id": "rev-1",
                  "sku": 148591503,
                  "text": "Не лучший товар",
                  "published_at": "2026-12-20T10:00:00Z",
                  "rating": 2
                }
              ],
              "has_next": false,
              "last_id": ""
            }
            """;
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create()
                .WithPath("/v2/review/list")
                .WithHeader("Client-Id", ClientId)
                .WithHeader("Api-Key", ApiKey)
                .UsingPost())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(responseBody));
        var rateLimiter = new RecordingRateLimiter();
        var client = CreateClient(server, rateLimiter: rateLimiter);
        var fromDate = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

        var page = await client.GetReviewsAsync(Credentials, fromDate, CancellationToken.None);

        var item = Assert.Single(page.Items);
        Assert.Equal("rev-1", item.ExternalId);
        Assert.Equal("148591503", item.ProductExternalId);
        Assert.Null(item.VendorCode);
        Assert.Null(item.ProductTitle);
        Assert.Equal(2, item.Rating);
        Assert.Equal("Не лучший товар", item.Text);
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero), item.CreatedAt);
        Assert.Null(item.RespondedAt);
        Assert.Equal(responseBody, page.RawJson);
        Assert.Equal([OzonRateLimitedMethod.Reviews], rateLimiter.Calls);

        using var body = JsonDocument.Parse(server.LogEntries.Single().RequestMessage!.Body ?? string.Empty);
        var root = body.RootElement;
        Assert.Equal(100, root.GetProperty("limit").GetInt32());
        Assert.Equal(string.Empty, root.GetProperty("last_id").GetString());
        Assert.Equal("ASC", root.GetProperty("sort_dir").GetString());
        Assert.Equal(
            "2026-12-01T00:00:00Z",
            root.GetProperty("filters").GetProperty("published_from").GetString());
        Assert.False(root.TryGetProperty("date_from", out _));
    }

    [Fact]
    public async Task GetReviewsAsync_PaginatesWithLastIdUntilHasNextIsFalse()
    {
        var handler = new SequenceHandler(
            _ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"reviews":[{"id":"r-1","sku":1,"text":"a","published_at":"2026-12-20T10:00:00Z","rating":5}],"has_next":true,"last_id":"r-1"}"""),
            },
            _ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"reviews":[{"id":"r-2","sku":2,"text":"b","published_at":"2026-12-21T10:00:00Z","rating":4}],"has_next":false,"last_id":""}"""),
            });
        var client = CreateClient(handler);

        var page = await client.GetReviewsAsync(
            Credentials,
            new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero),
            CancellationToken.None);

        Assert.Equal(2, page.Items.Count);
        Assert.Equal(["r-1", "r-2"], page.Items.Select(item => item.ExternalId));
        Assert.Equal(2, handler.RequestCount);
        using var secondRequest = JsonDocument.Parse(handler.RequestBodies[1]);
        Assert.Equal("r-1", secondRequest.RootElement.GetProperty("last_id").GetString());
    }

    [Fact]
    public async Task GetQuestionsAsync_UsesV1EndpointFilterAndParsesQuestions()
    {
        const string responseBody = """
            {
              "questions": [
                {
                  "id": "q-1",
                  "sku": 646399170,
                  "text": "Подойдёт ли размер?",
                  "published_at": "2026-12-20T10:00:00Z",
                  "answers_count": 1
                }
              ],
              "has_next": false,
              "last_id": ""
            }
            """;
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create()
                .WithPath("/v1/question/list")
                .WithHeader("Client-Id", ClientId)
                .WithHeader("Api-Key", ApiKey)
                .UsingPost())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(responseBody));
        var rateLimiter = new RecordingRateLimiter();
        var client = CreateClient(server, rateLimiter: rateLimiter);

        var page = await client.GetQuestionsAsync(
            Credentials,
            new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero),
            CancellationToken.None);

        var item = Assert.Single(page.Items);
        Assert.Equal("q-1", item.ExternalId);
        Assert.Equal("646399170", item.ProductExternalId);
        Assert.Equal("Подойдёт ли размер?", item.Text);
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero), item.CreatedAt);
        Assert.Null(item.AnsweredAt);
        Assert.Equal(responseBody, page.RawJson);
        Assert.Equal([OzonRateLimitedMethod.Questions], rateLimiter.Calls);

        using var body = JsonDocument.Parse(server.LogEntries.Single().RequestMessage!.Body ?? string.Empty);
        var root = body.RootElement;
        Assert.Equal(100, root.GetProperty("limit").GetInt32());
        Assert.Equal("ASC", root.GetProperty("sort_dir").GetString());
        Assert.Equal(
            "2026-12-01T00:00:00Z",
            root.GetProperty("filter").GetProperty("date_from").GetString());
        Assert.Equal("ALL", root.GetProperty("filter").GetProperty("status").GetString());
    }

    [Fact]
    public async Task GetSearchQueriesAsync_UsesTopEndpointAndParsesSearchQueries()
    {
        const string responseBody = """
            {
              "search_queries": [
                {
                  "query": "куртка женская",
                  "items_views": 140,
                  "client_count": 165,
                  "avg_price": 3786.6
                }
              ],
              "offset": "1",
              "total": "1"
            }
            """;
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create()
                .WithPath("/v1/search-queries/top")
                .WithHeader("Client-Id", ClientId)
                .WithHeader("Api-Key", ApiKey)
                .UsingPost())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(responseBody));
        var rateLimiter = new RecordingRateLimiter();
        var client = CreateClient(server, rateLimiter: rateLimiter);

        var page = await client.GetSearchQueriesAsync(
            Credentials,
            new DateOnly(2026, 12, 20),
            new DateOnly(2026, 12, 21),
            CancellationToken.None);

        var item = Assert.Single(page.Items);
        Assert.Equal(new DateOnly(2026, 12, 21), item.Date);
        Assert.Equal("куртка женская", item.Query);
        Assert.Null(item.ProductExternalId);
        Assert.Equal(140, item.Impressions);
        Assert.Equal(0, item.Clicks);
        Assert.Equal(0, item.Orders);
        Assert.Equal(0m, item.Revenue);
        Assert.Equal([OzonRateLimitedMethod.Search], rateLimiter.Calls);

        using var body = JsonDocument.Parse(server.LogEntries.Single().RequestMessage!.Body ?? string.Empty);
        Assert.Equal("50", body.RootElement.GetProperty("limit").GetString());
        Assert.Equal("0", body.RootElement.GetProperty("offset").GetString());
    }

    [Fact]
    public async Task GetSearchQueriesAsync_OffsetCapReached_AddsIncompleteDataWarning()
    {
        var items = string.Join(
            ',',
            Enumerable.Range(0, 50).Select(index =>
                $$"""{"query":"запрос-{{index}}","items_views":10,"client_count":10,"avg_price":100}"""));
        var responseBody = $$"""{"search_queries":[{{items}}],"offset":"1","total":"10000"}""";
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create().WithPath("/v1/search-queries/top").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(responseBody));
        var client = CreateClient(server);

        var page = await client.GetSearchQueriesAsync(
            Credentials,
            new DateOnly(2026, 12, 20),
            new DateOnly(2026, 12, 21),
            CancellationToken.None);

        Assert.Equal(21, server.LogEntries.Count);
        Assert.Contains(page.Warnings ?? [], warning =>
            warning.Contains("offset 1000", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task GetFinanceOperationsAsync_UsesAccrualByDayAndParsesAccruals()
    {
        const string typesBody = """
            {
              "accrual_types": [
                { "id": 10, "name": "Комиссия", "description": "Комиссия за продажу" }
              ]
            }
            """;
        const string accrualBody = """
            {
              "accruals": [
                {
                  "accrual_id": 98765,
                  "date": "2026-12-20",
                  "unit_number": "P-1",
                  "accrued_category": "POSTING",
                  "total_amount": { "amount": "45.20", "currency": "RUB" },
                  "posting": {
                    "delivery_schema": "FBO",
                    "products": [{ "sku": 300001, "quantity": 1 }]
                  }
                }
              ],
              "last_id": ""
            }
            """;
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create().WithPath("/v1/finance/accrual/types").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(typesBody));
        server
            .Given(Request.Create().WithPath("/v1/finance/accrual/by-day").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(accrualBody));
        var rateLimiter = new RecordingRateLimiter();
        var client = CreateClient(server, rateLimiter: rateLimiter);
        var day = new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);

        var page = await client.GetFinanceOperationsAsync(
            Credentials,
            day,
            day,
            CancellationToken.None);

        var item = Assert.Single(page.Items);
        Assert.Equal("98765", item.ExternalId);
        Assert.Equal(FinanceOperationTypes.Sale, item.OperationType);
        Assert.Equal("P-1", item.OrderNumber);
        Assert.Equal("300001", item.ProductExternalId);
        Assert.Equal(45.2m, item.Amount);
        Assert.Equal([OzonRateLimitedMethod.Finance, OzonRateLimitedMethod.Finance], rateLimiter.Calls);

        var byDay = server.LogEntries.Single(entry => entry.RequestMessage!.Path == "/v1/finance/accrual/by-day");
        using var body = JsonDocument.Parse(byDay.RequestMessage!.Body ?? string.Empty);
        Assert.Equal("2026-12-20", body.RootElement.GetProperty("date").GetString());
        Assert.Equal(string.Empty, body.RootElement.GetProperty("last_id").GetString());
    }

    [Fact]
    public async Task GetFinanceOperationsAsync_MapsItemFeeTypeFromDictionary()
    {
        const string typesBody = """
            {
              "accrual_types": [
                { "id": 7, "name": "Хранение", "description": "Услуга размещения товаров на складе" }
              ]
            }
            """;
        const string accrualBody = """
            {
              "accruals": [
                {
                  "accrual_id": 555,
                  "date": "2026-12-20",
                  "unit_number": "SVC-1",
                  "accrued_category": "ITEM",
                  "total_amount": { "amount": "-12.50", "currency": "RUB" },
                  "item_fees": {
                    "fees": [
                      {
                        "sku": 300002,
                        "quantity": 1,
                        "fees": [{ "type_id": 7, "accrued": { "amount": "-12.50", "currency": "RUB" } }]
                      }
                    ]
                  }
                }
              ],
              "last_id": ""
            }
            """;
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create().WithPath("/v1/finance/accrual/types").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(typesBody));
        server
            .Given(Request.Create().WithPath("/v1/finance/accrual/by-day").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(accrualBody));
        var client = CreateClient(server);
        var day = new DateTimeOffset(2026, 12, 20, 0, 0, 0, TimeSpan.Zero);

        var page = await client.GetFinanceOperationsAsync(Credentials, day, day, CancellationToken.None);

        var item = Assert.Single(page.Items);
        Assert.Equal(FinanceOperationTypes.Storage, item.OperationType);
        Assert.Equal("SVC-1", item.OrderNumber);
        Assert.Equal("300002", item.ProductExternalId);
        Assert.Equal(-12.5m, item.Amount);
        Assert.Equal("Хранение", item.Description);
    }

    [Fact]
    public async Task GetSuppliesAsync_UsesSupplyOrderListAndGet()
    {
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create().WithPath("/v3/supply-order/list").UsingPost())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithBody("""{"order_ids":["101"],"last_id":""}"""));
        server
            .Given(Request.Create().WithPath("/v3/supply-order/get").UsingPost())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithBody("""
                    {
                      "orders": [
                        {
                          "order_id": 101,
                          "order_number": "SUP-1",
                          "created_date": "2026-12-20T10:00:00Z",
                          "state": "READY_TO_SUPPLY",
                          "state_updated_date": "2026-12-20T11:00:00Z",
                          "dropoff_warehouse": { "warehouse_id": 1, "address": "", "name": "Центральный склад" },
                          "timeslot": { "timeslot": { "from": "2026-12-21T09:00:00Z", "to": "2026-12-21T10:00:00Z" } },
                          "supplies": []
                        }
                      ]
                    }
                    """));
        var rateLimiter = new RecordingRateLimiter();
        var client = CreateClient(server, rateLimiter: rateLimiter);

        var page = await client.GetSuppliesAsync(
            Credentials,
            new DateTimeOffset(2026, 12, 20, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 12, 21, 0, 0, 0, TimeSpan.Zero),
            CancellationToken.None);

        var item = Assert.Single(page.Items);
        Assert.Equal("101", item.ExternalId);
        Assert.Equal("SUP-1", item.Number);
        Assert.Equal(SupplyStatuses.Planned, item.Status);
        Assert.Equal("Центральный склад", item.WarehouseName);
        Assert.Equal(new DateTimeOffset(2026, 12, 21, 9, 0, 0, TimeSpan.Zero), item.PlannedAt);
        Assert.Equal([OzonRateLimitedMethod.Supplies, OzonRateLimitedMethod.Supplies], rateLimiter.Calls);

        var listRequest = server.LogEntries.Single(entry => entry.RequestMessage!.Path == "/v3/supply-order/list");
        using var listBody = JsonDocument.Parse(listRequest.RequestMessage!.Body ?? string.Empty);
        Assert.Equal("ORDER_CREATION", listBody.RootElement.GetProperty("sort_by").GetString());
        Assert.Equal("DESC", listBody.RootElement.GetProperty("sort_dir").GetString());
        Assert.Equal(100, listBody.RootElement.GetProperty("limit").GetInt32());
        Assert.Equal(JsonValueKind.Array, listBody.RootElement.GetProperty("filter").GetProperty("states").ValueKind);
    }

    [Fact]
    public async Task GetCompetitorPricesAsync_UsesPriceIndexesFromPricesEndpoint()
    {
        const string responseBody = """
            {
              "cursor": "",
              "items": [
                {
                  "product_id": 300001,
                  "offer_id": "OZ-1",
                  "price": { "price": "1161.00", "old_price": "1290.00", "currency_code": "RUB" },
                  "price_indexes": {
                    "competitor_index_data": {
                      "min_price": 899.9,
                      "min_price_currency": "RUB"
                    }
                  }
                }
              ]
            }
            """;
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create()
                .WithPath("/v5/product/info/prices")
                .WithHeader("Client-Id", ClientId)
                .WithHeader("Api-Key", ApiKey)
                .UsingPost())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(responseBody));
        var rateLimiter = new RecordingRateLimiter();
        var client = CreateClient(server, rateLimiter: rateLimiter);

        var page = await client.GetCompetitorPricesAsync(
            Credentials,
            new DateOnly(2026, 12, 20),
            new DateOnly(2026, 12, 21),
            CancellationToken.None);

        var item = Assert.Single(page.Items);
        Assert.Equal(new DateOnly(2026, 12, 21), item.ObservedDate);
        Assert.Equal("300001", item.ProductExternalId);
        Assert.Equal("OZ-1", item.VendorCode);
        Assert.Equal("Конкуренты Ozon", item.CompetitorName);
        Assert.Equal(1161m, item.OwnPrice);
        Assert.Equal(899.9m, item.CompetitorPrice);
        Assert.Equal([OzonRateLimitedMethod.Competitors], rateLimiter.Calls);

        using var body = JsonDocument.Parse(server.LogEntries.Single().RequestMessage!.Body ?? string.Empty);
        Assert.Equal(1000, body.RootElement.GetProperty("limit").GetInt32());
        Assert.Equal("ALL", body.RootElement.GetProperty("filter").GetProperty("visibility").GetString());
    }

    [Fact]
    public async Task ProviderError_IncludesPathAndProviderMessageWithoutCredentials()
    {
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create().WithPath("/v4/product/info/stocks").UsingPost())
            .RespondWith(Response.Create()
                .WithStatusCode(400)
                .WithHeader("Content-Type", "application/json")
                .WithBody("""{"code":3,"message":"Invalid cursor value"}"""));
        var client = CreateClient(server);

        var exception = await Assert.ThrowsAsync<OzonApiException>(
            () => client.GetStocksAsync(Credentials, cursor: null, limit: 100, CancellationToken.None));

        Assert.Equal(400, exception.StatusCode);
        Assert.Contains("/v4/product/info/stocks", exception.Message, StringComparison.Ordinal);
        Assert.Contains("Invalid cursor value", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(ApiKey, exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(ClientId, exception.Message, StringComparison.Ordinal);
    }

    private static LiveOzonClient CreateClient(
        WireMockServer server,
        Action<OzonOptions>? configure = null,
        IOzonRateLimiter? rateLimiter = null)
    {
        var options = CreateOptions(server.Url!, configure);
        var httpClient = new HttpClient { Timeout = options.RequestTimeout };
        return new LiveOzonClient(
            httpClient,
            rateLimiter ?? new RecordingRateLimiter(),
            Options.Create(options),
            TimeProvider.System,
            NullLogger<LiveOzonClient>.Instance);
    }

    private static LiveOzonClient CreateClient(
        HttpMessageHandler handler,
        Action<OzonOptions>? configure = null,
        TimeProvider? timeProvider = null)
    {
        var options = CreateOptions("http://localhost", configure);
        var httpClient = new HttpClient(handler) { Timeout = options.RequestTimeout };
        return new LiveOzonClient(
            httpClient,
            new RecordingRateLimiter(),
            Options.Create(options),
            timeProvider ?? TimeProvider.System,
            NullLogger<LiveOzonClient>.Instance);
    }

    private static OzonOptions CreateOptions(string baseUrl, Action<OzonOptions>? configure)
    {
        var options = new OzonOptions
        {
            Mode = OzonOptions.LiveMode,
            BaseUrl = baseUrl,
            PerformanceBaseUrl = baseUrl,
            MaxRetries = 2,
            RetryBaseDelay = TimeSpan.FromMilliseconds(10),
            RequestTimeout = TimeSpan.FromSeconds(5),
        };
        configure?.Invoke(options);
        return options;
    }

    private sealed class RecordingRateLimiter : IOzonRateLimiter
    {
        public List<OzonRateLimitedMethod> Calls { get; } = [];

        public Task WaitAsync(OzonRateLimitedMethod method, CancellationToken cancellationToken)
        {
            Calls.Add(method);
            return Task.CompletedTask;
        }
    }

    private sealed class SequenceHandler : HttpMessageHandler
    {
        private readonly Queue<Func<HttpRequestMessage, HttpResponseMessage>> responses;

        public SequenceHandler(params Func<HttpRequestMessage, HttpResponseMessage>[] responses)
        {
            this.responses = new Queue<Func<HttpRequestMessage, HttpResponseMessage>>(responses);
        }

        public int RequestCount { get; private set; }

        public List<string?> ClientIdHeaders { get; } = [];

        public List<string?> ApiKeyHeaders { get; } = [];

        public List<string> RequestBodies { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            RequestCount++;
            RequestBodies.Add(request.Content?.ReadAsStringAsync(CancellationToken.None).GetAwaiter().GetResult() ?? string.Empty);
            ClientIdHeaders.Add(request.Headers.TryGetValues("Client-Id", out var clientIds)
                ? clientIds.Single()
                : null);
            ApiKeyHeaders.Add(request.Headers.TryGetValues("Api-Key", out var apiKeys)
                ? apiKeys.Single()
                : null);
            var factory = responses.Count > 1 ? responses.Dequeue() : responses.Peek();
            return Task.FromResult(factory(request));
        }
    }
}
