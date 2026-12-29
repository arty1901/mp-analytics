using Microsoft.EntityFrameworkCore;
using MpAnalytics.Core.Storage;
using MpAnalytics.Infrastructure.Persistence;

namespace MpAnalytics.Infrastructure.Workspaces;

public sealed class WorkspaceDeletionService(
    AppDbContext dbContext,
    IFileStorage fileStorage)
{
    public async Task<bool> DeleteAsync(Guid workspaceId, CancellationToken cancellationToken)
    {
        if (workspaceId == Guid.Empty)
        {
            return false;
        }

        var prefix = $"workspaces/{workspaceId:D}/";
        await fileStorage.DeletePrefixAsync(prefix, cancellationToken);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var deleted = await dbContext.Workspaces
            .IgnoreQueryFilters()
            .Where(workspace => workspace.Id == workspaceId && workspace.DeletedAt != null)
            .ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return deleted > 0;
    }
}
