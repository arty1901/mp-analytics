using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using MpAnalytics.IntegrationTests.Ozon;

namespace MpAnalytics.IntegrationTests.Costs;

[Collection(ApiTestGroup.Name)]
public sealed class CostImportEndpointsTests(ApiFactory factory)
{
    [Fact]
    public async Task CostImportEndpoints_WithoutToken_ReturnUnauthorized()
    {
        using var client = factory.CreateClient();

        using var import = await client.PostAsJsonAsync(
            "/api/v1/costs/import",
            new { fileName = "costs.csv", contentBase64 = Convert.ToBase64String("x"u8.ToArray()) });
        using var imports = await client.GetAsync("/api/v1/costs/imports");
        using var template = await client.GetAsync("/api/v1/costs/import/template");

        foreach (var response in new[] { import, imports, template })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        }
    }

    [Fact]
    public async Task CostImport_Csv_ImportsPartiallyUpdatesAndReportsErrors()
    {
        var suffix = Guid.NewGuid().ToString("N");
        var skuNew = $"imp-{suffix}-a";
        var skuExisting = $"imp-{suffix}-b";
        var fileName = $"costs-{suffix}.csv";
        using var client = await OzonTestApi.CreateAuthorizedClientAsync(factory);
        var devUserId = await GetDevUserIdAsync(client);

        using var seedResponse = await client.PutAsJsonAsync(
            $"/api/v1/costs/{skuExisting}",
            new
            {
                cost = 50m,
                packagingCost = 0m,
                otherCosts = 0m,
                effectiveFrom = "2024-01-01",
            });
        Assert.Equal(HttpStatusCode.OK, seedResponse.StatusCode);

        var csv = string.Join(
            "\n",
            "SKU;Себестоимость;Упаковка;Прочие расходы;Дата начала действия;Примечание",
            $"{skuNew};100,50;10;5;01.03.2024;first",
            $"{skuExisting.ToUpperInvariant()};60;0;0;2024-01-01;import update",
            "BADSKU;-10;0;0;2024-03-01;bad",
            $"{skuNew.ToUpperInvariant()};130;10;5;2024-03-01;second wins");
        var request = new
        {
            fileName = $"C:\\fakepath\\{fileName}",
            contentBase64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(csv)),
        };

        using var response = await client.PostAsJsonAsync("/api/v1/costs/import", request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var import = document.RootElement.Clone();
        var importId = import.GetProperty("id").GetGuid();
        Assert.Equal(fileName, import.GetProperty("fileName").GetString());
        Assert.Equal("csv", import.GetProperty("format").GetString());
        Assert.Equal(devUserId, import.GetProperty("importedBy").GetGuid());
        Assert.Equal(4, import.GetProperty("totalRows").GetInt32());
        Assert.Equal(1, import.GetProperty("createdCount").GetInt32());
        Assert.Equal(2, import.GetProperty("updatedCount").GetInt32());
        Assert.Equal(1, import.GetProperty("failedCount").GetInt32());
        Assert.Equal(JsonValueKind.String, import.GetProperty("createdAt").ValueKind);
        var errors = import.GetProperty("errors").EnumerateArray().ToList();
        var error = Assert.Single(errors);
        Assert.Equal(4, error.GetProperty("rowNumber").GetInt32());
        Assert.Equal("BADSKU", error.GetProperty("sku").GetString());
        Assert.Equal("Некорректная себестоимость", error.GetProperty("message").GetString());

        using var newSkuResponse = await client.GetAsync($"/api/v1/costs/{skuNew}");
        Assert.Equal(HttpStatusCode.OK, newSkuResponse.StatusCode);
        using var newSkuDocument = JsonDocument.Parse(await newSkuResponse.Content.ReadAsStringAsync());
        var newSkuCurrent = newSkuDocument.RootElement.GetProperty("current");
        Assert.Equal(130m, newSkuCurrent.GetProperty("cost").GetDecimal());
        Assert.Equal(10m, newSkuCurrent.GetProperty("packagingCost").GetDecimal());
        Assert.Equal(5m, newSkuCurrent.GetProperty("otherCosts").GetDecimal());
        Assert.Equal(145m, newSkuCurrent.GetProperty("totalUnitCost").GetDecimal());
        Assert.Equal("2024-03-01", newSkuCurrent.GetProperty("effectiveFrom").GetString());
        Assert.Equal("second wins", newSkuCurrent.GetProperty("note").GetString());
        Assert.Equal(devUserId, newSkuCurrent.GetProperty("createdBy").GetGuid());
        Assert.Equal(1, newSkuDocument.RootElement.GetProperty("history").GetArrayLength());

        using var existingResponse = await client.GetAsync($"/api/v1/costs/{skuExisting}");
        Assert.Equal(HttpStatusCode.OK, existingResponse.StatusCode);
        using var existingDocument = JsonDocument.Parse(await existingResponse.Content.ReadAsStringAsync());
        Assert.Equal(
            60m,
            existingDocument.RootElement.GetProperty("current").GetProperty("cost").GetDecimal());

        using var importsResponse = await client.GetAsync("/api/v1/costs/imports?limit=50");
        Assert.Equal(HttpStatusCode.OK, importsResponse.StatusCode);
        using var importsDocument = JsonDocument.Parse(await importsResponse.Content.ReadAsStringAsync());
        Assert.Contains(
            importsDocument.RootElement.EnumerateArray(),
            item => item.GetProperty("id").GetGuid() == importId
                && item.GetProperty("failedCount").GetInt32() == 1);

        using var limitedResponse = await client.GetAsync("/api/v1/costs/imports?limit=1");
        Assert.Equal(HttpStatusCode.OK, limitedResponse.StatusCode);
        using var limitedDocument = JsonDocument.Parse(await limitedResponse.Content.ReadAsStringAsync());
        Assert.Single(limitedDocument.RootElement.EnumerateArray());
    }

    [Fact]
    public async Task CostImport_InvalidRequests_ReturnBadRequestProblemDetails()
    {
        using var client = await OzonTestApi.CreateAuthorizedClientAsync(factory);

        using var noFile = await client.PostAsJsonAsync("/api/v1/costs/import", new { fileName = "costs.csv" });
        await AssertBadRequestAsync(noFile, "Не указан файл");

        using var badBase64 = await client.PostAsJsonAsync(
            "/api/v1/costs/import",
            new { fileName = "costs.csv", contentBase64 = "%%%not-base64%%%" });
        await AssertBadRequestAsync(badBase64, "Некорректное содержимое файла");

        using var noName = await client.PostAsJsonAsync(
            "/api/v1/costs/import",
            new
            {
                contentBase64 = Convert.ToBase64String(
                    Encoding.UTF8.GetBytes("SKU;Себестоимость\nA;1")),
            });
        await AssertBadRequestAsync(noName, "Укажите имя файла");

        using var badExtension = await client.PostAsJsonAsync(
            "/api/v1/costs/import",
            new
            {
                fileName = "costs.pdf",
                contentBase64 = Convert.ToBase64String("hello"u8.ToArray()),
            });
        await AssertBadRequestAsync(badExtension, "Поддерживаются файлы XLSX и CSV");

        using var invalidHeader = await client.PostAsJsonAsync(
            "/api/v1/costs/import",
            new
            {
                fileName = "costs.csv",
                contentBase64 = Convert.ToBase64String(
                    Encoding.UTF8.GetBytes("hello;world\n1;2")),
            });
        Assert.Equal(HttpStatusCode.BadRequest, invalidHeader.StatusCode);
        Assert.Equal("application/problem+json", invalidHeader.Content.Headers.ContentType?.MediaType);
        using var invalidHeaderDocument = JsonDocument.Parse(
            await invalidHeader.Content.ReadAsStringAsync());
        Assert.False(string.IsNullOrWhiteSpace(
            invalidHeaderDocument.RootElement.GetProperty("title").GetString()));

        using var blankFile = await client.PostAsJsonAsync(
            "/api/v1/costs/import",
            new
            {
                fileName = "costs.csv",
                contentBase64 = Convert.ToBase64String("   \n  "u8.ToArray()),
            });
        Assert.Equal(HttpStatusCode.BadRequest, blankFile.StatusCode);
        Assert.Equal("application/problem+json", blankFile.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task CostTemplate_Download_ReturnsXlsxWorkbook()
    {
        using var client = await OzonTestApi.CreateAuthorizedClientAsync(factory);

        using var response = await client.GetAsync("/api/v1/costs/import/template");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("cost-import-template.xlsx", response.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        var content = await response.Content.ReadAsByteArrayAsync();
        Assert.True(content.Length > 500);
        Assert.Equal((byte)'P', content[0]);
        Assert.Equal((byte)'K', content[1]);
    }

    private static async Task AssertBadRequestAsync(HttpResponseMessage response, string title)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(title, document.RootElement.GetProperty("title").GetString());
    }

    private static async Task<Guid> GetDevUserIdAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/api/v1/me");
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("id").GetGuid();
    }
}
