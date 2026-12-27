using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace MpAnalytics.IntegrationTests;

[Collection(ApiTestGroup.Name)]
public sealed class ProductionAuthTests
{
    [Fact]
    public async Task DevAuth_IsNotMappedInProduction()
    {
        using var productionFactory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Production");
                builder.ConfigureAppConfiguration((_, configuration) =>
                {
                    configuration.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Telegram:BotToken"] = TestConfiguration.BotToken,
                        ["Telegram:WebhookSecret"] = TestConfiguration.WebhookSecret,
                        ["Jwt:SigningKey"] = TestConfiguration.SigningKey,
                        ["Security:TokenEncryptionKey"] = TestConfiguration.TokenEncryptionKey,
                        ["Sync:Scheduling:Enabled"] = "false",
                        ["Storage:Endpoint"] = "http://127.0.0.1:9000",
                        ["Storage:Bucket"] = TestConfiguration.S3Bucket,
                        ["Storage:AccessKey"] = TestConfiguration.S3AccessKey,
                        ["Storage:SecretKey"] = TestConfiguration.S3SecretKey,
                        ["ConnectionStrings:Postgres"] =
                            "Host=127.0.0.1;Port=1;Database=unused;Username=unused;Password=unused",
                    });
                });
            });
        using var client = productionFactory.CreateClient();
        using var response = await client.PostAsync("/api/v1/auth/dev", content: null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
