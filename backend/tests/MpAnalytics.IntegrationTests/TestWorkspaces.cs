using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MpAnalytics.Infrastructure.Persistence;

namespace MpAnalytics.IntegrationTests;

internal static class TestWorkspaces
{
    internal static async Task<Guid> GetDevWorkspaceIdAsync(ApiFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var devUserId = await db.AllowedUsers
            .AsNoTracking()
            .Where(user => user.Username == "dev")
            .Select(user => user.Id)
            .SingleAsync();
        return await (
                from member in db.WorkspaceMembers.AsNoTracking()
                join workspace in db.Workspaces.AsNoTracking()
                    on member.WorkspaceId equals workspace.Id
                where member.UserId == devUserId && workspace.DeletedAt == null
                select workspace.Id)
            .FirstAsync();
    }

    internal static async Task<Guid> AddAllowedUserToDevWorkspaceAsync(
        ApiFactory factory,
        Guid userId,
        string role = "editor")
    {
        var workspaceId = await GetDevWorkspaceIdAsync(factory);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.WorkspaceMembers.Add(MpAnalytics.Core.Workspaces.WorkspaceMember.Create(
            workspaceId,
            userId,
            MpAnalytics.Core.Workspaces.WorkspaceRoles.ParseDbString(role),
            createdBy: null,
            DateTimeOffset.UtcNow));
        await db.SaveChangesAsync();
        return workspaceId;
    }
}
