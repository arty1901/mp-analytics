using MpAnalytics.Core.Costs;

namespace MpAnalytics.Core.Metrics;

internal sealed class CostLookup
{
    private readonly Dictionary<string, List<CostFact>> bySku = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Sku, DateOnly Day), decimal?> cache = [];

    public CostLookup(IReadOnlyList<CostFact> costs)
    {
        foreach (var cost in costs)
        {
            var sku = CostHistory.NormalizeSku(cost.Sku);
            if (sku is null)
            {
                continue;
            }

            if (!bySku.TryGetValue(sku, out var versions))
            {
                versions = [];
                bySku[sku] = versions;
            }

            versions.Add(cost);
        }

        foreach (var versions in bySku.Values)
        {
            versions.Sort((left, right) => right.EffectiveFrom.CompareTo(left.EffectiveFrom));
        }
    }

    public decimal? Find(string? vendorCode, DateOnly day)
    {
        var sku = CostHistory.NormalizeSku(vendorCode);
        if (sku is null)
        {
            return null;
        }

        var key = (sku, day);
        if (cache.TryGetValue(key, out var cached))
        {
            return cached;
        }

        decimal? result = null;
        if (bySku.TryGetValue(sku, out var versions))
        {
            foreach (var version in versions)
            {
                if (version.EffectiveFrom <= day)
                {
                    result = version.TotalUnitCost;
                    break;
                }
            }
        }

        cache[key] = result;
        return result;
    }
}
