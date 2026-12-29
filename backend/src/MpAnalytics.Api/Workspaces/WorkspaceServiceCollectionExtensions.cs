using MpAnalytics.Core.Workspaces;
using MpAnalytics.Infrastructure.Persistence;
using MpAnalytics.Infrastructure.Workspaces;

namespace MpAnalytics.Api.Workspaces;

public static class WorkspaceServiceCollectionExtensions
{
    public static IServiceCollection AddWorkspaces(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddOptions<WorkspaceMigrationOptions>()
            .Bind(configuration.GetSection(WorkspaceMigrationOptions.SectionName));
        services.AddScoped<IWorkspaceContext, WorkspaceContext>();
        services.AddScoped<IWorkspaceRepository, WorkspaceRepository>();
        services.AddScoped<WorkspaceService>();
        services.AddScoped<WorkspaceDeletionService>();
        services.AddScoped<WorkspaceLegacyMigrationService>();
        return services;
    }
}
