using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ClosedXML.Excel;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MpAnalytics.Core.Reports;
using MpAnalytics.Core.Storage;
using MpAnalytics.Infrastructure.Persistence;
using MpAnalytics.IntegrationTests.Ozon;
using MpAnalytics.IntegrationTests.Wb;

namespace MpAnalytics.IntegrationTests.Reports;

[Collection(ApiTestGroup.Name)]
public sealed class ReportEndpointsTests(ApiFactory factory)
{
    [Fact]
    public async Task ReportEndpoints_WithoutToken_ReturnUnauthorized()
    {
        using var client = factory.CreateClient();
        var id = Guid.NewGuid();

        using var post = await client.PostAsJsonAsync("/api/v1/reports", new { type = "summary" });
        using var list = await client.GetAsync("/api/v1/reports");
        using var get = await client.GetAsync($"/api/v1/reports/{id}");

        Assert.Equal(HttpStatusCode.Unauthorized, post.StatusCode);
        Assert.Equal("application/problem+json", post.Content.Headers.ContentType?.MediaType);
        Assert.Equal(HttpStatusCode.Unauthorized, list.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, get.StatusCode);
    }

    [Fact]
    public async Task PostReport_ValidRequest_GeneratesXlsxAndReturnsPresignedUrl()
    {
        using var client = await OzonTestApi.CreateAuthorizedClientAsync(factory);
        await WbTestApi.RunFullSyncAsync(client);
        await OzonTestApi.ResetOzonSyncRunsAsync(factory);
        var ozonRun = await OzonTestApi.RunFullSyncAsync(client);
        Assert.Equal("succeeded", ozonRun.GetProperty("status").GetString());

        var today = ToMoscowDate(DateTimeOffset.UtcNow);
        var from = today.AddDays(-6);
        using var postResponse = await client.PostAsJsonAsync(
            "/api/v1/reports",
            new
            {
                type = "summary",
                dateFrom = FormatDate(from),
                dateTo = FormatDate(today),
            });

        Assert.Equal(HttpStatusCode.Accepted, postResponse.StatusCode);
        using var postDocument = JsonDocument.Parse(await postResponse.Content.ReadAsStringAsync());
        var created = postDocument.RootElement.Clone();
        var reportId = created.GetProperty("id").GetGuid();
        Assert.Equal($"/api/v1/reports/{reportId}", postResponse.Headers.Location?.OriginalString);
        Assert.Equal("summary", created.GetProperty("type").GetString());
        Assert.Equal(JsonValueKind.Null, created.GetProperty("marketplace").ValueKind);
        Assert.Equal("queued", created.GetProperty("status").GetString());
        Assert.Equal(FormatDate(from), created.GetProperty("periodFrom").GetString());
        Assert.Equal(FormatDate(today), created.GetProperty("periodTo").GetString());
        var devUserId = await GetDevUserIdAsync(client);
        Assert.Equal(devUserId, created.GetProperty("requestedBy").GetGuid());

        var report = await WaitForReportAsync(client, reportId);
        Assert.True(
            report.GetProperty("status").GetString() == "succeeded",
            $"Report failed: {report.GetProperty("error")}");
        Assert.Equal($"report-summary-{FormatDate(from)}_{FormatDate(today)}.xlsx", report.GetProperty("fileName").GetString());
        Assert.True(report.GetProperty("sizeBytes").GetInt64() > 0);
        Assert.NotEqual(JsonValueKind.Null, report.GetProperty("startedAt").ValueKind);
        Assert.NotEqual(JsonValueKind.Null, report.GetProperty("completedAt").ValueKind);
        Assert.Equal(JsonValueKind.Null, report.GetProperty("error").ValueKind);
        var expiresAt = report.GetProperty("expiresAt").GetDateTimeOffset();
        var daysUntilExpiry = (expiresAt - DateTimeOffset.UtcNow).TotalDays;
        Assert.InRange(daysUntilExpiry, 29, 31);
        var downloadUrl = report.GetProperty("downloadUrl").GetString();
        Assert.False(string.IsNullOrWhiteSpace(downloadUrl));

        using var httpClient = new HttpClient();
        var bytes = await httpClient.GetByteArrayAsync(downloadUrl);
        Assert.Equal((byte)'P', bytes[0]);
        Assert.Equal((byte)'K', bytes[1]);
        using var stream = new MemoryStream(bytes);
        using var workbook = new XLWorkbook(stream);
        Assert.Equal(
            ["Сводка", "По SKU", "По дням", "По категориям"],
            workbook.Worksheets.Select(sheet => sheet.Name));
        var summary = workbook.Worksheet("Сводка");
        Assert.Equal($"{from:dd.MM.yyyy} – {today:dd.MM.yyyy}", summary.Cell("B2").GetString());
        Assert.Equal("Все", summary.Cell("B3").GetString());
        Assert.True(summary.Cell("B7").GetValue<double>() > 0);
        Assert.Equal("WB", summary.Cell("A24").GetString());
        Assert.Equal("Ozon", summary.Cell("A25").GetString());
        Assert.True(summary.Cell("B24").GetValue<double>() > 0);
        Assert.True(summary.Cell("B25").GetValue<double>() > 0);

        using var listResponse = await client.GetAsync("/api/v1/reports");
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        using var listDocument = JsonDocument.Parse(await listResponse.Content.ReadAsStringAsync());
        var first = listDocument.RootElement.EnumerateArray().First();
        Assert.Equal(reportId, first.GetProperty("id").GetGuid());
        Assert.Equal("succeeded", first.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, first.GetProperty("downloadUrl").ValueKind);
    }

