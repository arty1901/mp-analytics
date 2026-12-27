using Microsoft.EntityFrameworkCore;
using MpAnalytics.Core.Raw;

namespace MpAnalytics.Infrastructure.Persistence;

public sealed class RawPayloadRepository(AppDbContext dbContext) : IRawPayloadRepository
{
    public Task<int> DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken)
        => dbContext.RawPayloads
            .Where(payload => payload.ExpiresAt <= now)
            .ExecuteDeleteAsync(cancellationToken);
}
