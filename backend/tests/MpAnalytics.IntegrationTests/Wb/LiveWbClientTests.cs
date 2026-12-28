using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MpAnalytics.Core.Analytics;
using MpAnalytics.Core.Wb;
using MpAnalytics.Infrastructure.Integrations.Wb;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;

namespace MpAnalytics.IntegrationTests.Wb;

public sealed class LiveWbClientTests
{
    private const string Token = "wb-token-abc";

    [Fact]
    public async Task ValidateTokenAsync_ValidToken_SendsRawTokenHeaderAndReturnsTrue()
    {
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create()
                .WithPath("/ping")
                .WithHeader("Authorization", Token)
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithBody("""{"TS":1798286400,"Status":"OK"}"""));
        var client = CreateClient(server);

        var result = await client.ValidateTokenAsync(Token, CancellationToken.None);

        Assert.True(result);
        var entry = Assert.Single(server.LogEntries);
        Assert.Equal(Token, entry.RequestMessage!.Headers!["Authorization"]!.Single());
    }

    [Fact]
    public async Task ValidateTokenAsync_Unauthorized_ReturnsFalseWithoutRetry()
    {
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create().WithPath("/ping").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(401));
        var client = CreateClient(server);

        var result = await client.ValidateTokenAsync(Token, CancellationToken.None);

        Assert.False(result);
        Assert.Single(server.LogEntries);
    }

    [Fact]
    public async Task ValidateTokenAsync_Forbidden_ReturnsFalse()
    {
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create().WithPath("/ping").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(403));
        var client = CreateClient(server);

        Assert.False(await client.ValidateTokenAsync(Token, CancellationToken.None));
    }

    [Fact]
    public async Task ValidateTokenAsync_ServerError_RetriesThenThrowsSanitizedException()
    {
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create().WithPath("/ping").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(500).WithBody("internal error"));
        var client = CreateClient(server, options => options.MaxRetries = 2);

        var exception = await Assert.ThrowsAsync<WbApiException>(
            () => client.ValidateTokenAsync(Token, CancellationToken.None));

        Assert.Equal(500, exception.StatusCode);
        Assert.DoesNotContain(Token, exception.Message, StringComparison.Ordinal);
        Assert.Equal(3, server.LogEntries.Count);
    }

    [Fact]
    public async Task GetCardsAsync_SendsCursorAndParsesResponse()
    {
        const string responseBody = """
            {
              "cards": [
                {
                  "nmID": 100001,
                  "vendorCode": "TSH-01",
                  "brand": "Vladawa",
                  "subjectName": "Футболки",
                  "sizes": [
                    { "title": "Футболка Oversize", "skus": ["2000000000001", "2000000000002"] }
                  ]
                },
                {
                  "nmID": 100002,
                  "vendorCode": "TSH-02",
                  "brand": "Vladawa",
                  "subjectName": "Футболки",
                  "sizes": [
                    { "title": "Футболка 2", "skus": ["2000000000003"] }
                  ]
                }
              ],
              "cursor": { "updatedAt": "2026-12-26T10:00:00Z", "nmID": 100002, "total": 5 }
            }
            """;
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create()
                .WithPath("/content/v2/get/cards/list")
                .WithHeader("Authorization", Token)
                .UsingPost())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(responseBody));
        var rateLimiter = new RecordingRateLimiter();
        var client = CreateClient(server, rateLimiter: rateLimiter);

        var page = await client.GetCardsAsync(
            Token,
            new WbCardsCursor("2026-12-25T00:00:00Z", 100000),
            limit: 2,
            CancellationToken.None);

        Assert.Equal(2, page.Items.Count);
        var first = page.Items[0];
        Assert.Equal(100001, first.NmId);
        Assert.Equal("TSH-01", first.VendorCode);
        Assert.Equal("Футболка Oversize", first.Title);
        Assert.Equal("Vladawa", first.Brand);
        Assert.Equal("Футболки", first.Category);
        Assert.Equal(["2000000000001", "2000000000002"], first.Barcodes);
        Assert.Equal(new WbCardsCursor("2026-12-26T10:00:00Z", 100002), page.NextCursor);
        Assert.Equal(responseBody, page.RawJson);
        Assert.Equal([WbRateLimitedMethod.Cards], rateLimiter.Calls);

        var entry = Assert.Single(server.LogEntries);
        using var requestBody = JsonDocument.Parse(entry.RequestMessage!.Body ?? string.Empty);
        var settings = requestBody.RootElement.GetProperty("settings");
        var cursor = settings.GetProperty("cursor");
        Assert.Equal(2, cursor.GetProperty("limit").GetInt32());
        Assert.Equal("2026-12-25T00:00:00Z", cursor.GetProperty("updatedAt").GetString());
        Assert.Equal(100000, cursor.GetProperty("nmID").GetInt64());
        Assert.Equal(-1, settings.GetProperty("filter").GetProperty("withPhoto").GetInt32());
    }

    [Fact]
    public async Task GetCardsAsync_PartialPage_ReturnsNullCursor()
    {
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create().WithPath("/content/v2/get/cards/list").UsingPost())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithBody("""{"cards":[{"nmID":1,"vendorCode":"V","sizes":[]}],"cursor":{"updatedAt":"2026-12-26T10:00:00Z","nmID":1,"total":1}}"""));
        var client = CreateClient(server);

        var page = await client.GetCardsAsync(Token, cursor: null, limit: 100, CancellationToken.None);

        Assert.Single(page.Items);
        Assert.Null(page.NextCursor);
        Assert.Null(page.Items[0].Title);
        var request = server.LogEntries.Single().RequestMessage;
        using var requestBody = JsonDocument.Parse(request!.Body ?? string.Empty);
        Assert.False(requestBody.RootElement.GetProperty("settings").GetProperty("cursor").TryGetProperty("updatedAt", out _));
    }

    [Fact]
    public async Task GetPricesAsync_ParsesBothPriceFormatsAndComputesNextOffset()
    {
        const string responseBody = """
            {
              "data": {
                "goods": [
                  {
                    "nmID": 100001,
                    "vendorCode": "TSH-01",
                    "discount": 10,
                    "currencyIsoCode4217": "RUB",
                    "sizes": [
                      { "price": 1290, "discountedPrice": 1161, "skus": ["2000000000001"] }
                    ]
                  },
                  {
                    "nmID": 100002,
                    "vendorCode": "TSH-02",
                    "discount": 15,
                    "currencyIsoCode4217": "RUB",
                    "sizes": [
                      { "price": { "basic": 1490, "product": 1266.5 }, "skus": ["2000000000002"] }
                    ]
                  }
                ],
                "cursor": { "offset": 0, "total": 5 }
              }
            }
            """;
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create()
                .WithPath("/api/v2/list/goods/filter")
                .WithParam("limit", "2")
                .WithParam("offset", "0")
                .WithHeader("Authorization", Token)
                .UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(responseBody));
        var rateLimiter = new RecordingRateLimiter();
        var client = CreateClient(server, rateLimiter: rateLimiter);

        var page = await client.GetPricesAsync(Token, offset: 0, limit: 2, CancellationToken.None);

        Assert.Equal(2, page.Items.Count);
        Assert.Equal(
            new WbPrice(100001, "TSH-01", 1290m, 10m, 1161m, "RUB"),
            page.Items[0]);
        Assert.Equal(
            new WbPrice(100002, "TSH-02", 1490m, 15m, 1266.5m, "RUB"),
            page.Items[1]);
        Assert.Equal(2, page.NextOffset);
        Assert.Equal(responseBody, page.RawJson);
        Assert.Equal([WbRateLimitedMethod.Prices], rateLimiter.Calls);
    }

    [Fact]
    public async Task GetPricesAsync_LastPage_ReturnsNullNextOffset()
    {
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create()
                .WithPath("/api/v2/list/goods/filter")
                .WithParam("limit", "1")
                .WithParam("offset", "0")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithBody("""{"data":{"goods":[{"nmID":1,"vendorCode":"V","discount":0,"sizes":[{"price":100,"discountedPrice":100}]}],"cursor":{"offset":0,"total":1}}}"""));
        var client = CreateClient(server);

        var page = await client.GetPricesAsync(Token, offset: 0, limit: 1, CancellationToken.None);

        Assert.Single(page.Items);
        Assert.Null(page.NextOffset);
        Assert.Equal("RUB", page.Items[0].Currency);
    }

    [Fact]
    public async Task GetStocksAsync_ParsesResponseAndPassesDateFrom()
    {
        const string responseBody = """
            [
              { "nmId": 100001, "supplierArticle": "TSH-01", "barcode": "2000000000001", "warehouseName": "Коледино", "quantity": 42 },
              { "nmId": 100002, "supplierArticle": "TSH-02", "barcode": "2000000000002", "warehouseName": "Казань", "quantity": 0 }
            ]
            """;
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create()
                .WithPath("/api/v1/supplier/stocks")
                .WithParam("dateFrom", "2026-12-20T10:00:00")
                .WithHeader("Authorization", Token)
                .UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(responseBody));
        var rateLimiter = new RecordingRateLimiter();
        var client = CreateClient(server, rateLimiter: rateLimiter);
        var dateFrom = new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);

        var page = await client.GetStocksAsync(Token, dateFrom, CancellationToken.None);

        Assert.Equal(2, page.Items.Count);
        Assert.Equal(new WbStock(100001, "TSH-01", "2000000000001", "Коледино", 42), page.Items[0]);
        Assert.Equal(new WbStock(100002, "TSH-02", "2000000000002", "Казань", 0), page.Items[1]);
        Assert.Equal(responseBody, page.RawJson);
        Assert.Equal([WbRateLimitedMethod.Stocks], rateLimiter.Calls);
    }

    [Fact]
    public async Task GetOrdersAsync_ParsesCancelledOrderAndNumericSrid()
    {
        const string responseBody = """
            [
              {
                "date": "2026-12-20T10:00:00",
                "lastChangeDate": "2026-12-20T10:05:00",
                "supplierArticle": "TSH-01",
                "nmId": 100001,
                "barcode": "2000000000001",
                "totalPrice": 1290,
                "discountPercent": 10,
                "spp": 2,
                "finishedPrice": 1137.78,
                "priceWithDisc": 1161,
                "isCancel": false,
                "orderType": "Курьер",
                "sticker": "STK-1",
                "gNumber": "1234567890",
                "srid": 987654,
                "warehouseName": "Коледино"
              },
              {
                "date": "2026-12-20T11:00:00",
                "lastChangeDate": "2026-12-20T11:30:00",
                "supplierArticle": "TSH-02",
                "nmId": 100002,
                "barcode": "2000000000002",
                "totalPrice": 1490,
                "discountPercent": 15,
                "spp": 0,
                "finishedPrice": 1266.5,
                "priceWithDisc": 1266.5,
                "isCancel": true,
                "cancelDt": "2026-12-20T11:30:00",
                "orderType": "ПВЗ",
                "sticker": "STK-2",
                "gNumber": "1234567891",
                "srid": "srid-2"
              }
            ]
            """;
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create()
                .WithPath("/api/v1/supplier/orders")
                .WithParam("dateFrom", "2026-12-20T10:00:00")
                .WithParam("flag", "0")
                .UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(responseBody));
        var rateLimiter = new RecordingRateLimiter();
        var client = CreateClient(server, rateLimiter: rateLimiter);
        var dateFrom = new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);

        var page = await client.GetOrdersAsync(Token, dateFrom, CancellationToken.None);

        Assert.Equal(2, page.Items.Count);
        var first = page.Items[0];
        Assert.Equal("987654", first.ExternalId);
        Assert.Equal("1234567890", first.OrderNumber);
        Assert.Equal(100001, first.NmId);
        Assert.Equal("TSH-01", first.VendorCode);
        Assert.Equal("2000000000001", first.Barcode);
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero), first.OrderedAt);
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 10, 5, 0, TimeSpan.Zero), first.LastChangeAt);
        Assert.False(first.IsCanceled);
        Assert.Null(first.CanceledAt);
        Assert.Equal(1290m, first.TotalPrice);
        Assert.Equal(10m, first.DiscountPercent);
        Assert.Equal(2m, first.Spp);
        Assert.Equal(1137.78m, first.FinishedPrice);
        Assert.Equal(1161m, first.PriceWithDiscount);
        Assert.Equal("Курьер", first.OrderType);
        Assert.Equal("STK-1", first.Sticker);
        Assert.Equal("Коледино", first.WarehouseName);

        var second = page.Items[1];
        Assert.True(second.IsCanceled);
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 11, 30, 0, TimeSpan.Zero), second.CanceledAt);
        Assert.Equal("srid-2", second.ExternalId);
        Assert.Null(second.WarehouseName);
        Assert.Equal([WbRateLimitedMethod.Orders], rateLimiter.Calls);
        Assert.Equal(responseBody, page.RawJson);
    }

    [Fact]
    public async Task GetSalesAsync_ParsesSalesAndStorno()
    {
        const string responseBody = """
            [
              {
                "saleID": "S123",
                "gNumber": "1234567890",
                "srid": "srid-1",
                "nmId": 100001,
                "supplierArticle": "TSH-01",
                "barcode": "2000000000001",
                "date": "2026-12-21T09:00:00",
                "lastChangeDate": "2026-12-21T09:00:00",
                "totalPrice": 1290,
                "discountPercent": 10,
                "spp": 2,
                "finishedPrice": 1137.78,
                "priceWithDisc": 1161,
                "forPay": 933,
                "isStorno": false,
                "orderType": "Курьер",
                "sticker": "STK-1",
                "warehouseName": "Коледино"
              },
              {
                "saleID": "R123",
                "gNumber": "1234567890",
                "srid": "srid-1",
                "nmId": 100001,
                "supplierArticle": "TSH-01",
                "barcode": "2000000000001",
                "date": "2026-12-23T09:00:00",
                "lastChangeDate": "2026-12-23T09:00:00",
                "totalPrice": -1290,
                "discountPercent": 10,
                "spp": 2,
                "finishedPrice": -1137.78,
                "priceWithDisc": -1161,
                "forPay": -933,
                "isStorno": true,
                "orderType": "Курьер",
                "sticker": "STK-1"
              }
            ]
            """;
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create()
                .WithPath("/api/v1/supplier/sales")
                .WithParam("dateFrom", "2026-12-20T10:00:00")
                .WithParam("flag", "0")
                .UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(responseBody));
        var rateLimiter = new RecordingRateLimiter();
        var client = CreateClient(server, rateLimiter: rateLimiter);
        var dateFrom = new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);

        var page = await client.GetSalesAsync(Token, dateFrom, CancellationToken.None);

        Assert.Equal(2, page.Items.Count);
        var sale = page.Items[0];
        Assert.Equal("S123", sale.ExternalId);
        Assert.Equal("1234567890", sale.OrderNumber);
        Assert.Equal("srid-1", sale.OrderItemExternalId);
        Assert.Equal(100001, sale.NmId);
        Assert.Equal(new DateTimeOffset(2026, 12, 21, 9, 0, 0, TimeSpan.Zero), sale.SoldAt);
        Assert.Equal(933m, sale.ForPay);
        Assert.False(sale.IsStorno);

        var storno = page.Items[1];
        Assert.Equal("R123", storno.ExternalId);
        Assert.True(storno.IsStorno);
        Assert.Equal(-933m, storno.ForPay);
        Assert.Equal(-1137.78m, storno.FinishedPrice);
        Assert.Null(storno.WarehouseName);
        Assert.Equal([WbRateLimitedMethod.Sales], rateLimiter.Calls);
    }

    [Fact]
    public async Task GetAdStatsAsync_ListsCampaignsAndParsesFullStatsPerDate()
    {
        const string campaignsBody = """
            {
              "adverts": [
                {
                  "type": 9,
                  "status": 9,
                  "count": 2,
                  "advert_list": [
                    { "advertId": 501, "changeTime": "2026-12-20T10:00:00Z" },
                    { "advertId": 502, "changeTime": "2026-12-20T10:00:00Z" }
                  ]
                }
              ]
            }
            """;
        const string firstDayBody = """
            [
              {
                "advertId": 501,
                "days": [
                  {
                    "date": "2026-12-25",
                    "apps": [
                      {
                        "appType": 32,
                        "nm": [
                          { "nmId": 100001, "name": "Футболка", "views": 1000, "clicks": 50, "spend": 1200.5, "orders": 3, "sum": 4500.25 },
                          { "nmId": 100002, "name": "Худи", "views": 500, "clicks": 20, "spend": 800, "orders": 1, "sum": 1500 }
                        ]
                      }
                    ]
                  }
                ]
              },
              {
                "advertId": 502,
                "days": [
                  {
                    "date": "2026-12-25",
                    "apps": [
                      {
                        "appType": 32,
                        "nm": [
                          { "nmId": 100001, "views": 300, "clicks": 15, "spend": 400, "orders": 2, "sum": 2200 }
                        ]
                      }
                    ]
                  }
                ]
              }
            ]
            """;
        const string secondDayBody = """
            [
              {
                "advertId": 501,
                "days": [
                  {
                    "date": "2026-12-26",
                    "apps": [
                      {
                        "appType": 32,
                        "nm": [
                          { "nmId": 100003, "views": 250, "clicks": 10, "spend": 300, "orders": 1, "sum": 900 }
                        ]
                      }
                    ]
                  }
                ]
              }
            ]
            """;
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create()
                .WithPath("/adv/v1/promotion/count")
                .WithHeader("Authorization", Token)
                .UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(campaignsBody));
        server
            .Given(Request.Create()
                .WithPath("/adv/v3/fullstats")
                .WithParam("dates", "2026-12-25")
                .WithHeader("Authorization", Token)
                .UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(firstDayBody));
        server
            .Given(Request.Create()
                .WithPath("/adv/v3/fullstats")
                .WithParam("dates", "2026-12-26")
                .WithHeader("Authorization", Token)
                .UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(secondDayBody));
        var rateLimiter = new RecordingRateLimiter();
        var client = CreateClient(server, rateLimiter: rateLimiter);

        var page = await client.GetAdStatsAsync(
            Token,
            new DateTimeOffset(2026, 12, 25, 12, 0, 0, TimeSpan.FromHours(3)),
            new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.FromHours(3)),
            CancellationToken.None);

        Assert.Equal(4, page.Items.Count);
        var first = page.Items[0];
        Assert.Equal(new DateOnly(2026, 12, 25), first.Date);
        Assert.Equal("501", first.CampaignExternalId);
        Assert.Equal("100001", first.ProductExternalId);
        Assert.Equal(1000, first.Impressions);
        Assert.Equal(50, first.Clicks);
        Assert.Equal(1200.5m, first.Spend);
        Assert.Equal(4500.25m, first.AttributedRevenue);
        Assert.Equal(3, first.Orders);
        Assert.Contains(page.Items, item => item.CampaignExternalId == "502" && item.Orders == 2);
        Assert.Contains(page.Items, item => item.Date == new DateOnly(2026, 12, 26) && item.Spend == 300m);
        Assert.Equal([WbRateLimitedMethod.Ads, WbRateLimitedMethod.Ads, WbRateLimitedMethod.Ads], rateLimiter.Calls);
        using var raw = JsonDocument.Parse(page.RawJson);
        Assert.Equal(2, raw.RootElement.GetProperty("fullstats").GetArrayLength());
        Assert.Equal(JsonValueKind.Object, raw.RootElement.GetProperty("campaigns").ValueKind);
        Assert.DoesNotContain(Token, page.RawJson, StringComparison.Ordinal);
        Assert.Equal(3, server.LogEntries.Count);
        var fullStatsRequests = server.LogEntries
            .Where(entry => entry.RequestMessage!.Path == "/adv/v3/fullstats")
            .ToArray();
        Assert.Equal(2, fullStatsRequests.Length);
        Assert.All(fullStatsRequests, entry =>
        {
            var url = entry.RequestMessage!.Url;
            Assert.Contains("advert_ids=501", url, StringComparison.Ordinal);
            Assert.Contains("502", url, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task GetAdStatsAsync_NoCampaigns_SkipsFullStatsRequest()
    {
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create().WithPath("/adv/v1/promotion/count").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody("""{"adverts":[]}"""));
        var rateLimiter = new RecordingRateLimiter();
        var client = CreateClient(server, rateLimiter: rateLimiter);

        var page = await client.GetAdStatsAsync(
            Token,
            new DateTimeOffset(2026, 12, 25, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 12, 26, 0, 0, 0, TimeSpan.Zero),
            CancellationToken.None);

        Assert.Empty(page.Items);
        Assert.Single(server.LogEntries);
        Assert.Equal([WbRateLimitedMethod.Ads], rateLimiter.Calls);
        using var raw = JsonDocument.Parse(page.RawJson);
        Assert.Equal(0, raw.RootElement.GetProperty("fullstats").GetArrayLength());
    }

    [Fact]
    public async Task GetAdStatsAsync_Forbidden_ThrowsWbApiExceptionWithStatus()
    {
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create().WithPath("/adv/v1/promotion/count").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(403));
        var client = CreateClient(server);

        var exception = await Assert.ThrowsAsync<WbApiException>(
            () => client.GetAdStatsAsync(
                Token,
                new DateTimeOffset(2026, 12, 25, 0, 0, 0, TimeSpan.Zero),
                new DateTimeOffset(2026, 12, 26, 0, 0, 0, TimeSpan.Zero),
                CancellationToken.None));

        Assert.Equal(403, exception.StatusCode);
        Assert.DoesNotContain(Token, exception.Message, StringComparison.Ordinal);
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
                Content = new StringContent("[]"),
            });
        var timeProvider = new RecordingTimeProvider(
            new DateTimeOffset(2026, 12, 28, 0, 0, 0, TimeSpan.Zero));
        var client = CreateClient(
            handler,
            options => options.MaxRetries = 1,
            timeProvider);

        var page = await client.GetStocksAsync(Token, DateTimeOffset.UtcNow, CancellationToken.None);

        Assert.Empty(page.Items);
        Assert.Equal(2, handler.RequestCount);
        Assert.Equal([TimeSpan.FromSeconds(1)], timeProvider.Delays);
        Assert.All(handler.AuthorizationHeaders, header => Assert.Equal(Token, header));
    }

    [Fact]
    public async Task ValidateTokenAsync_NetworkError_RetriesThenThrowsWithoutToken()
    {
        var handler = new SequenceHandler(_ => throw new HttpRequestException("connection refused"));
        var client = CreateClient(handler, options => options.MaxRetries = 1);

        var exception = await Assert.ThrowsAsync<WbApiException>(
            () => client.ValidateTokenAsync(Token, CancellationToken.None));

        Assert.Null(exception.StatusCode);
        Assert.DoesNotContain(Token, exception.Message, StringComparison.Ordinal);
        Assert.Equal(2, handler.RequestCount);
    }

    [Fact]
    public async Task GetStocksAsync_InvalidJson_ThrowsWbApiException()
    {
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create().WithPath("/api/v1/supplier/stocks").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody("not json"));
        var client = CreateClient(server);

        var exception = await Assert.ThrowsAsync<WbApiException>(
            () => client.GetStocksAsync(Token, DateTimeOffset.UtcNow, CancellationToken.None));

        Assert.DoesNotContain(Token, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetFunnelAsync_SendsDateRangeParsesItemsAndRecordsRateLimit()
    {
        const string responseBody = """
            {
              "items": [
                {
                  "date": "2026-12-20",
                  "productExternalId": "100001",
                  "vendorCode": "WB-1",
                  "category": "Футболки",
                  "views": 100,
                  "addToCart": 20,
                  "orders": 10,
                  "buyouts": 8
                }
              ]
            }
            """;
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create()
                .WithPath("/api/v1/analytics/funnel")
                .WithParam("dateFrom", "2026-12-20")
                .WithParam("dateTo", "2026-12-21")
                .WithHeader("Authorization", Token)
                .UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(responseBody));
        var rateLimiter = new RecordingRateLimiter();
        var client = CreateClient(server, rateLimiter: rateLimiter);

        var page = await client.GetFunnelAsync(
            Token,
            new DateOnly(2026, 12, 20),
            new DateOnly(2026, 12, 21),
            CancellationToken.None);

        var item = Assert.Single(page.Items);
        Assert.Equal(new DateOnly(2026, 12, 20), item.Date);
        Assert.Equal("100001", item.ProductExternalId);
        Assert.Equal("WB-1", item.VendorCode);
        Assert.Equal("Футболки", item.Category);
        Assert.Equal(100, item.Views);
        Assert.Equal(20, item.AddToCart);
        Assert.Equal(10, item.Orders);
        Assert.Equal(8, item.Buyouts);
        Assert.Equal(responseBody, page.RawJson);
        Assert.Equal([WbRateLimitedMethod.Funnel], rateLimiter.Calls);
    }

    [Fact]
    public async Task GetFinanceOperationsAsync_ParsesSnakeCaseTypesAndSkipsInvalidRows()
    {
        const string responseBody = """
            {
              "items": [
                {
                  "external_id": "op-1",
                  "operation_date": "2026-12-20T10:00:00Z",
                  "operation_type": "commission",
                  "order_number": "ORD-1",
                  "product_external_id": "100001",
                  "vendor_code": "WB-1",
                  "amount": "150.50",
                  "description": "Комиссия"
                },
                {
                  "operation_date": "2026-12-20T11:00:00Z",
                  "operation_type": "sale",
                  "amount": 100
                }
              ]
            }
            """;
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create()
                .WithPath("/api/v1/analytics/finance")
                .WithHeader("Authorization", Token)
                .UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(responseBody));
        var rateLimiter = new RecordingRateLimiter();
        var client = CreateClient(server, rateLimiter: rateLimiter);

        var page = await client.GetFinanceOperationsAsync(
            Token,
            new DateTimeOffset(2026, 12, 20, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 12, 21, 0, 0, 0, TimeSpan.Zero),
            CancellationToken.None);

        var item = Assert.Single(page.Items);
        Assert.Equal("op-1", item.ExternalId);
        Assert.Equal(FinanceOperationTypes.Commission, item.OperationType);
        Assert.Equal("ORD-1", item.OrderNumber);
        Assert.Equal("100001", item.ProductExternalId);
        Assert.Equal(150.50m, item.Amount);
        Assert.Equal("Комиссия", item.Description);
        Assert.Equal([WbRateLimitedMethod.Finance], rateLimiter.Calls);
    }

    private static LiveWbClient CreateClient(
        WireMockServer server,
        Action<WbOptions>? configure = null,
        IWbRateLimiter? rateLimiter = null)
    {
        var options = CreateOptions(server.Url!, configure);
        var httpClient = new HttpClient { Timeout = options.RequestTimeout };
        return new LiveWbClient(
            httpClient,
            rateLimiter ?? new RecordingRateLimiter(),
            Options.Create(options),
            TimeProvider.System,
            NullLogger<LiveWbClient>.Instance);
    }

    private static LiveWbClient CreateClient(
        HttpMessageHandler handler,
        Action<WbOptions>? configure = null,
        TimeProvider? timeProvider = null)
    {
        var options = CreateOptions("http://localhost", configure);
        var httpClient = new HttpClient(handler) { Timeout = options.RequestTimeout };
        return new LiveWbClient(
            httpClient,
            new RecordingRateLimiter(),
            Options.Create(options),
            timeProvider ?? TimeProvider.System,
            NullLogger<LiveWbClient>.Instance);
    }

    private static WbOptions CreateOptions(string baseUrl, Action<WbOptions>? configure)
    {
        var options = new WbOptions
        {
            Mode = WbOptions.LiveMode,
            ContentBaseUrl = baseUrl,
            PricesBaseUrl = baseUrl,
            StatisticsBaseUrl = baseUrl,
            CommonBaseUrl = baseUrl,
            AdvertBaseUrl = baseUrl,
            MaxRetries = 2,
            RetryBaseDelay = TimeSpan.FromMilliseconds(10),
            RequestTimeout = TimeSpan.FromSeconds(5),
        };
        configure?.Invoke(options);
        return options;
    }

    private sealed class RecordingRateLimiter : IWbRateLimiter
    {
        public List<WbRateLimitedMethod> Calls { get; } = [];

        public Task WaitAsync(WbRateLimitedMethod method, CancellationToken cancellationToken)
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

        public List<string?> AuthorizationHeaders { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            RequestCount++;
            AuthorizationHeaders.Add(request.Headers.Authorization?.ToString());
            var factory = responses.Count > 1 ? responses.Dequeue() : responses.Peek();
            return Task.FromResult(factory(request));
        }
    }
}
