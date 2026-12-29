using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Catalog;
using MpAnalytics.Core.Workspaces;
using MpAnalytics.Infrastructure.Persistence;

namespace MpAnalytics.IntegrationTests.Catalog;

[Collection(ApiTestGroup.Name)]
public sealed class CatalogEndpointsTests(ApiFactory factory)
{
    [Fact]
    public async Task CatalogEndpoints_WithoutToken_ReturnUnauthorized()
    {
        using var client = factory.CreateClient();
        var linkId = Guid.CreateVersion7();

        using var getLinks = await client.GetAsync("/api/v1/catalog/links");
        using var getLink = await client.GetAsync($"/api/v1/catalog/links/{linkId}");
        using var getHistory = await client.GetAsync($"/api/v1/catalog/links/{linkId}/history");
        using var getUnmatched = await client.GetAsync("/api/v1/catalog/unmatched");
        using var createLink = await client.PostAsJsonAsync(
            "/api/v1/catalog/links",
            new { wbProductId = linkId, ozonProductId = Guid.CreateVersion7() });
        using var confirm = await client.PostAsync($"/api/v1/catalog/links/{linkId}/confirm", content: null);
        using var unlink = await client.DeleteAsync($"/api/v1/catalog/links/{linkId}");
        using var autoMatch = await client.PostAsync("/api/v1/catalog/auto-match", content: null);

        Assert.Equal(HttpStatusCode.Unauthorized, getLinks.StatusCode);
        Assert.Equal("application/problem+json", getLinks.Content.Headers.ContentType?.MediaType);
        Assert.Equal(HttpStatusCode.Unauthorized, getLink.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, getHistory.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, getUnmatched.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, createLink.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, confirm.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unlink.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, autoMatch.StatusCode);
    }

    [Fact]
    public async Task AutoMatch_CreatesSuggestionsByVendorCodeAndBarcode_AndSkipsAmbiguous()
    {
        var suffix = NewSuffix();
        var wbVendor = await AddProductAsync(Marketplace.Wb, $"  vendor-{suffix}  ", $"wb-bc-{suffix}-v");
        var ozonVendor = await AddProductAsync(Marketplace.Ozon, $"VENDOR-{suffix}", $"oz-bc-{suffix}-v");
        var wbBarcode = await AddProductAsync(Marketplace.Wb, $"WB-ONLY-{suffix}", $" shared-bc-{suffix} ");
        var ozonBarcode = await AddProductAsync(Marketplace.Ozon, $"OZ-ONLY-{suffix}", $"SHARED-BC-{suffix}");
        var wbAmbiguous = await AddProductAsync(Marketplace.Wb, $"AMBIG-{suffix}", null);
        var ozonAmbiguous1 = await AddProductAsync(Marketplace.Ozon, $"AMBIG-{suffix}", null);
        var ozonAmbiguous2 = await AddProductAsync(Marketplace.Ozon, $"ambig-{suffix}", null);

        using var client = await Ozon.OzonTestApi.CreateAuthorizedClientAsync(factory);
        using var autoMatchResponse = await client.PostAsync("/api/v1/catalog/auto-match", content: null);
        Assert.Equal(HttpStatusCode.OK, autoMatchResponse.StatusCode);
        using var autoMatchBody = JsonDocument.Parse(await autoMatchResponse.Content.ReadAsStringAsync());
        Assert.True(autoMatchBody.RootElement.GetProperty("suggested").GetInt32() >= 2);
        Assert.True(autoMatchBody.RootElement.GetProperty("ambiguousSkipped").GetInt32() >= 1);
        Assert.True(autoMatchBody.RootElement.TryGetProperty("dismissedSkipped", out _));

        using var linksResponse = await client.GetAsync("/api/v1/catalog/links?status=suggested");
        Assert.Equal(HttpStatusCode.OK, linksResponse.StatusCode);
        using var linksBody = JsonDocument.Parse(await linksResponse.Content.ReadAsStringAsync());
        var links = linksBody.RootElement.EnumerateArray().ToList();

        var vendorLink = FindLink(links, wbVendor.Id, ozonVendor.Id);
        Assert.NotNull(vendorLink);
        Assert.Equal("suggested", vendorLink.Value.GetProperty("status").GetString());
        Assert.Equal("vendor_code", vendorLink.Value.GetProperty("matchRule").GetString());
        Assert.Equal(JsonValueKind.Null, vendorLink.Value.GetProperty("confirmedAt").ValueKind);
        Assert.Equal("wb", vendorLink.Value.GetProperty("wbProduct").GetProperty("marketplace").GetString());
        Assert.Equal("ozon", vendorLink.Value.GetProperty("ozonProduct").GetProperty("marketplace").GetString());
        Assert.Equal(wbVendor.ExternalId, vendorLink.Value.GetProperty("wbProduct").GetProperty("externalId").GetString());

        var barcodeLink = FindLink(links, wbBarcode.Id, ozonBarcode.Id);
        Assert.NotNull(barcodeLink);
        Assert.Equal("barcode", barcodeLink.Value.GetProperty("matchRule").GetString());

        Assert.DoesNotContain(links, link =>
            link.GetProperty("wbProduct").GetProperty("id").GetGuid() == wbAmbiguous.Id
            || link.GetProperty("ozonProduct").GetProperty("id").GetGuid() == ozonAmbiguous1.Id
            || link.GetProperty("ozonProduct").GetProperty("id").GetGuid() == ozonAmbiguous2.Id);

        using var unmatchedResponse = await client.GetAsync("/api/v1/catalog/unmatched");
        Assert.Equal(HttpStatusCode.OK, unmatchedResponse.StatusCode);
        using var unmatchedBody = JsonDocument.Parse(await unmatchedResponse.Content.ReadAsStringAsync());
        var unmatchedWb = IdsOf(unmatchedBody.RootElement.GetProperty("wb"));
        var unmatchedOzon = IdsOf(unmatchedBody.RootElement.GetProperty("ozon"));
        Assert.Contains(wbAmbiguous.Id, unmatchedWb);
        Assert.DoesNotContain(wbVendor.Id, unmatchedWb);
        Assert.Contains(ozonAmbiguous1.Id, unmatchedOzon);
        Assert.Contains(ozonAmbiguous2.Id, unmatchedOzon);
        Assert.DoesNotContain(ozonVendor.Id, unmatchedOzon);
    }

