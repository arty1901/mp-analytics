using Microsoft.EntityFrameworkCore;
using MpAnalytics.Core.Ai;
using MpAnalytics.Core.Metrics;

namespace MpAnalytics.Infrastructure.Persistence;

public sealed class ReviewInsightsRepository(AppDbContext dbContext) : IReviewInsightsRepository
{
    public async Task<IReadOnlyList<ReviewInsightItem>> GetAsync(
        ReviewInsightsQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var fromUtc = MoscowTime.DayStartUtc(query.From);
        var toExclusiveUtc = MoscowTime.DayStartUtc(query.To.AddDays(1));
        var rows = await dbContext.Reviews
            .AsNoTracking()
            .Where(review => review.CreatedAt >= fromUtc && review.CreatedAt < toExclusiveUtc)
            .Where(review => query.Marketplace == null || review.Marketplace == query.Marketplace)
            .Select(review => new
            {
                review.Id,
                review.CreatedAt,
                review.Marketplace,
                review.VendorCode,
                review.Title,
                review.Rating,
                review.Text,
            })
            .ToListAsync(cancellationToken);
        return rows
            .Select(row => new ReviewInsightItem(
                row.Id,
                row.CreatedAt,
                row.Marketplace,
                row.VendorCode,
                row.Title,
                row.Rating,
                row.Text))
            .ToList();
    }
}
