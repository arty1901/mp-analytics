using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Workspaces;
using MpAnalytics.Infrastructure.Persistence;

namespace MpAnalytics.IntegrationTests.Sync;

[Collection(ApiTestGroup.Name)]
public sealed class SyncStatusServiceTests(ApiFactory factory)
{
    [Fact]
    public async Task GetAsync_LoadsStatusInAtMostTwoQueries()
    {
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var workspaceId = await TestWorkspaces.GetDevWorkspaceIdAsync(factory);
            scope.ServiceProvider.GetRequiredService<IWorkspaceContext>().EnterSystem(workspaceId);
            var accounts = scope.ServiceProvider.GetRequiredService<IAccountRepository>();
            await accounts.GetOrCreateDefaultAsync(
                Marketplace.Wb,
                DateTimeOffset.UtcNow,
                CancellationToken.None);
        }

        var interceptor = new CommandCounter();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(factory.ConnectionString)
            .AddInterceptors(interceptor)
            .Options;
        await using var dbContext = new AppDbContext(options);
        var service = new SyncStatusService(
            dbContext,
            factory.Services.GetRequiredService<MpAnalytics.Core.Accounts.IAccountCredentialProtector>());

        var status = await service.GetAsync(Marketplace.Wb, CancellationToken.None);

        Assert.NotNull(status.Account);
        Assert.Equal(Marketplace.Wb, status.Account.Marketplace);
        Assert.True(status.Account.HasCredentials);
        Assert.InRange(interceptor.Commands.Count, 1, 2);
        Assert.Equal(status.RecentRuns.Count > 0 ? status.RecentRuns[0] : null, status.LatestRun);
    }

    private sealed class CommandCounter : DbCommandInterceptor
    {
        public List<string> Commands { get; } = [];

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Commands.Add(command.CommandText);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<object> result,
            CancellationToken cancellationToken = default)
        {
            Commands.Add(command.CommandText);
            return base.ScalarExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