    [Fact]
    public async Task ConfirmUnlinkManualLifecycle_RecordsHistoryAndSuppressesAutoMatch()
    {
        var suffix = NewSuffix();
        var wb = await AddProductAsync(Marketplace.Wb, $"pair-{suffix}", null);
        var ozon = await AddProductAsync(Marketplace.Ozon, $"PAIR-{suffix}", null);
        using var client = await Ozon.OzonTestApi.CreateAuthorizedClientAsync(factory);
        var devUserId = await GetDevUserIdAsync(client);

        using var autoMatchResponse = await client.PostAsync("/api/v1/catalog/auto-match", content: null);
        Assert.Equal(HttpStatusCode.OK, autoMatchResponse.StatusCode);

        var suggested = await FindLinkAsync(client, wb.Id, ozon.Id, "suggested");
        Assert.NotNull(suggested);
        var linkId = suggested.Value.GetProperty("id").GetGuid();

        using var historyResponse = await client.GetAsync($"/api/v1/catalog/links/{linkId}/history");
        Assert.Equal(HttpStatusCode.OK, historyResponse.StatusCode);
        using var historyBody = JsonDocument.Parse(await historyResponse.Content.ReadAsStringAsync());
        var initialHistory = historyBody.RootElement.EnumerateArray().ToList();
        var suggestedEntry = Assert.Single(initialHistory);
        Assert.Equal("suggested", suggestedEntry.GetProperty("action").GetString());
        Assert.Equal("vendor_code", suggestedEntry.GetProperty("matchRule").GetString());
        Assert.Equal(JsonValueKind.Null, suggestedEntry.GetProperty("actorUserId").ValueKind);

        using var confirmResponse = await client.PostAsync(
            $"/api/v1/catalog/links/{linkId}/confirm",
            content: null);
        Assert.Equal(HttpStatusCode.OK, confirmResponse.StatusCode);
        using var confirmBody = JsonDocument.Parse(await confirmResponse.Content.ReadAsStringAsync());
        Assert.Equal("confirmed", confirmBody.RootElement.GetProperty("status").GetString());
        Assert.Equal("vendor_code", confirmBody.RootElement.GetProperty("matchRule").GetString());
        Assert.Equal(JsonValueKind.String, confirmBody.RootElement.GetProperty("confirmedAt").ValueKind);

        using var secondConfirmResponse = await client.PostAsync(
            $"/api/v1/catalog/links/{linkId}/confirm",
            content: null);
        Assert.Equal(HttpStatusCode.OK, secondConfirmResponse.StatusCode);

        var confirmedHistory = await LoadHistoryAsync(client, linkId);
        Assert.Equal(
            ["suggested", "confirmed"],
            confirmedHistory.Select(entry => entry.GetProperty("action").GetString()));
        Assert.Equal(JsonValueKind.Null, confirmedHistory[0].GetProperty("actorUserId").ValueKind);
        Assert.Equal(devUserId, confirmedHistory[1].GetProperty("actorUserId").GetGuid());

        using var unlinkResponse = await client.DeleteAsync($"/api/v1/catalog/links/{linkId}");
        Assert.Equal(HttpStatusCode.NoContent, unlinkResponse.StatusCode);
        var unlinked = await GetLinkAsync(client, linkId);
        Assert.Equal("unlinked", unlinked.GetProperty("status").GetString());
        Assert.DoesNotContain(
            (await LoadLinksAsync(client)).Select(link => link.GetProperty("id").GetGuid()),
            id => id == linkId);
        Assert.Contains(
            (await LoadLinksAsync(client, "status=unlinked")).Select(link => link.GetProperty("id").GetGuid()),
            id => id == linkId);

        using var reautoMatchResponse = await client.PostAsync("/api/v1/catalog/auto-match", content: null);
        Assert.Equal(HttpStatusCode.OK, reautoMatchResponse.StatusCode);
        Assert.Null(await FindLinkAsync(client, wb.Id, ozon.Id, "suggested"));
        using var unmatchedResponse = await client.GetAsync("/api/v1/catalog/unmatched");
        using var unmatchedBody = JsonDocument.Parse(await unmatchedResponse.Content.ReadAsStringAsync());
        Assert.Contains(wb.Id, IdsOf(unmatchedBody.RootElement.GetProperty("wb")));
        Assert.Contains(ozon.Id, IdsOf(unmatchedBody.RootElement.GetProperty("ozon")));

        using var manualResponse = await client.PostAsJsonAsync(
            "/api/v1/catalog/links",
            new { wbProductId = wb.Id, ozonProductId = ozon.Id });
        Assert.Equal(HttpStatusCode.Created, manualResponse.StatusCode);
        using var manualBody = JsonDocument.Parse(await manualResponse.Content.ReadAsStringAsync());
        var manualLink = manualBody.RootElement.Clone();
        var manualLinkId = manualLink.GetProperty("id").GetGuid();
        Assert.Equal(
            $"/api/v1/catalog/links/{manualLinkId}",
            manualResponse.Headers.Location?.OriginalString);
        Assert.NotEqual(linkId, manualLinkId);
        Assert.Equal("confirmed", manualLink.GetProperty("status").GetString());
        Assert.Equal("manual", manualLink.GetProperty("matchRule").GetString());

        using var manualGetResponse = await client.GetAsync($"/api/v1/catalog/links/{manualLinkId}");
        Assert.Equal(HttpStatusCode.OK, manualGetResponse.StatusCode);

        var manualHistory = await LoadHistoryAsync(client, manualLinkId);
        var manualEntry = Assert.Single(manualHistory);
        Assert.Equal("manual_linked", manualEntry.GetProperty("action").GetString());
        Assert.Equal("manual", manualEntry.GetProperty("matchRule").GetString());
        Assert.Equal(devUserId, manualEntry.GetProperty("actorUserId").GetGuid());

        var oldHistory = await LoadHistoryAsync(client, linkId);
        Assert.Equal(
            ["suggested", "confirmed", "unlinked"],
            oldHistory.Select(entry => entry.GetProperty("action").GetString()));

        using var unlinkManualResponse = await client.DeleteAsync($"/api/v1/catalog/links/{manualLinkId}");
        Assert.Equal(HttpStatusCode.NoContent, unlinkManualResponse.StatusCode);
        using var secondUnlinkResponse = await client.DeleteAsync($"/api/v1/catalog/links/{manualLinkId}");
        Assert.Equal(HttpStatusCode.NoContent, secondUnlinkResponse.StatusCode);
        var manualHistoryAfterUnlink = await LoadHistoryAsync(client, manualLinkId);
        Assert.Equal(
            ["manual_linked", "unlinked"],
            manualHistoryAfterUnlink.Select(entry => entry.GetProperty("action").GetString()));
    }