    [Fact]
    public async Task PostReport_DashboardTypes_GenerateSheetsAndPreserveFilters()
    {
        using var client = await OzonTestApi.CreateAuthorizedClientAsync(factory);
        await WbTestApi.RunFullSyncAsync(client);
        await OzonTestApi.RunFullSyncAsync(client);

        var today = ToMoscowDate(DateTimeOffset.UtcNow);
        var from = today.AddDays(-6);
        var cases = new[]
        {
            new DashboardReportCase(
                "assortment",
                "Футболки",
                "TSH-BASIC-01",
                null,
                null,
                ["Ассортимент", "По SKU", "По дням"],
                ["Категория: Футболки", "SKU: TSH-BASIC-01"]),
            new DashboardReportCase(
                "stocks",
                "Футболки",
                null,
                "Коледино",
                null,
                ["Стоки", "По складам", "По SKU", "По дням"],
                ["Категория: Футболки", "Склад: Коледино"]),
            new DashboardReportCase(
                "ads",
                "Футболки",
                null,
                null,
                "701001",
                ["Реклама", "По кампаниям", "По SKU", "По дням"],
                ["Категория: Футболки", "Кампания: 701001"]),
            new DashboardReportCase(
                "funnel",
                "Футболки",
                "TSH-BASIC-01",
                null,
                null,
                ["Воронка", "По SKU", "По дням"],
                ["Категория: Футболки", "SKU: TSH-BASIC-01"]),
            new DashboardReportCase(
                "reviews",
                "Футболки",
                "TSH-BASIC-01",
                null,
                null,
                ["Отзывы", "Темы", "По SKU", "По дням", "Примеры"],
                ["Категория: Футболки", "SKU: TSH-BASIC-01"]),
            new DashboardReportCase(
                "search",
                "Футболки",
                "TSH-BASIC-01",
                null,
                null,
                ["Поиск", "Топ-запросы", "По SKU", "По дням"],
                ["Категория: Футболки", "SKU: TSH-BASIC-01"]),
            new DashboardReportCase(
                "finance",
                "Футболки",
                "TSH-BASIC-01",
                null,
                null,
                ["Финансы", "По SKU", "Операции", "По дням"],
                ["Категория: Футболки", "SKU: TSH-BASIC-01"]),
            new DashboardReportCase(
                "supplies",
                null,
                null,
                "Коледино",
                null,
                ["Поставки", "По складам", "Список поставок", "По дням"],
                ["Склад: Коледино"]),
            new DashboardReportCase(
                "prices",
                "Футболки",
                null,
                null,
                null,
                ["Цены", "По SKU", "По дням"],
                ["Категория: Футболки"],
                Marketplace: "ozon"),
        };

        foreach (var reportCase in cases)
        {
            using var postResponse = await client.PostAsJsonAsync(
                "/api/v1/reports",
                new
                {
                    type = reportCase.Type,
                    marketplace = reportCase.Marketplace,
                    dateFrom = FormatDate(from),
                    dateTo = FormatDate(today),
                    category = reportCase.Category,
                    sku = reportCase.Sku,
                    warehouse = reportCase.Warehouse,
                    campaign = reportCase.Campaign,
                });
            Assert.Equal(HttpStatusCode.Accepted, postResponse.StatusCode);
            using var postDocument = JsonDocument.Parse(await postResponse.Content.ReadAsStringAsync());
            var created = postDocument.RootElement;
            var reportId = created.GetProperty("id").GetGuid();
            Assert.Equal(reportCase.Type, created.GetProperty("type").GetString());
            Assert.Equal(reportCase.Marketplace, created.GetProperty("marketplace").GetString());
            Assert.Equal(reportCase.Category, created.GetProperty("category").GetString());
            Assert.Equal(reportCase.Sku, created.GetProperty("sku").GetString());
            Assert.Equal(reportCase.Warehouse, created.GetProperty("warehouse").GetString());
            Assert.Equal(reportCase.Campaign, created.GetProperty("campaign").GetString());

            var report = await WaitForReportAsync(client, reportId);
            Assert.Equal("succeeded", report.GetProperty("status").GetString());
            Assert.Equal(
                $"report-{reportCase.Type}-{FormatDate(from)}_{FormatDate(today)}-{reportCase.Marketplace}.xlsx",
                report.GetProperty("fileName").GetString());
            var downloadUrl = report.GetProperty("downloadUrl").GetString();
            Assert.False(string.IsNullOrWhiteSpace(downloadUrl));

            using var httpClient = new HttpClient();
            var bytes = await httpClient.GetByteArrayAsync(downloadUrl);
            using var stream = new MemoryStream(bytes);
            using var workbook = new XLWorkbook(stream);
            Assert.Equal(reportCase.ExpectedSheets, workbook.Worksheets.Select(sheet => sheet.Name));
            var mainSheet = workbook.Worksheet(1);
            var filtersText = mainSheet.Cell("B5").GetString();
            Assert.All(
                reportCase.ExpectedFilterLabels,
                expected => Assert.Contains(expected, filtersText, StringComparison.Ordinal));
            Assert.Equal(
                reportCase.Marketplace == "ozon" ? "Ozon" : "WB",
                mainSheet.Cell("B3").GetString());
        }

        using var listResponse = await client.GetAsync("/api/v1/reports");
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        using var listDocument = JsonDocument.Parse(await listResponse.Content.ReadAsStringAsync());
        var entries = listDocument.RootElement.EnumerateArray().ToList();
        Assert.Contains(entries, entry =>
            entry.GetProperty("type").GetString() == "ads"
            && entry.GetProperty("campaign").GetString() == "701001");
        Assert.Contains(entries, entry =>
            entry.GetProperty("type").GetString() == "stocks"
            && entry.GetProperty("warehouse").GetString() == "Коледино");
        Assert.Contains(entries, entry =>
            entry.GetProperty("type").GetString() == "prices"
            && entry.GetProperty("marketplace").GetString() == "ozon");
        Assert.Contains(entries, entry =>
            entry.GetProperty("type").GetString() == "finance"
            && entry.GetProperty("sku").GetString() == "TSH-BASIC-01");
    }

