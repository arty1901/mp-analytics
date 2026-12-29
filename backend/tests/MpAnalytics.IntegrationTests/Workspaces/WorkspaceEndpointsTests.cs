using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MpAnalytics.Contracts.Workspaces;
using MpAnalytics.Core.Auth;
using MpAnalytics.Core.Storage;
using MpAnalytics.Core.Workspaces;
using MpAnalytics.Infrastructure.Persistence;
using MpAnalytics.Infrastructure.Workspaces;

namespace MpAnalytics.IntegrationTests.Workspaces;

[Collection(ApiTestGroup.Name)]
public sealed class WorkspaceEndpointsTests(ApiFactory factory)
{
    private const string WorkspaceHeader = "X-Workspace-Id";

    [Fact]
    public async Task TelegramLogin_CreatesPersonalWorkspace_AndMeListsIt()
    {
        using var client = factory.CreateClient();
        var user = await SignInWithTelegramAsync(client, "personal");

        var me = await GetMeAsync(client, user.Token);
        var workspace = Assert.Single(me.Workspaces);
        Assert.Equal(user.PersonalWorkspaceId, workspace.WorkspaceId);
        Assert.Equal(Workspace.DefaultPersonalName, workspace.Name);
        Assert.Equal("owner", workspace.Role);

        var secondToken = await SignInAgainAsync(client, user);
        var meAgain = await GetMeAsync(client, secondToken);
        Assert.Single(meAgain.Workspaces);
    }

    [Fact]
    public async Task DomainEndpoint_RequiresWorkspaceHeader_AndRejectsForeignWorkspace()
    {
        using var ownerClient = factory.CreateClient();
        using var otherClient = factory.CreateClient();
        var owner = await SignInWithTelegramAsync(ownerClient, "header_owner");
        var other = await SignInWithTelegramAsync(otherClient, "header_other");

        var missing = await SendAsync(
            ownerClient,
            HttpMethod.Get,
            "/api/v1/costs",
            owner.Token);
        await AssertProblemAsync(missing, HttpStatusCode.BadRequest, "workspace_required");

        var random = await SendAsync(
            ownerClient,
            HttpMethod.Get,
            "/api/v1/costs",
            owner.Token,
            Guid.NewGuid());
        await AssertProblemAsync(random, HttpStatusCode.NotFound, "workspace_not_found");

        var foreign = await SendAsync(
            ownerClient,
            HttpMethod.Get,
            "/api/v1/costs",
            owner.Token,
            other.PersonalWorkspaceId);
        await AssertProblemAsync(foreign, HttpStatusCode.NotFound, "workspace_not_found");

        using var allowed = await SendAsync(
            ownerClient,
            HttpMethod.Get,
            "/api/v1/costs",
            owner.Token,
            owner.PersonalWorkspaceId);
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
    }

