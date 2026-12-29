using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MpAnalytics.Core.Auth;
using MpAnalytics.Core.Reports;
using MpAnalytics.Core.Workspaces;
using MpAnalytics.Infrastructure.Persistence;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;

namespace MpAnalytics.IntegrationTests.Bot;

internal static class BotTestApi
{
    internal const string SecretHeaderName = "X-Telegram-Bot-Api-Secret-Token";

    private static long nextUserId;
    private static long nextChatId;
    private static long nextUpdateId;

    internal static long NextUserId() => 8_100_000_000L + Interlocked.Increment(ref nextUserId);

    internal static long NextChatId() => 9_100_000_000L + Interlocked.Increment(ref nextChatId);

    internal static long NextUpdateId() => 100_000L + Interlocked.Increment(ref nextUpdateId);

    internal static string MethodPath(string method) => $"/bot{TestConfiguration.BotToken}/{method}";

    internal static void ResetTelegramApi(WireMockServer server)
    {
        server.Reset();
        server.ResetLogEntries();
    }

    internal static void MapSuccess(WireMockServer server, long chatId)
    {
        var body = JsonSerializer.Serialize(new
        {
            ok = true,
            result = new
            {
                message_id = 1,
                date = 1_700_000_000,
                chat = new { id = chatId, type = "private" },
            },
        });
        MapResponse(server, "sendMessage", 200, body);
        MapResponse(server, "sendDocument", 200, body);
    }

    internal static void MapFailure(WireMockServer server, string method, int statusCode)
    {
        var body = JsonSerializer.Serialize(new
        {
            ok = false,
            error_code = statusCode,
            description = "Internal Server Error",
        });
        MapResponse(server, method, statusCode, body);
    }

    internal static object MessageUpdate(long chatId, long userId, string? text, long? updateId = null)
        => new
        {
            update_id = updateId ?? NextUpdateId(),
            message = new
            {
                message_id = 1,
                date = 1_700_000_000,
                chat = new { id = chatId, type = "private" },
                from = new { id = userId, is_bot = false, first_name = "Test" },
                text,
            },
        };

    internal static Task<HttpResponseMessage> PostUpdateAsync(
        HttpClient client,
        object payload,
        string? secret = TestConfiguration.WebhookSecret)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/telegram/webhook")
        {
            Content = JsonContent.Create(payload),
        };
        if (secret is not null)
        {
            request.Headers.Add(SecretHeaderName, secret);
        }

        return client.SendAsync(request);
    }

    internal static async Task<AllowedUser> AddAllowedUserAsync(
        ApiFactory factory,
        long telegramUserId,
        bool isActive = true)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTimeOffset.UtcNow;
        var user = AllowedUser.Create(
            $"bot_test_{Guid.NewGuid():N}",
            telegramUserId,
            now,
            isActive);
        db.AllowedUsers.Add(user);
        var workspace = Workspace.Create(Workspace.DefaultPersonalName, user.Id, now);
        db.Workspaces.Add(workspace);
        db.WorkspaceMembers.Add(WorkspaceMember.Create(
            workspace.Id,
            user.Id,
            WorkspaceRole.Owner,
            user.Id,
            now));
        await db.SaveChangesAsync();
        return user;
    }

    internal static async Task WaitUntilAsync(
        Func<bool> condition,
        string failureMessage,
        TimeSpan? timeout = null)
    {
        var deadline = DateTimeOffset.UtcNow + (timeout ?? TimeSpan.FromSeconds(20));
        while (DateTimeOffset.UtcNow < deadline)
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException(failureMessage);
    }

    internal static async Task<ReportJob> WaitForReportAsync(
        ApiFactory factory,
        long chatId,
        Func<ReportJob, bool> predicate,
        string failureMessage,
        TimeSpan? timeout = null)
    {
        var deadline = DateTimeOffset.UtcNow + (timeout ?? TimeSpan.FromSeconds(30));
        while (DateTimeOffset.UtcNow < deadline)
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var job = await db.ReportJobs
                .AsNoTracking()
                .Where(candidate => candidate.NotifyChatId == chatId)
                .OrderByDescending(candidate => candidate.CreatedAt)
                .FirstOrDefaultAsync();
            if (job is not null && predicate(job))
            {
                return job;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException(failureMessage);
    }

    private static void MapResponse(
        WireMockServer server,
        string method,
        int statusCode,
        string body)
    {
        server
            .Given(Request.Create().WithPath(MethodPath(method)).UsingPost())
            .RespondWith(Response.Create()
                .WithStatusCode(statusCode)
                .WithHeader("Content-Type", "application/json")
                .WithBody(body));
    }
}
