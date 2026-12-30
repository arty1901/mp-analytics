using System.Net;
using System.Net.Http.Headers;
using System.Text;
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
    public async Task GetPricesAsync_LiveListGoodsShape_ParsesItems()
    {
        const string responseBody = """
            {
              "data": {
                "listGoods": [
                  {
                    "nmID": 2279525877,
                    "vendorCode": "77330228",
                    "discount": 90,
                    "currencyIsoCode4217": "RUB",
                    "sizes": [
                      { "price": 16000, "discountedPrice": 1600, "sizeID": 4059423092 }
                    ]
                  }
                ]
              },
              "error": false,
              "errorText": ""
            }
            """;
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create()
                .WithPath("/api/v2/list/goods/filter")
                .WithParam("limit", "1000")
                .WithParam("offset", "0")
                .UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(responseBody));
        var client = CreateClient(server);

        var page = await client.GetPricesAsync(Token, offset: 0, limit: 1000, CancellationToken.None);

        var item = Assert.Single(page.Items);
        Assert.Equal(new WbPrice(2279525877, "77330228", 16000m, 90m, 1600m, "RUB"), item);
        Assert.Null(page.NextOffset);
    }

    [Fact]
    public async Task GetStocksAsync_UsesAnalyticsStocksReportAndParsesItems()
    {
        const string responseBody = """
            {
              "data": {
                "items": [
                  { "nmId": 100001, "chrtId": 1, "warehouseId": 507, "warehouseName": "Коледино", "regionName": "Центральный", "quantity": 42, "inWayToClient": 3, "inWayFromClient": 1 },
                  { "nmId": 100002, "chrtId": 2, "warehouseId": 508, "warehouseName": "Казань", "regionName": "Поволжье", "quantity": 0, "inWayToClient": 0, "inWayFromClient": 0 }
                ]
              }
            }
            """;
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create()
                .WithPath("/api/analytics/v1/stocks-report/wb-warehouses")
                .WithHeader("Authorization", Token)
                .UsingPost())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(responseBody));
        var rateLimiter = new RecordingRateLimiter();
        var client = CreateClient(server, rateLimiter: rateLimiter);

        var page = await client.GetStocksAsync(
            Token,
            new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero),
            CancellationToken.None);

        Assert.Equal(2, page.Items.Count);
        Assert.Equal(new WbStock(100001, null, null, "Коледино", 42), page.Items[0]);
        Assert.Equal(new WbStock(100002, null, null, "Казань", 0), page.Items[1]);
        Assert.Equal(responseBody, page.RawJson);
        Assert.Equal([WbRateLimitedMethod.Stocks], rateLimiter.Calls);

        using var body = JsonDocument.Parse(server.LogEntries.Single().RequestMessage!.Body ?? string.Empty);
        Assert.Equal(250000, body.RootElement.GetProperty("limit").GetInt32());
        Assert.Equal(0, body.RootElement.GetProperty("offset").GetInt32());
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
    public async Task GetOrdersAsync_EightyThousandRows_ContinuesFromLastChangeDate()
    {
        var firstPage = new StringBuilder();
        firstPage.Append('[');
        for (var i = 0; i < 80_000; i++)
        {
            if (i > 0)
            {
                firstPage.Append(',');
            }

            firstPage.Append(
                    "{\"date\":\"2026-12-20T10:00:00\",\"lastChangeDate\":\"2026-12-20T10:05:00\",\"srid\":\"SRID-")
                .Append(i)
                .Append("\",\"gNumber\":\"G-")
                .Append(i)
                .Append("\",\"nmId\":100001}");
        }

        firstPage.Append(']');
        const string secondPage = """
            [
              {
                "date": "2026-12-20T11:00:00",
                "lastChangeDate": "2026-12-20T11:05:00",
                "srid": "SRID-LAST",
                "gNumber": "G-LAST",
                "nmId": 100001
              }
            ]
            """;
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create()
                .WithPath("/api/v1/supplier/orders")
                .WithParam("dateFrom", "2026-12-20T10:00:00")
                .UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(firstPage.ToString()));
        server
            .Given(Request.Create()
                .WithPath("/api/v1/supplier/orders")
                .WithParam("dateFrom", "2026-12-20T10:05:00")
                .UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(secondPage));
        var client = CreateClient(server);

        var page = await client.GetOrdersAsync(
            Token,
            new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero),
            CancellationToken.None);

        Assert.Equal(80_001, page.Items.Count);
        Assert.Equal("SRID-LAST", page.Items[^1].ExternalId);
        Assert.Null(page.Warnings);
        Assert.Equal(2, server.LogEntries.Count);
        Assert.Contains(
            "dateFrom=2026-12-20T10%3A05%3A00",
            server.LogEntries[1].RequestMessage!.Url,
            StringComparison.Ordinal);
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
    public async Task GetAdStatsAsync_ListsCampaignsAndUsesCurrentFullStatsQuery()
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
        const string fullStatsBody = """
            [
              {
                "advertId": 501,
                "days": [
                  {
                    "date": "2026-12-25",
                    "apps": [
                      {
                        "appType": 32,
                        "nms": [
                          { "nmId": 100001, "name": "Футболка", "views": 1000, "clicks": 50, "sum": 1200.5, "orders": 3, "sum_price": 4500.25 }
                        ]
                      }
                    ]
                  },
                  {
                    "date": "2026-12-26",
                    "apps": [
                      {
                        "appType": 32,
                        "nms": [
                          { "nmId": 100003, "views": 250, "clicks": 10, "sum": 300, "orders": 1, "sum_price": 900 }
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
                        "nms": [
                          { "nmId": 100001, "views": 300, "clicks": 15, "sum": 400, "orders": 2, "sum_price": 2200 }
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
                .WithParam("ids", "501,502")
                .WithParam("beginDate", "2026-12-25")
                .WithParam("endDate", "2026-12-26")
                .WithHeader("Authorization", Token)
                .UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(fullStatsBody));
        var rateLimiter = new RecordingRateLimiter();
        var client = CreateClient(server, rateLimiter: rateLimiter);

        var page = await client.GetAdStatsAsync(
            Token,
            new DateTimeOffset(2026, 12, 25, 12, 0, 0, TimeSpan.FromHours(3)),
            new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.FromHours(3)),
            CancellationToken.None);

        Assert.Equal(3, page.Items.Count);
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
        Assert.Equal([WbRateLimitedMethod.Ads, WbRateLimitedMethod.Ads], rateLimiter.Calls);
        Assert.Equal(2, server.LogEntries.Count);
        using var raw = JsonDocument.Parse(page.RawJson);
        Assert.Single(raw.RootElement.GetProperty("fullstats").EnumerateArray());
    }

    [Fact]
    public async Task GetAdStatsAsync_MoreThan50Campaigns_SplitsFullStatsRequests()
    {
        var adverts = string.Join(",", Enumerable.Range(1, 51)
            .Select(id => $$"""{"advertId":{{id}},"changeTime":"2026-12-20T10:00:00Z"}"""));
        var campaignsBody = $$"""{"adverts":[{"type":9,"status":9,"count":51,"advert_list":[{{adverts}}]}]}""";
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create().WithPath("/adv/v1/promotion/count").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(campaignsBody));
        server
            .Given(Request.Create().WithPath("/adv/v3/fullstats").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody("[]"));
        var rateLimiter = new RecordingRateLimiter();
        var client = CreateClient(server, rateLimiter: rateLimiter);

        await client.GetAdStatsAsync(
            Token,
            new DateTimeOffset(2026, 12, 25, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 12, 26, 0, 0, 0, TimeSpan.Zero),
            CancellationToken.None);

        var fullStatsRequests = server.LogEntries
            .Where(entry => entry.RequestMessage!.Path == "/adv/v3/fullstats")
            .ToArray();
        Assert.Equal(2, fullStatsRequests.Length);
        var firstIds = System.Web.HttpUtility.ParseQueryString(new Uri(fullStatsRequests[0].RequestMessage!.Url).Query)["ids"]!
            .Split(',');
        var secondIds = System.Web.HttpUtility.ParseQueryString(new Uri(fullStatsRequests[1].RequestMessage!.Url).Query)["ids"]!
            .Split(',');
        Assert.Equal(50, firstIds.Length);
        Assert.Single(secondIds);
        Assert.Equal([WbRateLimitedMethod.Ads, WbRateLimitedMethod.Ads, WbRateLimitedMethod.Ads], rateLimiter.Calls);
    }

    [Fact]
    public async Task GetAdStatsAsync_FiltersUnsupportedStatusesAndOldCompletedCampaigns()
    {
        const string campaignsBody = """
            {
              "adverts": [
                {
                  "type": 9,
                  "status": 9,
                  "advert_list": [
                    { "advertId": 501, "changeTime": "2026-12-20T10:00:00Z" }
                  ]
                },
                {
                  "type": 9,
                  "status": 11,
                  "advert_list": [
                    { "advertId": 502, "changeTime": "2026-12-20T10:00:00Z" }
                  ]
                },
                {
                  "type": 9,
                  "status": 7,
                  "advert_list": [
                    { "advertId": 503, "changeTime": "2026-12-25T10:00:00Z" },
                    { "advertId": 504, "changeTime": "2026-11-01T10:00:00Z" },
                    { "advertId": 505 }
                  ]
                },
                {
                  "type": 9,
                  "status": 4,
                  "advert_list": [
                    { "advertId": 506, "changeTime": "2026-12-20T10:00:00Z" }
                  ]
                },
                {
                  "type": 9,
                  "status": 8,
                  "advert_list": [
                    { "advertId": 507, "changeTime": "2026-12-20T10:00:00Z" }
                  ]
                },
                {
                  "type": 9,
                  "status": -1,
                  "advert_list": [
                    { "advertId": 508, "changeTime": "2026-12-20T10:00:00Z" }
                  ]
                }
              ]
            }
            """;
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create().WithPath("/adv/v1/promotion/count").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(campaignsBody));
        server
            .Given(Request.Create()
                .WithPath("/adv/v3/fullstats")
                .WithParam("ids", "501,502,503,505")
                .UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody("[]"));
        var client = CreateClient(server);

        await client.GetAdStatsAsync(
            Token,
            new DateTimeOffset(2026, 12, 25, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 12, 26, 0, 0, 0, TimeSpan.Zero),
            CancellationToken.None);

        var fullStatsRequest = Assert.Single(
            server.LogEntries,
            entry => entry.RequestMessage!.Path == "/adv/v3/fullstats");
        var query = System.Web.HttpUtility.ParseQueryString(new Uri(fullStatsRequest.RequestMessage!.Url).Query);
        Assert.Equal("501,502,503,505", query["ids"]);
    }

    [Fact]
    public async Task GetAdStatsAsync_NullFullStatsResponse_ReturnsEmpty()
    {
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create().WithPath("/adv/v1/promotion/count").UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithBody("""{"adverts":[{"advert_list":[{"advertId":501}]}]}"""));
        server
            .Given(Request.Create().WithPath("/adv/v3/fullstats").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody("null"));
        var client = CreateClient(server);

        var page = await client.GetAdStatsAsync(
            Token,
            new DateTimeOffset(2026, 12, 25, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 12, 26, 0, 0, 0, TimeSpan.Zero),
            CancellationToken.None);

        Assert.Empty(page.Items);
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
                Content = new StringContent("""{"data":{"items":[]}}"""),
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
    public async Task GetAdStatsAsync_RateLimitRetryHeader_RetriesAfterHeaderDelay()
    {
        var handler = new SequenceHandler(
            _ =>
            {
                var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
                response.Headers.TryAddWithoutValidation("X-Ratelimit-Retry", "2");
                return response;
            },
            _ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"adverts":[]}"""),
            });
        var timeProvider = new RecordingTimeProvider(
            new DateTimeOffset(2026, 12, 28, 0, 0, 0, TimeSpan.Zero));
        var client = CreateClient(handler, options => options.MaxRetries = 1, timeProvider);

        var page = await client.GetAdStatsAsync(
            Token,
            new DateTimeOffset(2026, 12, 25, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 12, 26, 0, 0, 0, TimeSpan.Zero),
            CancellationToken.None);

        Assert.Empty(page.Items);
        Assert.Equal(2, handler.RequestCount);
        Assert.Equal([TimeSpan.FromSeconds(2)], timeProvider.Delays);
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
            .Given(Request.Create().WithPath("/api/analytics/v1/stocks-report/wb-warehouses").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody("not json"));
        var client = CreateClient(server);

        var exception = await Assert.ThrowsAsync<WbApiException>(
            () => client.GetStocksAsync(Token, DateTimeOffset.UtcNow, CancellationToken.None));

        Assert.DoesNotContain(Token, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetFunnelAsync_UsesSalesFunnelHistoryAndParsesItems()
    {
        const string productsBody = """
            {
              "data": {
                "products": [
                  { "product": { "nmId": 100001 }, "statistic": { "selected": {} } }
                ],
                "currency": "RUB"
              }
            }
            """;
        const string historyBody = """
            [
              {
                "product": {
                  "nmId": 100001,
                  "title": "Футболка",
                  "vendorCode": "WB-1",
                  "brandName": "Vladawa",
                  "subjectId": 1,
                  "subjectName": "Футболки"
                },
                "history": [
                  {
                    "date": "2026-12-20",
                    "openCount": 100,
                    "cartCount": 20,
                    "orderCount": 10,
                    "orderSum": 1000,
                    "buyoutCount": 8,
                    "buyoutSum": 800,
                    "buyoutPercent": 80,
                    "addToCartConversion": 20,
                    "cartToOrderConversion": 50,
                    "addToWishlistCount": 0
                  }
                ],
                "currency": "RUB"
              }
            ]
            """;
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create()
                .WithPath("/api/analytics/v3/sales-funnel/products")
                .WithHeader("Authorization", Token)
                .UsingPost())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(productsBody));
        server
            .Given(Request.Create()
                .WithPath("/api/analytics/v3/sales-funnel/products/history")
                .WithHeader("Authorization", Token)
                .UsingPost())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(historyBody));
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
        Assert.Equal([WbRateLimitedMethod.Funnel, WbRateLimitedMethod.Funnel], rateLimiter.Calls);

        var productsEntry = server.LogEntries.Single(entry =>
            entry.RequestMessage!.Path == "/api/analytics/v3/sales-funnel/products");
        using var productsRequest = JsonDocument.Parse(productsEntry.RequestMessage!.Body ?? string.Empty);
        Assert.Equal("2026-12-20", productsRequest.RootElement.GetProperty("selectedPeriod").GetProperty("start").GetString());
        Assert.Equal("2026-12-21", productsRequest.RootElement.GetProperty("selectedPeriod").GetProperty("end").GetString());

        var historyEntry = server.LogEntries.Single(entry =>
            entry.RequestMessage!.Path == "/api/analytics/v3/sales-funnel/products/history");
        using var historyRequest = JsonDocument.Parse(historyEntry.RequestMessage!.Body ?? string.Empty);
        Assert.Equal([100001L], historyRequest.RootElement.GetProperty("nmIds").EnumerateArray().Select(value => value.GetInt64()));
        Assert.Equal("day", historyRequest.RootElement.GetProperty("aggregationLevel").GetString());
    }

    [Fact]
    public async Task GetFunnelAsync_BackfillRange_ClampsHistoryToLastWeek()
    {
        const string productsBody = """
            {
              "data": {
                "products": [
                  { "product": { "nmId": 100001 }, "statistic": { "selected": {} } }
                ]
              }
            }
            """;
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create()
                .WithPath("/api/analytics/v3/sales-funnel/products")
                .UsingPost())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(productsBody));
        server
            .Given(Request.Create()
                .WithPath("/api/analytics/v3/sales-funnel/products/history")
                .UsingPost())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody("[]"));
        var client = CreateClient(server);

        await client.GetFunnelAsync(
            Token,
            new DateOnly(2026, 12, 1),
            new DateOnly(2026, 12, 28),
            CancellationToken.None);

        var productsEntry = Assert.Single(
            server.LogEntries,
            entry => entry.RequestMessage!.Path == "/api/analytics/v3/sales-funnel/products");
        using var productsRequest = JsonDocument.Parse(productsEntry.RequestMessage!.Body ?? string.Empty);
        Assert.Equal(
            "2026-12-01",
            productsRequest.RootElement.GetProperty("selectedPeriod").GetProperty("start").GetString());

        var historyEntry = Assert.Single(
            server.LogEntries,
            entry => entry.RequestMessage!.Path == "/api/analytics/v3/sales-funnel/products/history");
        using var historyRequest = JsonDocument.Parse(historyEntry.RequestMessage!.Body ?? string.Empty);
        Assert.Equal(
            "2026-12-22",
            historyRequest.RootElement.GetProperty("selectedPeriod").GetProperty("start").GetString());
        Assert.Equal(
            "2026-12-28",
            historyRequest.RootElement.GetProperty("selectedPeriod").GetProperty("end").GetString());
    }

    [Fact]
    public async Task GetReviewsAsync_UsesFeedbacksApiAndParsesAnsweredAndUnanswered()
    {
        const string responseBody = """
            {
              "data": {
                "feedbacks": [
                  {
                    "id": "fb-1",
                    "text": "Отличная футболка",
                    "productValuation": 5,
                    "createdDate": "2026-12-20T10:00:00+03:00",
                    "answer": { "text": "Спасибо" },
                    "productDetails": { "nmId": 100001, "supplierArticle": "WB-1", "productName": "Футболка" }
                  }
                ]
              },
              "error": false
            }
            """;
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create()
                .WithPath("/api/v1/feedbacks")
                .WithHeader("Authorization", Token)
                .UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(responseBody));
        var rateLimiter = new RecordingRateLimiter();
        var client = CreateClient(server, rateLimiter: rateLimiter);

        var page = await client.GetReviewsAsync(
            Token,
            new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero),
            CancellationToken.None);

        var item = Assert.Single(page.Items);
        Assert.Equal("fb-1", item.ExternalId);
        Assert.Equal("100001", item.ProductExternalId);
        Assert.Equal("WB-1", item.VendorCode);
        Assert.Equal("Футболка", item.ProductTitle);
        Assert.Equal(5, item.Rating);
        Assert.Equal("Отличная футболка", item.Text);
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 7, 0, 0, TimeSpan.Zero), item.CreatedAt);
        Assert.Equal([WbRateLimitedMethod.Reviews, WbRateLimitedMethod.Reviews], rateLimiter.Calls);
        Assert.Equal(2, server.LogEntries.Count);
        Assert.All(server.LogEntries, entry =>
        {
            Assert.Contains("take=5000", entry.RequestMessage!.Url, StringComparison.Ordinal);
            Assert.Contains("skip=0", entry.RequestMessage.Url, StringComparison.Ordinal);
            Assert.Contains("order=dateDesc", entry.RequestMessage.Url, StringComparison.Ordinal);
        });
        Assert.Contains(server.LogEntries, entry => entry.RequestMessage!.Url.Contains("isAnswered=false", StringComparison.Ordinal));
        Assert.Contains(server.LogEntries, entry => entry.RequestMessage!.Url.Contains("isAnswered=true", StringComparison.Ordinal));
    }

    [Fact]
    public async Task GetQuestionsAsync_UsesFeedbacksApiAndParsesAnswers()
    {
        const string responseBody = """
            {
              "data": {
                "questions": [
                  {
                    "id": "q-1",
                    "text": "Подойдёт ли размер?",
                    "createdDate": "2026-12-20T10:00:00Z",
                    "answer": { "text": "Да", "createDate": "2026-12-21T10:00:00Z" },
                    "productDetails": { "nmId": 100001, "supplierArticle": "WB-1", "productName": "Футболка" }
                  }
                ]
              },
              "error": false
            }
            """;
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create()
                .WithPath("/api/v1/questions")
                .WithHeader("Authorization", Token)
                .UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(responseBody));
        var rateLimiter = new RecordingRateLimiter();
        var client = CreateClient(server, rateLimiter: rateLimiter);

        var page = await client.GetQuestionsAsync(
            Token,
            new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero),
            CancellationToken.None);

        var item = Assert.Single(page.Items);
        Assert.Equal("q-1", item.ExternalId);
        Assert.Equal("100001", item.ProductExternalId);
        Assert.Equal("WB-1", item.VendorCode);
        Assert.Equal("Футболка", item.ProductTitle);
        Assert.Equal("Подойдёт ли размер?", item.Text);
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero), item.CreatedAt);
        Assert.Equal(new DateTimeOffset(2026, 12, 21, 10, 0, 0, TimeSpan.Zero), item.AnsweredAt);
        Assert.Equal([WbRateLimitedMethod.Questions, WbRateLimitedMethod.Questions], rateLimiter.Calls);
        Assert.Equal(2, server.LogEntries.Count);
        Assert.All(server.LogEntries, entry =>
        {
            Assert.Contains("take=10000", entry.RequestMessage!.Url, StringComparison.Ordinal);
            Assert.Contains("skip=0", entry.RequestMessage.Url, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task GetSearchQueriesAsync_UsesSearchReportProductSearchTexts()
    {
        const string productsBody = """
            { "data": { "products": [ { "product": { "nmId": 100001 }, "statistic": { "selected": {} } } ], "currency": "RUB" } }
            """;
        const string textsBody = """
            {
              "data": {
                "items": [
                  {
                    "text": "футболка",
                    "nmId": 100001,
                    "subjectName": "Футболки",
                    "vendorCode": "WB-1",
                    "avgPosition": { "current": 12 },
                    "frequency": { "current": 500 },
                    "openCard": { "current": 80 },
                    "orders": { "current": 10 }
                  }
                ],
                "currency": "RUB"
              }
            }
            """;
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create()
                .WithPath("/api/analytics/v3/sales-funnel/products")
                .UsingPost())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(productsBody));
        server
            .Given(Request.Create()
                .WithPath("/api/v2/search-report/product/search-texts")
                .UsingPost())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(textsBody));
        var rateLimiter = new RecordingRateLimiter();
        var client = CreateClient(server, rateLimiter: rateLimiter);

        var page = await client.GetSearchQueriesAsync(
            Token,
            new DateOnly(2026, 12, 20),
            new DateOnly(2026, 12, 21),
            CancellationToken.None);

        var item = Assert.Single(page.Items);
        Assert.Equal(new DateOnly(2026, 12, 21), item.Date);
        Assert.Equal("футболка", item.Query);
        Assert.Equal("100001", item.ProductExternalId);
        Assert.Equal("WB-1", item.VendorCode);
        Assert.Equal("Футболки", item.Category);
        Assert.Equal(12, item.Position);
        Assert.Equal(500, item.Impressions);
        Assert.Equal(80, item.Clicks);
        Assert.Equal(10, item.Orders);
        Assert.Equal(0m, item.Revenue);
        Assert.Equal([WbRateLimitedMethod.Search, WbRateLimitedMethod.Search], rateLimiter.Calls);

        var textsEntry = server.LogEntries.Single(entry =>
            entry.RequestMessage!.Path == "/api/v2/search-report/product/search-texts");
        using var request = JsonDocument.Parse(textsEntry.RequestMessage!.Body ?? string.Empty);
        Assert.Equal([100001L], request.RootElement.GetProperty("nmIds").EnumerateArray().Select(value => value.GetInt64()));
        Assert.Equal("2026-12-20", request.RootElement.GetProperty("currentPeriod").GetProperty("start").GetString());
        Assert.Equal("2026-12-21", request.RootElement.GetProperty("currentPeriod").GetProperty("end").GetString());
        Assert.Equal(30, request.RootElement.GetProperty("limit").GetInt32());
    }

    [Fact]
    public async Task GetFinanceOperationsAsync_UsesDetailedSalesReportsAndParsesRows()
    {
        const string responseBody = """
            [
              {
                "reportId": 307,
                "rrdId": 1,
                "dateFrom": "2026-12-01",
                "dateTo": "2026-12-20",
                "createDate": "2026-12-21",
                "currency": "RUB",
                "reportType": 1,
                "nmId": 100001,
                "vendorCode": "WB-1",
                "title": "Футболка",
                "subjectName": "Футболки",
                "brandName": "Vladawa",
                "docTypeName": "Продажа",
                "sellerOperName": "Продажа",
                "saleDt": "2026-12-20T10:00:00Z",
                "orderId": 12345,
                "forPay": "150.50",
                "retailAmount": "200.00",
                "quantity": 1
              }
            ]
            """;
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create()
                .WithPath("/api/finance/v1/sales-reports/detailed")
                .WithHeader("Authorization", Token)
                .UsingPost())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(responseBody));
        var rateLimiter = new RecordingRateLimiter();
        var client = CreateClient(server, rateLimiter: rateLimiter);

        var page = await client.GetFinanceOperationsAsync(
            Token,
            new DateTimeOffset(2026, 12, 20, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 12, 21, 0, 0, 0, TimeSpan.Zero),
            CancellationToken.None);

        var item = Assert.Single(page.Items);
        Assert.Equal("307:1", item.ExternalId);
        Assert.Equal(FinanceOperationTypes.Sale, item.OperationType);
        Assert.Equal("12345", item.OrderNumber);
        Assert.Equal("100001", item.ProductExternalId);
        Assert.Equal("WB-1", item.VendorCode);
        Assert.Equal(150.50m, item.Amount);
        Assert.Equal("Продажа", item.Description);
        Assert.Equal([WbRateLimitedMethod.Finance], rateLimiter.Calls);

        using var body = JsonDocument.Parse(server.LogEntries.Single().RequestMessage!.Body ?? string.Empty);
        Assert.Equal("2026-12-20", body.RootElement.GetProperty("dateFrom").GetString());
        Assert.Equal("2026-12-21", body.RootElement.GetProperty("dateTo").GetString());
        Assert.Equal("daily", body.RootElement.GetProperty("period").GetString());
        Assert.Equal(0, body.RootElement.GetProperty("rrdId").GetInt64());
        Assert.Equal(100000, body.RootElement.GetProperty("limit").GetInt32());
    }

    [Fact]
    public async Task GetSuppliesAsync_UsesSuppliesApiAndLoadsDetails()
    {
        const string listBody = """
            [
              {
                "supplyID": 555,
                "preorderID": 0,
                "createDate": "2026-12-19T10:00:00+03:00",
                "supplyDate": "2026-12-21T00:00:00+03:00",
                "factDate": null,
                "updatedDate": null,
                "statusID": 2,
                "boxTypeID": 1
              }
            ]
            """;
        const string detailBody = """
            {
              "phone": "",
              "statusID": 2,
              "boxTypeID": 1,
              "createDate": "2026-12-19T10:00:00+03:00",
              "supplyDate": "2026-12-21T00:00:00+03:00",
              "factDate": null,
              "updatedDate": null,
              "warehouseID": 507,
              "warehouseName": "Коледино",
              "quantity": 10,
              "readyForSaleQuantity": 0,
              "acceptedQuantity": 0,
              "unloadingQuantity": 0
            }
            """;
        using var server = WireMockServer.Start();
        server
            .Given(Request.Create()
                .WithPath("/api/v1/supplies")
                .WithHeader("Authorization", Token)
                .UsingPost())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(listBody));
        server
            .Given(Request.Create()
                .WithPath("/api/v1/supplies/555")
                .WithHeader("Authorization", Token)
                .UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(detailBody));
        var rateLimiter = new RecordingRateLimiter();
        var client = CreateClient(server, rateLimiter: rateLimiter);

        var page = await client.GetSuppliesAsync(
            Token,
            new DateTimeOffset(2026, 12, 20, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 12, 21, 0, 0, 0, TimeSpan.Zero),
            CancellationToken.None);

        var item = Assert.Single(page.Items);
        Assert.Equal("555", item.ExternalId);
        Assert.Equal("555", item.Number);
        Assert.Equal(SupplyStatuses.Planned, item.Status);
        Assert.Equal("Коледино", item.WarehouseName);
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 21, 0, 0, TimeSpan.Zero), item.PlannedAt);
        Assert.Equal(10, item.PlannedUnits);
        Assert.Equal(0, item.AcceptedUnits);
        Assert.Equal([WbRateLimitedMethod.Supplies, WbRateLimitedMethod.Supplies], rateLimiter.Calls);

        var listEntry = server.LogEntries.Single(entry => entry.RequestMessage!.Path == "/api/v1/supplies");
        using var listRequest = JsonDocument.Parse(listEntry.RequestMessage!.Body ?? string.Empty);
        var filter = listRequest.RootElement.GetProperty("dates")[0];
        Assert.Equal("2026-12-20", filter.GetProperty("from").GetString());
        Assert.Equal("2026-12-21", filter.GetProperty("till").GetString());
        Assert.Equal("createDate", filter.GetProperty("type").GetString());
        Assert.Contains("limit=1000", listEntry.RequestMessage!.Url, StringComparison.Ordinal);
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
            AnalyticsBaseUrl = baseUrl,
            FeedbacksBaseUrl = baseUrl,
            FinanceBaseUrl = baseUrl,
            SuppliesBaseUrl = baseUrl,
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

        public List<string> RequestBodies { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            RequestCount++;
            RequestBodies.Add(request.Content?.ReadAsStringAsync(CancellationToken.None).GetAwaiter().GetResult() ?? string.Empty);
            AuthorizationHeaders.Add(request.Headers.Authorization?.ToString());
            var factory = responses.Count > 1 ? responses.Dequeue() : responses.Peek();
            return Task.FromResult(factory(request));
        }
    }
}