    [Fact]
    public async Task WorkspaceRoles_EnforceViewerEditorAdminOwnerMatrix()
    {
        using var ownerClient = factory.CreateClient();
        using var memberClient = factory.CreateClient();
        var owner = await SignInWithTelegramAsync(ownerClient, "role_owner");
        var member = await SignInWithTelegramAsync(memberClient, "role_member");

        using var createResponse = await SendAsync(
            ownerClient,
            HttpMethod.Post,
            "/api/v1/workspaces",
            owner.Token,
            content: JsonContent.Create(new { name = "Команда" }));
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var workspace = await createResponse.Content.ReadFromJsonAsync<WorkspaceResponse>();
        Assert.NotNull(workspace);
        Assert.Equal("owner", workspace.Role);

        using var addViewer = await SendAsync(
            ownerClient,
            HttpMethod.Post,
            $"/api/v1/workspaces/{workspace.Id}/members",
            owner.Token,
            content: JsonContent.Create(new
            {
                username = member.Username,
                role = "viewer",
            }));
        Assert.Equal(HttpStatusCode.NoContent, addViewer.StatusCode);

        var sku = $"role-sku-{Guid.NewGuid():N}"[..24];
        using var viewerPut = await SendAsync(
            memberClient,
            HttpMethod.Put,
            $"/api/v1/costs/{sku}",
            member.Token,
            workspace.Id,
            JsonContent.Create(new { cost = 10m }));
        await AssertProblemAsync(viewerPut, HttpStatusCode.Forbidden, "workspace_forbidden");

        using var viewerGet = await SendAsync(
            memberClient,
            HttpMethod.Get,
            "/api/v1/costs",
            member.Token,
            workspace.Id);
        Assert.Equal(HttpStatusCode.OK, viewerGet.StatusCode);

        using var editorRename = await SendAsync(
            memberClient,
            HttpMethod.Patch,
            $"/api/v1/workspaces/{workspace.Id}",
            member.Token,
            content: JsonContent.Create(new { name = "Нельзя" }));
        Assert.Equal(HttpStatusCode.Forbidden, editorRename.StatusCode);

        using var promoteEditor = await SendAsync(
            ownerClient,
            HttpMethod.Patch,
            $"/api/v1/workspaces/{workspace.Id}/members/{member.Id}",
            owner.Token,
            content: JsonContent.Create(new { role = "editor" }));
        Assert.Equal(HttpStatusCode.NoContent, promoteEditor.StatusCode);

        using var editorPut = await SendAsync(
            memberClient,
            HttpMethod.Put,
            $"/api/v1/costs/{sku}",
            member.Token,
            workspace.Id,
            JsonContent.Create(new { cost = 10m }));
        Assert.Equal(HttpStatusCode.OK, editorPut.StatusCode);

        using var editorListMembers = await SendAsync(
            memberClient,
            HttpMethod.Get,
            $"/api/v1/workspaces/{workspace.Id}/members",
            member.Token);
        Assert.Equal(HttpStatusCode.OK, editorListMembers.StatusCode);

        using var editorAddMember = await SendAsync(
            memberClient,
            HttpMethod.Post,
            $"/api/v1/workspaces/{workspace.Id}/members",
            member.Token,
            content: JsonContent.Create(new
            {
                username = owner.Username,
                role = "viewer",
            }));
        Assert.Equal(HttpStatusCode.Forbidden, editorAddMember.StatusCode);

        using var promoteAdmin = await SendAsync(
            ownerClient,
            HttpMethod.Patch,
            $"/api/v1/workspaces/{workspace.Id}/members/{member.Id}",
            owner.Token,
            content: JsonContent.Create(new { role = "admin" }));
        Assert.Equal(HttpStatusCode.NoContent, promoteAdmin.StatusCode);

        using var extraClient = factory.CreateClient();
        var extra = await SignInWithTelegramAsync(extraClient, "role_extra");
        using var adminAddsAdmin = await SendAsync(
            memberClient,
            HttpMethod.Post,
            $"/api/v1/workspaces/{workspace.Id}/members",
            member.Token,
            content: JsonContent.Create(new
            {
                username = extra.Username,
                role = "admin",
            }));
        Assert.Equal(HttpStatusCode.Forbidden, adminAddsAdmin.StatusCode);

        using var adminAddsViewer = await SendAsync(
            memberClient,
            HttpMethod.Post,
            $"/api/v1/workspaces/{workspace.Id}/members",
            member.Token,
            content: JsonContent.Create(new
            {
                username = extra.Username,
                role = "viewer",
            }));
        Assert.Equal(HttpStatusCode.NoContent, adminAddsViewer.StatusCode);
    }

