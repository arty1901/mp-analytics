using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Testcontainers.PostgreSql;
using WireMock.Server;

namespace MpAnalytics.IntegrationTests;

public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer postgres =
        new PostgreSqlBuilder("postgres:17-alpine").Build();

    private readonly IContainer silo = new ContainerBuilder("pgsty/silo:RELEASE.2026-12-26T00-00-00Z")
        .WithEnvironment("MINIO_ROOT_USER", TestConfiguration.S3AccessKey)
        .WithEnvironment("MINIO_ROOT_PASSWORD", TestConfiguration.S3SecretKey)
        .WithCommand("server", "/data")
        .WithPortBinding(9000, true)
        .WithWaitStrategy(
            Wait.ForUnixContainer()
                .UntilHttpRequestIsSucceeded(
                    request => request.ForPort(9000).ForPath("/minio/health/live")))
        .Build();

    public string ConnectionString => postgres.GetConnectionString();

    public string S3Endpoint => $"http://{silo.Hostname}:{silo.GetMappedPublicPort(9000)}";

    public WireMockServer TelegramApi { get; } = WireMockServer.Start();

    public async Task InitializeAsync()
    {
        await Task.WhenAll(postgres.StartAsync(), silo.StartAsync());

        // Start the host once so migrations and the Development seed run before tests.
        using var client = CreateClient();
        using var response = await client.GetAsync("/health");
        response.EnsureSuccessStatusCode();
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await postgres.DisposeAsync();
        await silo.DisposeAsync();
        TelegramApi.Stop();
        TelegramApi.Dispose();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Postgres"] = ConnectionString,
                ["Telegram:BotToken"] = TestConfiguration.BotToken,
                ["Telegram:WebhookSecret"] = TestConfiguration.WebhookSecret,
                ["Telegram:ApiBaseUrl"] = TelegramApi.Url,
                ["Jwt:SigningKey"] = TestConfiguration.SigningKey,
                ["Security:TokenEncryptionKey"] = TestConfiguration.TokenEncryptionKey,
                ["Sync:Scheduling:Enabled"] = "false",
                ["Ai:Mode"] = "Mock",
                ["Storage:Endpoint"] = S3Endpoint,
                ["Storage:Bucket"] = TestConfiguration.S3Bucket,
                ["Storage:AccessKey"] = TestConfiguration.S3AccessKey,
                ["Storage:SecretKey"] = TestConfiguration.S3SecretKey,
                ["Storage:Region"] = "us-east-1",
            });
        });
    }
}
