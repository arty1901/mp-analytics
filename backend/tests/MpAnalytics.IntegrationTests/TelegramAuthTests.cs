using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using MpAnalytics.Api.Auth;
using MpAnalytics.Core.Auth;
using MpAnalytics.Infrastructure.Persistence;

namespace MpAnalytics.IntegrationTests;

[Collection(ApiTestGroup.Name)]
public sealed class TelegramAuthTests(ApiFactory factory)
{
    [Fact]
    public async Task TelegramAuth_FirstLogin_BindsTelegramIdAndReturnsJwt()
    {
        var allowed = await AddAllowedUserAsync("first_login_user");
        var initData = TelegramInitData.Create(
            1001,
            "first_login_user",
            DateTimeOffset.UtcNow.AddMinutes(-1));

        using var client = factory.CreateClient();
        using var response = await client.PostAsJsonAsync(
            "/api/v1/auth/telegram",
            new { initData });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = body.RootElement;
        var accessToken = root.GetProperty("accessToken").GetString();
        Assert.False(string.IsNullOrWhiteSpace(accessToken));
        Assert.True(root.TryGetProperty("expiresAt", out _));
        Assert.Equal(allowed.Id.ToString(), root.GetProperty("user").GetProperty("id").GetString());
        Assert.Equal("first_login_user", root.GetProperty("user").GetProperty("username").GetString());
        Assert.Equal(1001, root.GetProperty("user").GetProperty("telegramUserId").GetInt64());

        var stored = Assert.IsType<AllowedUser>(await FindAllowedUserAsync("first_login_user"));
        Assert.Equal(1001, stored.TelegramUserId);

        using var payload = JwtPayload.Parse(accessToken!);
        Assert.Equal(allowed.Id.ToString(), payload.RootElement.GetProperty("sub").GetString());
        Assert.Equal("first_login_user", payload.RootElement.GetProperty("name").GetString());
        Assert.Equal("1001", payload.RootElement.GetProperty("telegram_user_id").GetString());
        Assert.Equal("1", payload.RootElement.GetProperty("token_version").GetString());
        var issuedAt = payload.RootElement.GetProperty("iat").GetInt64();
        var expiresAt = payload.RootElement.GetProperty("exp").GetInt64();
        Assert.Equal(900, expiresAt - issuedAt);
        using var header = JwtPayload.ParseHeader(accessToken!);
        Assert.Equal("primary", header.RootElement.GetProperty("kid").GetString());
    }

    [Fact]
    public async Task TelegramAuth_SecondLoginWithSameTelegramId_ReturnsOk()
    {
        await AddAllowedUserAsync("second_login_user");
        var initData = TelegramInitData.Create(
            1002,
            "second_login_user",
            DateTimeOffset.UtcNow.AddMinutes(-1));
        using var client = factory.CreateClient();

        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var response = await client.PostAsJsonAsync(
                "/api/v1/auth/telegram",
                new { initData });

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        var stored = Assert.IsType<AllowedUser>(await FindAllowedUserAsync("second_login_user"));
        Assert.Equal(1002, stored.TelegramUserId);
    }

    [Fact]
    public async Task TelegramAuth_UserNotInAllowlist_ReturnsForbidden()
    {
        var initData = TelegramInitData.Create(
            1003,
            "not_allowlisted_user",
            DateTimeOffset.UtcNow.AddMinutes(-1));
        using var client = factory.CreateClient();
        using var response = await client.PostAsJsonAsync(
            "/api/v1/auth/telegram",
            new { initData });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Null(await FindAllowedUserAsync("not_allowlisted_user"));
    }

    [Fact]
    public async Task TelegramAuth_UsernameBoundToAnotherTelegramId_ReturnsForbiddenAndDoesNotRebind()
    {
        await AddAllowedUserAsync("bound_to_other_user", telegramUserId: 2002);
        var initData = TelegramInitData.Create(
            2003,
            "bound_to_other_user",
            DateTimeOffset.UtcNow.AddMinutes(-1));
        using var client = factory.CreateClient();
        using var response = await client.PostAsJsonAsync(
            "/api/v1/auth/telegram",
            new { initData });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var stored = Assert.IsType<AllowedUser>(await FindAllowedUserAsync("bound_to_other_user"));
        Assert.Equal(2002, stored.TelegramUserId);
    }

    [Fact]
    public async Task TelegramAuth_BoundUserWithChangedUsername_IsAllowedByTelegramId()
    {
        await AddAllowedUserAsync("old_username_user", telegramUserId: 3003);
        var initData = TelegramInitData.Create(
            3003,
            "new_username_user",
            DateTimeOffset.UtcNow.AddMinutes(-1));
        using var client = factory.CreateClient();
        using var response = await client.PostAsJsonAsync(
            "/api/v1/auth/telegram",
            new { initData });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var stored = Assert.IsType<AllowedUser>(await FindAllowedUserAsync("old_username_user"));
        Assert.Equal(3003, stored.TelegramUserId);
    }