    [Fact]
    public async Task LastOwner_CannotLeaveOrBeDemoted_AndOwnershipCanBeTransferred()
    {
        using var ownerClient = factory.CreateClient();
        using var memberClient = factory.CreateClient();
        var owner = await SignInWithTelegramAsync(ownerClient, "last_owner");
        var member = await SignInWithTelegramAsync(memberClient, "next_owner");

        using var createResponse = await SendAsync(
            ownerClient,
            HttpMethod.Post,
            "/api/v1/workspaces",
            owner.Token,
            content: JsonContent.Create(new { name = "Владение" }));
        var workspace = await createResponse.Content.ReadFromJsonAsync<WorkspaceResponse>();
        Assert.NotNull(workspace);

        using var addMember = await SendAsync(
            ownerClient,
            HttpMethod.Post,
            $"/api/v1/workspaces/{workspace.Id}/members",
            owner.Token,
            content: JsonContent.Create(new
            {
                username = member.Username,
                role = "admin",
            }));
        Assert.Equal(HttpStatusCode.NoContent, addMember.StatusCode);

        using var leave = await SendAsync(
            ownerClient,
            HttpMethod.Post,
            $"/api/v1/workspaces/{workspace.Id}/leave",
            owner.Token);
        Assert.Equal(HttpStatusCode.Conflict, leave.StatusCode);

        using var demoteSelf = await SendAsync(
            ownerClient,
            HttpMethod.Patch,
            $"/api/v1/workspaces/{workspace.Id}/members/{owner.Id}",
            owner.Token,
            content: JsonContent.Create(new { role = "admin" }));
        Assert.Equal(HttpStatusCode.Conflict, demoteSelf.StatusCode);

        using var removeSelf = await SendAsync(
            ownerClient,
            HttpMethod.Delete,
            $"/api/v1/workspaces/{workspace.Id}/members/{owner.Id}",
            owner.Token);
        Assert.Equal(HttpStatusCode.BadRequest, removeSelf.StatusCode);

        using var transfer = await SendAsync(
            ownerClient,
            HttpMethod.Post,
            $"/api/v1/workspaces/{workspace.Id}/transfer-ownership",
            owner.Token,
            content: JsonContent.Create(new { userId = member.Id }));
        Assert.Equal(HttpStatusCode.NoContent, transfer.StatusCode);

        using var membersResponse = await SendAsync(
            ownerClient,
            HttpMethod.Get,
            $"/api/v1/workspaces/{workspace.Id}/members",
            owner.Token);
        Assert.Equal(HttpStatusCode.OK, membersResponse.StatusCode);
        var members = await membersResponse.Content.ReadFromJsonAsync<List<WorkspaceMemberResponse>>();
        Assert.NotNull(members);
        Assert.Equal("admin", members.Single(m => m.UserId == owner.Id).Role);
        Assert.Equal("owner", members.Single(m => m.UserId == member.Id).Role);

        using var oldOwnerLeave = await SendAsync(
            ownerClient,
            HttpMethod.Post,
            $"/api/v1/workspaces/{workspace.Id}/leave",
            owner.Token);
        Assert.Equal(HttpStatusCode.NoContent, oldOwnerLeave.StatusCode);
    }

    [Fact]
    public async Task Costs_AreIsolatedBetweenWorkspaces()
    {
        using var firstClient = factory.CreateClient();
        using var secondClient = factory.CreateClient();
        var first = await SignInWithTelegramAsync(firstClient, "isolated_first");
        var second = await SignInWithTelegramAsync(secondClient, "isolated_second");
        var sku = $"iso-sku-{Guid.NewGuid():N}"[..24];

        using var setCost = await SendAsync(
            firstClient,
            HttpMethod.Put,
            $"/api/v1/costs/{sku}",
            first.Token,
            first.PersonalWorkspaceId,
            JsonContent.Create(new { cost = 77m }));
        Assert.Equal(HttpStatusCode.OK, setCost.StatusCode);

        using var firstRead = await SendAsync(
            firstClient,
            HttpMethod.Get,
            $"/api/v1/costs/{sku}",
            first.Token,
            first.PersonalWorkspaceId);
        Assert.Equal(HttpStatusCode.OK, firstRead.StatusCode);

        using var secondRead = await SendAsync(
            secondClient,
            HttpMethod.Get,
            $"/api/v1/costs/{sku}",
            second.Token,
            second.PersonalWorkspaceId);
        Assert.Equal(HttpStatusCode.NotFound, secondRead.StatusCode);

        using var secondSetSameSku = await SendAsync(
            secondClient,
            HttpMethod.Put,
            $"/api/v1/costs/{sku}",
            second.Token,
            second.PersonalWorkspaceId,
            JsonContent.Create(new { cost = 12m }));
        Assert.Equal(HttpStatusCode.OK, secondSetSameSku.StatusCode);
    }