    [Fact]
    public async Task PostReport_WhenQueueUnavailable_Returns503AndMarksJobFailed()
    {
        using var rejectingFactory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IReportJobEnqueuer>();
                services.AddSingleton<IReportJobEnqueuer>(new RejectingReportEnqueuer());
            }));
        using var client = rejectingFactory.CreateClient();
        var accessToken = await WbTestApi.SignInAsDevAsync(client);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using var response = await client.PostAsJsonAsync("/api/v1/reports", new { type = "summary" });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Очередь отчётов недоступна", body.RootElement.GetProperty("title").GetString());
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var job = await db.ReportJobs
            .AsNoTracking()
            .Where(candidate => candidate.Error == ReportJob.QueueUnavailableFailureMessage)
            .OrderByDescending(candidate => candidate.CreatedAt)
            .FirstOrDefaultAsync();
        Assert.NotNull(job);
        Assert.Equal(ReportStatus.Failed, job.Status);
        await db.ReportJobs.Where(candidate => candidate.Id == job.Id).ExecuteDeleteAsync();
    }

    [Fact]
    public async Task PostReport_ValidatesRequest()
    {
        using var client = await OzonTestApi.CreateAuthorizedClientAsync(factory);

        await AssertBadRequestAsync(client, new { type = "csv" }, "Неизвестный тип отчёта");
        await AssertBadRequestAsync(client, new { marketplace = "ym" }, "Неизвестный маркетплейс");
        await AssertBadRequestAsync(client, new { dateFrom = "2026-13-01" }, "Некорректная дата");
        await AssertBadRequestAsync(client, new { dateTo = "27.12.2026" }, "Некорректная дата");
        await AssertBadRequestAsync(
            client,
            new { dateFrom = "2026-12-02", dateTo = "2026-12-01" },
            "Некорректный период");
        await AssertBadRequestAsync(
            client,
            new { dateFrom = "1999-12-31", dateTo = "2000-01-01" },
            "Некорректный период");
        await AssertBadRequestAsync(
            client,
            new { dateTo = "2101-01-01" },
            "Некорректный период");
        await AssertBadRequestAsync(
            client,
            new { dateFrom = "2025-01-01", dateTo = "2026-01-02" },
            "Слишком большой период");
        await AssertBadRequestAsync(
            client,
            new { category = new string('к', ReportJob.MaxCategoryLength + 1) },
            "Слишком длинное значение фильтра");
        await AssertBadRequestAsync(
            client,
            new { sku = new string('s', ReportJob.MaxSkuLength + 1) },
            "Слишком длинное значение фильтра");
        await AssertBadRequestAsync(
            client,
            new { warehouse = new string('w', ReportJob.MaxWarehouseLength + 1) },
            "Слишком длинное значение фильтра");
        await AssertBadRequestAsync(
            client,
            new { campaign = new string('c', ReportJob.MaxCampaignLength + 1) },
            "Слишком длинное значение фильтра");
    }

    [Fact]
    public async Task GetReport_UnknownId_ReturnsNotFound()
    {
        using var client = await OzonTestApi.CreateAuthorizedClientAsync(factory);

        using var response = await client.GetAsync($"/api/v1/reports/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Отчёт не найден", document.RootElement.GetProperty("title").GetString());
    }

    [Fact]
    public async Task ReportCleanup_ExpiresOldJobAndDeletesObject()
    {
        using var client = await OzonTestApi.CreateAuthorizedClientAsync(factory);
        using var postResponse = await client.PostAsJsonAsync(
            "/api/v1/reports",
            new
            {
                type = "summary",
                marketplace = "wb",
                dateFrom = "2026-01-01",
                dateTo = "2026-01-02",
            });
        Assert.Equal(HttpStatusCode.Accepted, postResponse.StatusCode);
        using var postDocument = JsonDocument.Parse(await postResponse.Content.ReadAsStringAsync());
        var reportId = postDocument.RootElement.GetProperty("id").GetGuid();
        var report = await WaitForReportAsync(client, reportId);
        Assert.True(
            report.GetProperty("status").GetString() == "succeeded",
            $"Report failed: {report.GetProperty("error")}");
        Assert.Equal("wb", report.GetProperty("marketplace").GetString());
        Assert.Equal(
            "report-summary-2026-01-01_2026-01-02-wb.xlsx",
            report.GetProperty("fileName").GetString());

        string objectKey;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var job = await db.ReportJobs.SingleAsync(candidate => candidate.Id == reportId);
            objectKey = job.ObjectKey!;
            var expiredAt = DateTimeOffset.UtcNow.AddDays(-1);
            await db.ReportJobs
                .Where(candidate => candidate.Id == reportId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(candidate => candidate.ExpiresAt, expiredAt));
        }

        var storage = factory.Services.GetRequiredService<IFileStorage>();
        Assert.NotNull(await storage.GetAsync(objectKey, CancellationToken.None));

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var cleanup = scope.ServiceProvider.GetRequiredService<ReportCleanupService>();
            var cleanupResult = await cleanup.CleanupAsync(CancellationToken.None);
            Assert.True(cleanupResult.Expired >= 1);
            Assert.Equal(0, cleanupResult.Failed);
        }

        Assert.Null(await storage.GetAsync(objectKey, CancellationToken.None));
        using var getResponse = await client.GetAsync($"/api/v1/reports/{reportId}");
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);
        using var getDocument = JsonDocument.Parse(await getResponse.Content.ReadAsStringAsync());
        Assert.Equal("expired", getDocument.RootElement.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, getDocument.RootElement.GetProperty("downloadUrl").ValueKind);

        using var listResponse = await client.GetAsync("/api/v1/reports");
        using var listDocument = JsonDocument.Parse(await listResponse.Content.ReadAsStringAsync());
        var expiredEntry = listDocument.RootElement.EnumerateArray()
            .Single(candidate => candidate.GetProperty("id").GetGuid() == reportId);
        Assert.Equal("expired", expiredEntry.GetProperty("status").GetString());
    }

    [Fact]
    public async Task FailAbandoned_MarksQueuedAndRunningJobsFailed()
    {
        var now = DateTimeOffset.UtcNow;
        Guid queuedId;
        Guid runningId;
        Guid succeededId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var workspaceId = await TestWorkspaces.GetDevWorkspaceIdAsync(factory);
            var queued = ReportJob.Create("summary", null, new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 2), null, null, now, workspaceId: workspaceId);
            var running = ReportJob.Create("summary", null, new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 2), null, null, now, workspaceId: workspaceId);
            running.Start(now);
            var succeeded = ReportJob.Create("summary", null, new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 2), null, null, now, workspaceId: workspaceId);
            succeeded.Start(now);
            succeeded.Complete("reports/test/s.xlsx", "s.xlsx", 1, now.AddDays(30), now);
            db.ReportJobs.AddRange(queued, running, succeeded);
            await db.SaveChangesAsync();
            queuedId = queued.Id;
            runningId = running.Id;
            succeededId = succeeded.Id;
        }

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<IReportJobRepository>();
            var count = await repository.FailAbandonedAsync(now.AddMinutes(1), CancellationToken.None);
            Assert.True(count >= 2);
        }

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var queued = await db.ReportJobs.SingleAsync(job => job.Id == queuedId);
            var running = await db.ReportJobs.SingleAsync(job => job.Id == runningId);
            var succeeded = await db.ReportJobs.SingleAsync(job => job.Id == succeededId);
            Assert.Equal(ReportStatus.Failed, queued.Status);
            Assert.Equal(ReportJob.AbandonedFailureMessage, queued.Error);
            Assert.Equal(ReportStatus.Failed, running.Status);
            Assert.Equal(ReportJob.AbandonedFailureMessage, running.Error);
            Assert.Equal(ReportStatus.Succeeded, succeeded.Status);
        }
    }

    private sealed class RejectingReportEnqueuer : IReportJobEnqueuer
    {
        public bool TryEnqueue(Guid reportId) => false;
    }

    private sealed record DashboardReportCase(
        string Type,
        string? Category,
        string? Sku,
        string? Warehouse,
        string? Campaign,
        string[] ExpectedSheets,
        string[] ExpectedFilterLabels,
        string Marketplace = "wb");

    private static async Task<JsonElement> WaitForReportAsync(
        HttpClient client,
        Guid reportId,
        TimeSpan? timeout = null)
    {
        var deadline = DateTimeOffset.UtcNow + (timeout ?? TimeSpan.FromSeconds(30));
        while (DateTimeOffset.UtcNow < deadline)
        {
            using var response = await client.GetAsync($"/api/v1/reports/{reportId}");
            response.EnsureSuccessStatusCode();
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = document.RootElement.Clone();
            var status = root.GetProperty("status").GetString();
            if (status is not ("queued" or "running"))
            {
                return root;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException($"Report {reportId} did not finish in time.");
    }

    private static async Task AssertBadRequestAsync(
        HttpClient client,
        object payload,
        string expectedTitle)
    {
        using var response = await client.PostAsJsonAsync("/api/v1/reports", payload);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(expectedTitle, document.RootElement.GetProperty("title").GetString());
    }

    private static async Task<Guid> GetDevUserIdAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/api/v1/me");
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("id").GetGuid();
    }

    private static DateOnly ToMoscowDate(DateTimeOffset utcNow)
        => DateOnly.FromDateTime(utcNow.ToOffset(TimeSpan.FromHours(3)).DateTime);

    private static string FormatDate(DateOnly date)
        => date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
}
