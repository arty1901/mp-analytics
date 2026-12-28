using Microsoft.EntityFrameworkCore;
using MpAnalytics.Core.Raw;

namespace MpAnalytics.Infrastructure.Persistence;

public sealed class RawPayloadRepository(AppDbContext dbContext) : IRawPayloadRepository
{
    private const int DeleteBatchSize = 1000;

    public async Task<int> DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var total = 0;
        while (true)
        {
            var deleted = await dbContext.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM raw_payloads
                WHERE id IN (
                    SELECT id
                    FROM raw_payloads
                    WHERE expires_at <= {now}
                    LIMIT {DeleteBatchSize}
                )
                """, cancellationToken);
            total += deleted;
            if (deleted < DeleteBatchSize)
            {
                return total;
            }
        }
    }
}
