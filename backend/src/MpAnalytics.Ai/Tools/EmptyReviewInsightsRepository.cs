using MpAnalytics.Core.Ai;

namespace MpAnalytics.Ai.Tools;

internal sealed class EmptyReviewInsightsRepository : IReviewInsightsRepository
{
    public Task<IReadOnlyList<ReviewInsightItem>> GetAsync(
        ReviewInsightsQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<IReadOnlyList<ReviewInsightItem>>([]);
    }
}
