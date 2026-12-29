using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MpAnalytics.Infrastructure.Persistence;

namespace MpAnalytics.IntegrationTests.Audit;

[Collection(ApiTestGroup.Name)]
public sealed class AuditLogTests(ApiFactory factory)
{
    private const string CorrelationHeader = "X-Correlation-Id";

    [Fact]
    public async Task DevAuth_RecordsAuditEntryWithCorrelationId_AndListReturnsIt()
    {
        var correlationId = $"audit-{Guid.NewGuid():N}";
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/dev");
        request.Headers.Add(CorrelationHeader, correlationId);

        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            correlationId,
            Assert.Single(response.Headers.GetValues(CorrelationHeader)));

        using var authBody = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var accessToken = authBody.RootElement.GetProperty("accessToken").GetString();
        var userId = authBody.RootElement.GetProperty("user").GetProperty("id").GetGuid();
        Assert.False(string.IsNullOrWhiteSpace(accessToken));
        var workspaceId = await Wb.WbTestApi.GetPrimaryWorkspaceIdAsync(client, accessToken!);
        client.DefaultRequestHeaders.Add("X-Workspace-Id", workspaceId.ToString());

        using var listRequest = CreateAuthorizedGet("/api/v1/audit?limit=50", accessToken!);
        using var listResponse = await client.SendAsync(listRequest);
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);

        using var listBody = JsonDocument.Parse(await listResponse.Content.ReadAsStringAsync());
        Assert.DoesNotContain(
            listBody.RootElement.EnumerateArray(),
            candidate => candidate.GetProperty("correlationId").GetString() == correlationId);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var entry = await db.AuditLogEntries
            .AsNoTracking()
            .SingleAsync(candidate =>
                candidate.Action == "auth.dev.succeeded"
                && candidate.CorrelationId == correlationId);
        Assert.Equal(userId, entry.ActorUserId);
        Assert.Null(entry.WorkspaceId);
        Assert.Null(entry.Details);
    }

    [Fact]
    public async Task RejectedTelegramAuth_IsAuditedWithoutActorOrSecrets()
    {
        var correlationId = $"reject-{Guid.NewGuid():N}";
        const string rawInitData = "not-a-valid-init-data-marker";
        using var client = factory.CreateClient();
        using var telegramRequest = new HttpRequestMessage(
            HttpMethod.Post,
            "/api/v1/auth/telegram")
        {
            Content = JsonContent.Create(new { initData = rawInitData }),
        };
        telegramRequest.Headers.Add(CorrelationHeader, correlationId);

        using var telegramResponse = await client.SendAsync(telegramRequest);
        Assert.Equal(HttpStatusCode.Unauthorized, telegramResponse.StatusCode);

        var accessToken = await SignInAsDevAsync(client);
        using var listRequest = CreateAuthorizedGet("/api/v1/audit?limit=50", accessToken);
        using var listResponse = await client.SendAsync(listRequest);
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);

        using var listBody = JsonDocument.Parse(await listResponse.Content.ReadAsStringAsync());
        Assert.DoesNotContain(
            listBody.RootElement.EnumerateArray(),
            candidate => candidate.GetProperty("correlationId").GetString() == correlationId);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var entry = await db.AuditLogEntries
            .AsNoTracking()
            .SingleAsync(candidate =>
                candidate.Action == "auth.telegram.rejected"
                && candidate.CorrelationId == correlationId);
        Assert.Null(entry.ActorUserId);
        Assert.Null(entry.WorkspaceId);
        Assert.False(string.IsNullOrWhiteSpace(entry.Details));
        Assert.DoesNotContain(rawInitData, entry.Details, StringComparison.Ordinal);
        _ = accessToken;
    }

    [Fact]
    public async Task CostUpdate_IsAudited_AndAuditEndpointRequiresAuthorization()
    {
        using var anonymousClient = factory.CreateClient();
        using var unauthorized = await anonymousClient.GetAsync("/api/v1/audit");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);

        var sku = $"audit-sku-{Guid.NewGuid():N}"[..24];
        var correlationId = $"cost-{Guid.NewGuid():N}";
        using var client = factory.CreateClient();
        var accessToken = await SignInAsDevAsync(client);

        using var putRequest = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/costs/{sku}")
        {
            Content = JsonContent.Create(new
            {
                cost = 42m,
                packagingCost = 5m,
                otherCosts = 1m,
            }),
        };
        putRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        putRequest.Headers.Add(CorrelationHeader, correlationId);
        using var putResponse = await client.SendAsync(putRequest);
        Assert.Equal(HttpStatusCode.OK, putResponse.StatusCode);
        using var costBody = JsonDocument.Parse(await putResponse.Content.ReadAsStringAsync());
        var normalizedSku = costBody.RootElement.GetProperty("sku").GetString();

        using var listRequest = CreateAuthorizedGet("/api/v1/audit?limit=50", accessToken);
        using var listResponse = await client.SendAsync(listRequest);
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        using var listBody = JsonDocument.Parse(await listResponse.Content.ReadAsStringAsync());
        var entry = listBody.RootElement
            .EnumerateArray()
            .Single(candidate =>
                candidate.GetProperty("action").GetString() == "costs.updated"
                && candidate.GetProperty("correlationId").GetString() == correlationId);
        Assert.NotEqual(JsonValueKind.Null, entry.GetProperty("actorUserId").ValueKind);
        Assert.Equal(normalizedSku, entry.GetProperty("entityId").GetString());

        using var badLimitRequest = CreateAuthorizedGet("/api/v1/audit?limit=0", accessToken);
        using var badLimitResponse = await client.SendAsync(badLimitRequest);
        Assert.Equal(HttpStatusCode.BadRequest, badLimitResponse.StatusCode);
        Assert.Equal(
            "application/problem+json",
            badLimitResponse.Content.Headers.ContentType?.MediaType);
    }

    private static HttpRequestMessage CreateAuthorizedGet(string path, string accessToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return request;
    }

    private static async Task<string> SignInAsDevAsync(HttpClient client)
    {
        using var response = await client.PostAsync("/api/v1/auth/dev", content: null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var accessToken = body.RootElement.GetProperty("accessToken").GetString()!;
        var workspaceId = await Wb.WbTestApi.GetPrimaryWorkspaceIdAsync(client, accessToken);
        client.DefaultRequestHeaders.Remove("X-Workspace-Id");
        client.DefaultRequestHeaders.Add("X-Workspace-Id", workspaceId.ToString());
        return accessToken;
    }
}