    [Fact]
    public async Task CreateLink_ValidationConflictsAndNotFound()
    {
        var suffix = NewSuffix();
        var wb1 = await AddProductAsync(Marketplace.Wb, $"LNK-A-{suffix}", null);
        var wb2 = await AddProductAsync(Marketplace.Wb, $"LNK-B-{suffix}", null);
        var ozon1 = await AddProductAsync(Marketplace.Ozon, $"LNK-A-{suffix}", null);
        var ozon2 = await AddProductAsync(Marketplace.Ozon, $"LNK-B-{suffix}", null);
        using var client = await Ozon.OzonTestApi.CreateAuthorizedClientAsync(factory);

        using var createdResponse = await client.PostAsJsonAsync(
            "/api/v1/catalog/links",
            new { wbProductId = wb1.Id, ozonProductId = ozon1.Id });
        Assert.Equal(HttpStatusCode.Created, createdResponse.StatusCode);

        using var wbConflict = await client.PostAsJsonAsync(
            "/api/v1/catalog/links",
            new { wbProductId = wb1.Id, ozonProductId = ozon2.Id });
        Assert.Equal(HttpStatusCode.Conflict, wbConflict.StatusCode);
        Assert.Equal("application/problem+json", wbConflict.Content.Headers.ContentType?.MediaType);

        using var ozonConflict = await client.PostAsJsonAsync(
            "/api/v1/catalog/links",
            new { wbProductId = wb2.Id, ozonProductId = ozon1.Id });
        Assert.Equal(HttpStatusCode.Conflict, ozonConflict.StatusCode);
        Assert.Equal("application/problem+json", ozonConflict.Content.Headers.ContentType?.MediaType);

        using var invalidPair = await client.PostAsJsonAsync(
            "/api/v1/catalog/links",
            new { wbProductId = wb1.Id, ozonProductId = wb2.Id });
        Assert.Equal(HttpStatusCode.BadRequest, invalidPair.StatusCode);
        Assert.Equal("application/problem+json", invalidPair.Content.Headers.ContentType?.MediaType);

        using var missingProduct = await client.PostAsJsonAsync(
            "/api/v1/catalog/links",
            new { wbProductId = wb1.Id, ozonProductId = Guid.CreateVersion7() });
        Assert.Equal(HttpStatusCode.NotFound, missingProduct.StatusCode);

        var missingId = Guid.CreateVersion7();
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/catalog/links/{missingId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/catalog/links/{missingId}/history")).StatusCode);
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await client.PostAsync($"/api/v1/catalog/links/{missingId}/confirm", content: null)).StatusCode);
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await client.DeleteAsync($"/api/v1/catalog/links/{missingId}")).StatusCode);

        using var badStatus = await client.GetAsync("/api/v1/catalog/links?status=bogus");
        Assert.Equal(HttpStatusCode.BadRequest, badStatus.StatusCode);
        Assert.Equal("application/problem+json", badStatus.Content.Headers.ContentType?.MediaType);

        using var unmatchedResponse = await client.GetAsync("/api/v1/catalog/unmatched");
        using var unmatchedBody = JsonDocument.Parse(await unmatchedResponse.Content.ReadAsStringAsync());
        var unmatchedWb = IdsOf(unmatchedBody.RootElement.GetProperty("wb"));
        var unmatchedOzon = IdsOf(unmatchedBody.RootElement.GetProperty("ozon"));
        Assert.DoesNotContain(wb1.Id, unmatchedWb);
        Assert.DoesNotContain(ozon1.Id, unmatchedOzon);
        Assert.Contains(wb2.Id, unmatchedWb);
        Assert.Contains(ozon2.Id, unmatchedOzon);
    }

    [Fact]
    public async Task ProductLinks_ActivePartialUniqueIndex_RejectsSecondActiveLinkForSameProduct()
    {
        var suffix = NewSuffix();
        var wb = await AddProductAsync(Marketplace.Wb, $"UNIQ-{suffix}", null);
        var ozon1 = await AddProductAsync(Marketplace.Ozon, $"UNIQ-1-{suffix}", null);
        var ozon2 = await AddProductAsync(Marketplace.Ozon, $"UNIQ-2-{suffix}", null);
        var now = DateTimeOffset.UtcNow;

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var workspaceId = await TestWorkspaces.GetDevWorkspaceIdAsync(factory);
            scope.ServiceProvider.GetRequiredService<IWorkspaceContext>().EnterSystem(workspaceId);
            var first = ProductLink.CreateManual(wb.Id, ozon1.Id, now);
            db.ProductLinks.Add(first);
            await db.SaveChangesAsync();

            var second = ProductLink.CreateManual(wb.Id, ozon2.Id, now.AddMinutes(1));
            db.ProductLinks.Add(second);
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            db.Entry(second).State = EntityState.Detached;

            first.Unlink(now.AddMinutes(2));
            await db.SaveChangesAsync();

            var replacement = ProductLink.CreateManual(wb.Id, ozon2.Id, now.AddMinutes(3));
            db.ProductLinks.Add(replacement);
            await db.SaveChangesAsync();
        }
    }

    private static string NewSuffix() => Guid.NewGuid().ToString("N")[..8];

    private async Task<Product> AddProductAsync(
        Marketplace marketplace,
        string? vendorCode,
        string? barcode)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTimeOffset.UtcNow;
        var account = Account.Create(
            marketplace,
            $"test-{Guid.NewGuid():N}",
            now,
            workspaceId: await TestWorkspaces.GetDevWorkspaceIdAsync(factory));
        db.Accounts.Add(account);
        var product = Product.Create(
            account.Id,
            marketplace,
            $"test-{Guid.NewGuid():N}",
            vendorCode,
            barcode is null ? null : [barcode],
            "Test product",
            "Test brand",
            "Test category",
            now);
        db.Products.Add(product);
        await db.SaveChangesAsync();
        return product;
    }

    private static async Task<Guid> GetDevUserIdAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/api/v1/me");
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("id").GetGuid();
    }

    private static async Task<List<JsonElement>> LoadLinksAsync(HttpClient client, string query = "")
    {
        var url = string.IsNullOrEmpty(query)
            ? "/api/v1/catalog/links"
            : $"/api/v1/catalog/links?{query}";
        using var response = await client.GetAsync(url);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.EnumerateArray().Select(element => element.Clone()).ToList();
    }

    private static async Task<JsonElement> GetLinkAsync(HttpClient client, Guid linkId)
    {
        using var response = await client.GetAsync($"/api/v1/catalog/links/{linkId}");
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    private static async Task<JsonElement?> FindLinkAsync(
        HttpClient client,
        Guid wbProductId,
        Guid ozonProductId,
        string status)
    {
        var links = await LoadLinksAsync(client, $"status={status}");
        var match = links.FirstOrDefault(link =>
            link.GetProperty("wbProduct").GetProperty("id").GetGuid() == wbProductId
            && link.GetProperty("ozonProduct").GetProperty("id").GetGuid() == ozonProductId);
        return match.ValueKind == JsonValueKind.Undefined ? null : match;
    }

    private static JsonElement? FindLink(
        IReadOnlyList<JsonElement> links,
        Guid wbProductId,
        Guid ozonProductId)
    {
        var match = links.FirstOrDefault(link =>
            link.GetProperty("wbProduct").GetProperty("id").GetGuid() == wbProductId
            && link.GetProperty("ozonProduct").GetProperty("id").GetGuid() == ozonProductId);
        return match.ValueKind == JsonValueKind.Undefined ? null : match;
    }

    private static async Task<List<JsonElement>> LoadHistoryAsync(HttpClient client, Guid linkId)
    {
        using var response = await client.GetAsync($"/api/v1/catalog/links/{linkId}/history");
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.EnumerateArray().Select(element => element.Clone()).ToList();
    }

    private static HashSet<Guid> IdsOf(JsonElement products)
        => products.EnumerateArray().Select(product => product.GetProperty("id").GetGuid()).ToHashSet();
}
