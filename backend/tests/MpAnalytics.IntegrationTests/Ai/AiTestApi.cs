using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using MpAnalytics.IntegrationTests.Bot;

namespace MpAnalytics.IntegrationTests.Ai;

internal static class AiTestApi
{
    internal sealed class AuthorizedClient(HttpClient client, Guid userId, string accessToken) : IDisposable
    {
        public HttpClient Client { get; } = client;

        public Guid UserId { get; } = userId;

        public string AccessToken { get; } = accessToken;

        public void Dispose() => Client.Dispose();
    }

    internal static async Task<AuthorizedClient> CreateAuthorizedClientAsync(
        ApiFactory factory,
        WebApplicationFactory<Program>? host = null)
    {
        var telegramUserId = BotTestApi.NextUserId();
        var allowed = await BotTestApi.AddAllowedUserAsync(factory, telegramUserId);
        var client = (host ?? factory).CreateClient();
        var initData = TelegramInitData.Create(
            telegramUserId,
            allowed.Username,
            DateTimeOffset.UtcNow.AddMinutes(-1));
        using var response = await client.PostAsJsonAsync(
            "/api/v1/auth/telegram",
            new { initData });
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var accessToken = document.RootElement.GetProperty("accessToken").GetString()
            ?? throw new InvalidOperationException("Auth response did not contain an access token.");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        var workspaceId = await Wb.WbTestApi.GetPrimaryWorkspaceIdAsync(client, accessToken);
        client.DefaultRequestHeaders.Add("X-Workspace-Id", workspaceId.ToString());
        return new AuthorizedClient(client, allowed.Id, accessToken);
    }

    internal static DateOnly MoscowToday(DateTimeOffset? utcNow = null)
        => DateOnly.FromDateTime(
            (utcNow ?? DateTimeOffset.UtcNow).ToOffset(TimeSpan.FromHours(3)).DateTime);
}
