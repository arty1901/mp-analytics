using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MpAnalytics.Core.Auth;
using MpAnalytics.Infrastructure.Persistence;

namespace MpAnalytics.Api.Startup;

public static class DevelopmentDataInitializer
{
    public static async Task InitializeDevelopmentDataAsync(this WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await dbContext.Database.MigrateAsync();

        var repository = scope.ServiceProvider.GetRequiredService<IAllowlistRepository>();
        var devOptions = scope.ServiceProvider.GetRequiredService<IOptions<DevOptions>>().Value;
        var username = TelegramUsername.Normalize(devOptions.AllowlistUsername)
            ?? throw new InvalidOperationException(
                "Dev:AllowlistUsername must contain a valid username.");
        var timeProvider = scope.ServiceProvider.GetRequiredService<TimeProvider>();

        await repository.GetOrCreateAsync(
            username,
            timeProvider.GetUtcNow(),
            CancellationToken.None);
    }
}