    [Fact]
    public async Task TelegramAuth_DisabledBoundUser_ReturnsForbidden()
    {
        await AddAllowedUserAsync("disabled_user", telegramUserId: 5005, isActive: false);
        var initData = TelegramInitData.Create(
            5005,
            "disabled_user",
            DateTimeOffset.UtcNow.AddMinutes(-1));
        using var client = factory.CreateClient();
        using var response = await client.PostAsJsonAsync(
            "/api/v1/auth/telegram",
            new { initData });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task TelegramAuth_InvalidSignature_ReturnsUnauthorized()
    {
        var initData = TelegramInitData.Create(
            6006,
            "invalid_signature_user",
            DateTimeOffset.UtcNow.AddMinutes(-1),
            botToken: "123456789:WRONG_TOKEN_for_integration_tests");
        using var client = factory.CreateClient();
        using var response = await client.PostAsJsonAsync(
            "/api/v1/auth/telegram",
            new { initData });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task TelegramAuth_ExpiredInitData_ReturnsUnauthorized()
    {
        var initData = TelegramInitData.Create(
            6007,
            "expired_user",
            DateTimeOffset.UtcNow.AddHours(-25));
        using var client = factory.CreateClient();
        using var response = await client.PostAsJsonAsync(
            "/api/v1/auth/telegram",
            new { initData });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task TelegramAuth_EmptyInitData_ReturnsBadRequest()
    {
        using var client = factory.CreateClient();
        using var response = await client.PostAsJsonAsync(
            "/api/v1/auth/telegram",
            new { initData = string.Empty });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Me_WithValidToken_ReturnsCurrentUser()
    {
        await AddAllowedUserAsync("me_user");
        var initData = TelegramInitData.Create(
            7007,
            "me_user",
            DateTimeOffset.UtcNow.AddMinutes(-1));
        using var client = factory.CreateClient();
        var accessToken = await AuthenticateAsync(client, initData);

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("me_user", body.RootElement.GetProperty("username").GetString());
        Assert.Equal(7007, body.RootElement.GetProperty("telegramUserId").GetInt64());
    }

    [Fact]
    public async Task Me_WithoutToken_ReturnsUnauthorizedProblemDetails()
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/api/v1/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task DevAuth_InDevelopment_ReturnsWorkingToken()
    {
        using var client = factory.CreateClient();
        using var response = await client.PostAsync("/api/v1/auth/dev", content: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var accessToken = body.RootElement.GetProperty("accessToken").GetString();
        Assert.False(string.IsNullOrWhiteSpace(accessToken));

        using var payload = JwtPayload.Parse(accessToken!);
        Assert.Equal("dev", payload.RootElement.GetProperty("name").GetString());
        Assert.True(Guid.TryParse(payload.RootElement.GetProperty("sub").GetString(), out _));

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var meResponse = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, meResponse.StatusCode);
        using var meBody = JsonDocument.Parse(await meResponse.Content.ReadAsStringAsync());
        Assert.Equal("dev", meBody.RootElement.GetProperty("username").GetString());
        Assert.Equal(JsonValueKind.Null, meBody.RootElement.GetProperty("telegramUserId").ValueKind);
    }

    [Fact]
    public async Task Me_AfterAllowlistDeactivation_WithFreshToken_ReturnsUnauthorized()
    {
        var allowed = await AddAllowedUserAsync("deactivated_user");
        var initData = TelegramInitData.Create(
            7107,
            "deactivated_user",
            DateTimeOffset.UtcNow.AddMinutes(-1));
        using var client = factory.CreateClient();
        var accessToken = await AuthenticateAsync(client, initData);
        using (var scope = factory.Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await dbContext.AllowedUsers
                .Where(user => user.Id == allowed.Id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(user => user.IsActive, false));
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Me_WithExpiredToken_ReturnsUnauthorized()
    {
        var allowed = await AddAllowedUserAsync("expired_token_user");
        var tokenService = new JwtTokenService(
            Options.Create(new JwtOptions
            {
                Issuer = "mp-analytics",
                Audience = "mp-analytics-api",
                SigningKey = TestConfiguration.SigningKey,
                Lifetime = TimeSpan.FromMinutes(-5),
            }),
            TimeProvider.System);
        var token = tokenService.CreateToken(allowed).AccessToken;

        using var response = await GetMeWithTokenAsync(token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Me_WithTokenSignedByDifferentKey_ReturnsUnauthorized()
    {
        var allowed = await AddAllowedUserAsync("wrong_key_token_user");
        var tokenService = new JwtTokenService(
            Options.Create(new JwtOptions
            {
                Issuer = "mp-analytics",
                Audience = "mp-analytics-api",
                SigningKey = "wrong-signing-key-for-integration-tests-0123456789",
                Lifetime = TimeSpan.FromHours(1),
            }),
            TimeProvider.System);
        var token = tokenService.CreateToken(allowed).AccessToken;

        using var response = await GetMeWithTokenAsync(token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_WithWrongIssuerToken_ReturnsUnauthorized()
    {
        var allowed = await AddAllowedUserAsync("wrong_issuer_token_user");
        var tokenService = new JwtTokenService(
            Options.Create(new JwtOptions
            {
                Issuer = "other-issuer",
                Audience = "mp-analytics-api",
                SigningKey = TestConfiguration.SigningKey,
                Lifetime = TimeSpan.FromHours(1),
            }),
            TimeProvider.System);
        var token = tokenService.CreateToken(allowed).AccessToken;

        using var response = await GetMeWithTokenAsync(token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_WithValidSignatureButUnknownUser_ReturnsUnauthorized()
    {
        var user = AllowedUser.Create("unknown_user_token", 9901, DateTimeOffset.UtcNow);
        var tokenService = new JwtTokenService(
            Options.Create(new JwtOptions
            {
                Issuer = "mp-analytics",
                Audience = "mp-analytics-api",
                SigningKey = TestConfiguration.SigningKey,
                Lifetime = TimeSpan.FromHours(1),
            }),
            TimeProvider.System);
        var token = tokenService.CreateToken(user).AccessToken;

        using var response = await GetMeWithTokenAsync(token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_WithTamperedSignature_ReturnsUnauthorized()
    {
        using var client = factory.CreateClient();
        using var devResponse = await client.PostAsync("/api/v1/auth/dev", content: null);
        devResponse.EnsureSuccessStatusCode();
        using var body = JsonDocument.Parse(await devResponse.Content.ReadAsStringAsync());
        var token = body.RootElement.GetProperty("accessToken").GetString()!;
        var replacement = token[^1] == 'A' ? 'B' : 'A';
        var tampered = token[..^1] + replacement;

        using var response = await GetMeWithTokenAsync(tampered);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task TelegramAuth_ConcurrentFirstBinding_OnlyOneTelegramIdWins()
    {
        await AddAllowedUserAsync("race_user");
        var authDate = DateTimeOffset.UtcNow.AddMinutes(-1);
        var firstInitData = TelegramInitData.Create(8001, "race_user", authDate);
        var secondInitData = TelegramInitData.Create(8002, "race_user", authDate);
        using var client = factory.CreateClient();

        var responses = await Task.WhenAll(
            client.PostAsJsonAsync("/api/v1/auth/telegram", new { initData = firstInitData }),
            client.PostAsJsonAsync("/api/v1/auth/telegram", new { initData = secondInitData }));

        try
        {
            var statusCodes = responses
                .Select(response => response.StatusCode)
                .OrderBy(statusCode => (int)statusCode)
                .ToArray();
            Assert.Equal(HttpStatusCode.OK, statusCodes[0]);
            Assert.Equal(HttpStatusCode.Forbidden, statusCodes[1]);

            var stored = Assert.IsType<AllowedUser>(await FindAllowedUserAsync("race_user"));
            Assert.True(stored.TelegramUserId is 8001 or 8002);
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    [Fact]
    public async Task LogoutAll_RevokesExistingTokens_AndNextLoginIssuesNextVersion()
    {
        var allowed = await AddAllowedUserAsync("logout_all_user");
        var initData = TelegramInitData.Create(
            1101,
            "logout_all_user",
            DateTimeOffset.UtcNow.AddMinutes(-1));
        using var client = factory.CreateClient();
        var firstToken = await AuthenticateAsync(client, initData);

        using var logout = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/logout-all");
        logout.Headers.Authorization = new AuthenticationHeaderValue("Bearer", firstToken);
        using var logoutResponse = await client.SendAsync(logout);
        Assert.Equal(HttpStatusCode.NoContent, logoutResponse.StatusCode);

        using var meWithOldToken = await GetMeWithTokenAsync(firstToken);
        Assert.Equal(HttpStatusCode.Unauthorized, meWithOldToken.StatusCode);

        var nextToken = await AuthenticateAsync(client, initData);
        using var nextPayload = JwtPayload.Parse(nextToken);
        Assert.Equal("2", nextPayload.RootElement.GetProperty("token_version").GetString());
        using var meWithNextToken = await GetMeWithTokenAsync(nextToken);
        Assert.Equal(HttpStatusCode.OK, meWithNextToken.StatusCode);

        using var scope = factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var audit = await dbContext.AuditLogEntries
            .AsNoTracking()
            .SingleOrDefaultAsync(entry =>
                entry.ActorUserId == allowed.Id
                && entry.Action == "auth.tokens_revoked");
        Assert.NotNull(audit);
    }

    [Fact]
    public async Task Me_WithTokenWithoutTokenVersion_ReturnsUnauthorized()
    {
        var allowed = await AddAllowedUserAsync("missing_token_version_user");
        var now = DateTimeOffset.UtcNow;
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(TestConfiguration.SigningKey))
        {
            KeyId = "primary",
        };
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = "mp-analytics",
            Audience = "mp-analytics-api",
            Subject = new ClaimsIdentity(
            [
                new Claim(JwtClaimNames.Subject, allowed.Id.ToString()),
                new Claim(JwtClaimNames.Name, allowed.Username),
                new Claim(JwtClaimNames.Jti, Guid.NewGuid().ToString()),
            ]),
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = now.AddMinutes(15).UtcDateTime,
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256),
        });

        using var response = await GetMeWithTokenAsync(token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task KeyRing_ValidatesPreviousKey_AndNewTokensUseActiveKid()
    {
        const string secondKey = "integration-test-signing-key-2-0123456789abcdef";
        using var rotatedFactory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Jwt:SigningKeys:k1"] = TestConfiguration.SigningKey,
                    ["Jwt:SigningKeys:k2"] = secondKey,
                    ["Jwt:ActiveKeyId"] = "k2",
                })));
        var allowed = await AddAllowedUserAsync("key_ring_user");
        var oldToken = CreateToken(
            new JwtOptions
            {
                Issuer = "mp-analytics",
                Audience = "mp-analytics-api",
                Lifetime = TimeSpan.FromMinutes(15),
                SigningKeys = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["k1"] = TestConfiguration.SigningKey,
                    ["k2"] = secondKey,
                },
                ActiveKeyId = "k1",
            },
            allowed);
        var newToken = CreateToken(
            new JwtOptions
            {
                Issuer = "mp-analytics",
                Audience = "mp-analytics-api",
                Lifetime = TimeSpan.FromMinutes(15),
                SigningKeys = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["k1"] = TestConfiguration.SigningKey,
                    ["k2"] = secondKey,
                },
                ActiveKeyId = "k2",
            },
            allowed);
        var unknownKeyToken = CreateToken(
            new JwtOptions
            {
                Issuer = "mp-analytics",
                Audience = "mp-analytics-api",
                Lifetime = TimeSpan.FromMinutes(15),
                SigningKeys = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["k3"] = "integration-test-signing-key-3-0123456789abcdef",
                },
                ActiveKeyId = "k3",
            },
            allowed);

        using var client = rotatedFactory.CreateClient();
        using var oldResponse = await SendMeAsync(client, oldToken);
        Assert.Equal(HttpStatusCode.OK, oldResponse.StatusCode);
        using var newResponse = await SendMeAsync(client, newToken);
        Assert.Equal(HttpStatusCode.OK, newResponse.StatusCode);
        using var unknownResponse = await SendMeAsync(client, unknownKeyToken);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownResponse.StatusCode);
        using var header = JwtPayload.ParseHeader(newToken);
        Assert.Equal("k2", header.RootElement.GetProperty("kid").GetString());
    }

    private static string CreateToken(JwtOptions options, AllowedUser user)
        => new JwtTokenService(Options.Create(options), TimeProvider.System)
            .CreateToken(user)
            .AccessToken;

    private static async Task<HttpResponseMessage> SendMeAsync(HttpClient client, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> GetMeWithTokenAsync(string token)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await client.SendAsync(request);
    }

    private async Task<AllowedUser> AddAllowedUserAsync(
        string username,
        long? telegramUserId = null,
        bool isActive = true)
    {
        using var scope = factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var allowedUser = AllowedUser.Create(
            username,
            telegramUserId,
            DateTimeOffset.UtcNow,
            isActive);
        dbContext.AllowedUsers.Add(allowedUser);
        await dbContext.SaveChangesAsync();
        return allowedUser;
    }

    private async Task<AllowedUser?> FindAllowedUserAsync(string username)
    {
        using var scope = factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await dbContext.AllowedUsers
            .AsNoTracking()
            .SingleOrDefaultAsync(user => user.Username == username);
    }

    private static async Task<string> AuthenticateAsync(HttpClient client, string initData)
    {
        using var response = await client.PostAsJsonAsync(
            "/api/v1/auth/telegram",
            new { initData });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var accessToken = body.RootElement.GetProperty("accessToken").GetString();
        Assert.False(string.IsNullOrWhiteSpace(accessToken));
        return accessToken!;
    }
}