    [Fact]
    public async Task WorkspaceManagement_WorksWithoutWorkspaceHeader()
    {
        using var client = factory.CreateClient();
        var user = await SignInWithTelegramAsync(client, "no_header");

        using var list = await SendAsync(
            client,
            HttpMethod.Get,
            "/api/v1/workspaces",
            user.Token);
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        var workspaces = await list.Content.ReadFromJsonAsync<List<WorkspaceMembershipResponse>>();
        Assert.NotNull(workspaces);
        Assert.Contains(workspaces, item => item.WorkspaceId == user.PersonalWorkspaceId);

        using var get = await SendAsync(
            client,
            HttpMethod.Get,
            $"/api/v1/workspaces/{user.PersonalWorkspaceId}",
            user.Token);
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);

        using var rename = await SendAsync(
            client,
            HttpMethod.Patch,
            $"/api/v1/workspaces/{user.PersonalWorkspaceId}",
            user.Token,
            content: JsonContent.Create(new { name = "Новое имя" }));
        Assert.Equal(HttpStatusCode.OK, rename.StatusCode);
        var renamed = await rename.Content.ReadFromJsonAsync<WorkspaceResponse>();
        Assert.Equal("Новое имя", renamed?.Name);
    }

    [Fact]
    public async Task DeleteWorkspace_RequiresNameConfirmation_RevokesAccessAndDeletesStorageAndData()
    {
        using var client = factory.CreateClient();
        var owner = await SignInWithTelegramAsync(client, "delete_owner");

        using var createResponse = await SendAsync(
            client,
            HttpMethod.Post,
            "/api/v1/workspaces",
            owner.Token,
            content: JsonContent.Create(new { name = "Удаляемое" }));
        var workspace = await createResponse.Content.ReadFromJsonAsync<WorkspaceResponse>();
        Assert.NotNull(workspace);

        using var setCost = await SendAsync(
            client,
            HttpMethod.Put,
            "/api/v1/costs/DEL-SKU-01",
            owner.Token,
            workspace.Id,
            JsonContent.Create(new { cost = 10m }));
        Assert.Equal(HttpStatusCode.OK, setCost.StatusCode);

        using var setToken = await SendAsync(
            client,
            HttpMethod.Put,
            "/api/v1/settings/wb/token",
            owner.Token,
            workspace.Id,
            JsonContent.Create(new { token = "delete-workspace-token" }));
        Assert.Equal(HttpStatusCode.OK, setToken.StatusCode);

        var storage = factory.Services.GetRequiredService<IFileStorage>();
        var workspaceObjectKey = $"workspaces/{workspace.Id:D}/reports/test/object.xlsx";
        await storage.PutAsync(
            workspaceObjectKey,
            new byte[] { 1, 2, 3 },
            "application/octet-stream",
            CancellationToken.None);

        using var wrongConfirmation = await SendAsync(
            client,
            HttpMethod.Delete,
            $"/api/v1/workspaces/{workspace.Id}",
            owner.Token,
            content: JsonContent.Create(new { confirmation = "Не то имя" }));
        Assert.Equal(HttpStatusCode.BadRequest, wrongConfirmation.StatusCode);

        using var stillActive = await SendAsync(
            client,
            HttpMethod.Get,
            "/api/v1/costs/DEL-SKU-01",
            owner.Token,
            workspace.Id);
        Assert.Equal(HttpStatusCode.OK, stillActive.StatusCode);

        using var deleteResponse = await SendAsync(
            client,
            HttpMethod.Delete,
            $"/api/v1/workspaces/{workspace.Id}",
            owner.Token,
            content: JsonContent.Create(new { confirmation = "Удаляемое" }));
        Assert.Equal(HttpStatusCode.Accepted, deleteResponse.StatusCode);

        using var getDeleted = await SendAsync(
            client,
            HttpMethod.Get,
            $"/api/v1/workspaces/{workspace.Id}",
            owner.Token);
        Assert.Equal(HttpStatusCode.NotFound, getDeleted.StatusCode);

        using var domainAfterDelete = await SendAsync(
            client,
            HttpMethod.Get,
            "/api/v1/costs/DEL-SKU-01",
            owner.Token,
            workspace.Id);
        Assert.Equal(HttpStatusCode.NotFound, domainAfterDelete.StatusCode);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var pending = await db.Workspaces
                .AsNoTracking()
                .SingleAsync(candidate => candidate.Id == workspace.Id);
            Assert.NotNull(pending.DeletedAt);

            var auditRows = await db.AuditLogEntries
                .AsNoTracking()
                .CountAsync(entry => entry.WorkspaceId == workspace.Id);
            Assert.True(auditRows > 0);

            var deletionService = scope.ServiceProvider.GetRequiredService<WorkspaceDeletionService>();
            Assert.True(await deletionService.DeleteAsync(workspace.Id, CancellationToken.None));
            Assert.False(await deletionService.DeleteAsync(workspace.Id, CancellationToken.None));
        }

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.False(await db.Workspaces.AnyAsync(candidate => candidate.Id == workspace.Id));
            Assert.False(await db.Accounts.AnyAsync(account => account.WorkspaceId == workspace.Id));
            Assert.False(await db.CostHistories.AnyAsync(cost => cost.WorkspaceId == workspace.Id));
            Assert.True(await db.AuditLogEntries.AnyAsync(entry => entry.WorkspaceId == workspace.Id));
        }

        Assert.Null(await storage.GetAsync(workspaceObjectKey, CancellationToken.None));
    }

    private async Task<SignedInUser> SignInWithTelegramAsync(HttpClient client, string prefix)
    {
        var username = $"{prefix}_{Guid.NewGuid():N}"[..24];
        var telegramUserId = Bot.BotTestApi.NextUserId();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.AllowedUsers.Add(AllowedUser.Create(
                username,
                telegramUserId,
                DateTimeOffset.UtcNow));
            await db.SaveChangesAsync();
        }

        using var response = await client.PostAsJsonAsync(
            "/api/v1/auth/telegram",
            new
            {
                initData = TelegramInitData.Create(
                    telegramUserId,
                    username,
                    DateTimeOffset.UtcNow.AddMinutes(-1)),
            });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = body.RootElement;
        var token = root.GetProperty("accessToken").GetString();
        var userId = root.GetProperty("user").GetProperty("id").GetGuid();
        Assert.False(string.IsNullOrWhiteSpace(token));

        var me = await GetMeAsync(client, token!);
        var personalWorkspaceId = Assert.Single(me.Workspaces).WorkspaceId;
        return new SignedInUser(
            userId,
            username,
            telegramUserId,
            token!,
            personalWorkspaceId);
    }

    private static async Task<string> SignInAgainAsync(HttpClient client, SignedInUser user)
    {
        using var response = await client.PostAsJsonAsync(
            "/api/v1/auth/telegram",
            new
            {
                initData = TelegramInitData.Create(
                    user.TelegramUserId,
                    user.Username,
                    DateTimeOffset.UtcNow.AddMinutes(-1)),
            });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var token = body.RootElement.GetProperty("accessToken").GetString();
        Assert.False(string.IsNullOrWhiteSpace(token));
        return token!;
    }

    private static async Task<MeResponse> GetMeAsync(HttpClient client, string token)
    {
        using var response = await SendAsync(client, HttpMethod.Get, "/api/v1/me", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var me = await response.Content.ReadFromJsonAsync<MeResponse>();
        return Assert.IsType<MeResponse>(me);
    }

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client,
        HttpMethod method,
        string path,
        string token,
        Guid? workspaceId = null,
        HttpContent? content = null)
    {
        using var request = new HttpRequestMessage(method, path)
        {
            Content = content,
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (workspaceId is not null)
        {
            request.Headers.Add(WorkspaceHeader, workspaceId.Value.ToString());
        }

        return await client.SendAsync(request);
    }

    private static async Task AssertProblemAsync(
        HttpResponseMessage response,
        HttpStatusCode expectedStatus,
        string expectedCode)
    {
        using (response)
        {
            Assert.Equal(expectedStatus, response.StatusCode);
            var body = await response.Content.ReadAsStringAsync();
            using var document = JsonDocument.Parse(body);
            Assert.Equal(
                expectedCode,
                document.RootElement.GetProperty("code").GetString());
        }
    }

    private sealed record SignedInUser(
        Guid Id,
        string Username,
        long TelegramUserId,
        string Token,
        Guid PersonalWorkspaceId);
}
