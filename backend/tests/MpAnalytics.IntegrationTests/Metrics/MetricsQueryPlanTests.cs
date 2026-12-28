using Npgsql;

namespace MpAnalytics.IntegrationTests.Metrics;

[Collection(ApiTestGroup.Name)]
public sealed class MetricsQueryPlanTests(ApiFactory factory)
{
    [Theory]
    [InlineData("ix_order_items_ordered_at")]
    [InlineData("ix_sales_sold_at")]
    [InlineData("ix_products_account_updated_at")]
    [InlineData("ix_orders_account_updated_at")]
    [InlineData("ix_sales_account_updated_at")]
    [InlineData("ix_sync_runs_account_status_type_finished_at")]
    [InlineData("ux_ad_stats_daily_account_date_campaign_product")]
    [InlineData("ix_ad_stats_daily_account_date")]
    [InlineData("ix_ad_stats_daily_date_marketplace")]
    [InlineData("ix_stocks_snapshot_account_captured")]
    [InlineData("ix_stocks_snapshot_captured_at")]
    [InlineData("ux_stocks_snapshot_product_warehouse_captured")]
    [InlineData("ix_prices_snapshot_captured_at")]
    [InlineData("ix_ad_stats_daily_account_updated_at")]
    [InlineData("ix_funnel_daily_account_updated_at")]
    [InlineData("ix_reviews_account_updated_at")]
    [InlineData("ix_questions_account_updated_at")]
    [InlineData("ix_search_query_daily_account_updated_at")]
    [InlineData("ix_finance_operations_account_updated_at")]
    [InlineData("ix_supplies_account_updated_at")]
    [InlineData("ix_competitor_prices_account_updated_at")]
    public async Task RequiredIndexesExist(string indexName)
    {
        await using var connection = new NpgsqlConnection(factory.ConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT EXISTS (
                SELECT 1
                FROM pg_indexes
                WHERE schemaname = 'public' AND indexname = @indexName
            )
            """;
        command.Parameters.AddWithValue("indexName", indexName);

        var exists = (bool)(await command.ExecuteScalarAsync())!;
        Assert.True(exists, $"Expected index '{indexName}' to exist.");
    }

    [Fact]
    public async Task SummaryPeriodQueriesUsePeriodIndexes()
    {
        var orderPlan = await ExplainAsync(
            """
            SELECT item.id
            FROM order_items item
            JOIN orders order_row ON order_row.id = item.order_id
            JOIN products product ON product.id = item.product_id
            WHERE item.ordered_at >= '2026-12-01T00:00:00Z'
              AND item.ordered_at < '2027-01-01T00:00:00Z'
            """);
        var salePlan = await ExplainAsync(
            """
            SELECT sale.id
            FROM sales sale
            JOIN products product ON product.id = sale.product_id
            WHERE sale.sold_at >= '2026-12-01T00:00:00Z'
              AND sale.sold_at < '2027-01-01T00:00:00Z'
            """);

        Assert.Contains("ix_order_items_ordered_at", orderPlan, StringComparison.Ordinal);
        Assert.Contains("ix_sales_sold_at", salePlan, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SyncFreshnessQueriesUseAccountUpdatedAtIndexes()
    {
        var freshnessIndexes = new Dictionary<string, string>
        {
            ["ix_products_account_updated_at"] = "products",
            ["ix_orders_account_updated_at"] = "orders",
            ["ix_sales_account_updated_at"] = "sales",
            ["ix_ad_stats_daily_account_updated_at"] = "ad_stats_daily",
            ["ix_funnel_daily_account_updated_at"] = "funnel_daily",
            ["ix_reviews_account_updated_at"] = "reviews",
            ["ix_questions_account_updated_at"] = "questions",
            ["ix_search_query_daily_account_updated_at"] = "search_query_daily",
            ["ix_finance_operations_account_updated_at"] = "finance_operations",
            ["ix_supplies_account_updated_at"] = "supplies",
            ["ix_competitor_prices_account_updated_at"] = "competitor_prices",
        };

        foreach (var (indexName, table) in freshnessIndexes)
        {
            var plan = await ExplainFreshnessAsync(table);

            Assert.Contains(indexName, plan, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task DashboardQueriesUseDashboardIndexes()
    {
        var adsPlan = await ExplainAsync(
            """
            SELECT stat.id
            FROM ad_stats_daily stat
            WHERE stat.stat_date >= DATE '2026-12-01'
              AND stat.stat_date <= DATE '2026-12-31'
              AND stat.marketplace = 'wb'
            """);
        var stockPlan = await ExplainAsync(
            """
            SELECT DISTINCT ON (s.product_id, s.warehouse_name, (s.captured_at AT TIME ZONE 'Europe/Moscow')::date) s.id
            FROM stocks_snapshot s
            JOIN products p ON p.id = s.product_id
            WHERE s.captured_at >= '2026-12-01T00:00:00Z'
              AND s.captured_at < '2026-12-02T00:00:00Z'
            ORDER BY
                s.product_id,
                s.warehouse_name,
                (s.captured_at AT TIME ZONE 'Europe/Moscow')::date,
                s.captured_at DESC
            """);

        Assert.True(
            adsPlan.Contains("ix_ad_stats_daily_", StringComparison.Ordinal)
            || adsPlan.Contains("ux_ad_stats_daily_", StringComparison.Ordinal),
            $"Expected ad_stats_daily index usage, got plan: {adsPlan}");
        Assert.True(
            stockPlan.Contains("ix_stocks_snapshot_account_captured", StringComparison.Ordinal)
            || stockPlan.Contains("ix_stocks_snapshot_captured_at", StringComparison.Ordinal)
            || stockPlan.Contains("ux_stocks_snapshot_product_warehouse_captured", StringComparison.Ordinal),
            $"Expected stocks_snapshot index usage, got plan: {stockPlan}");
    }

    private Task<string> ExplainFreshnessAsync(string table)
        => ExplainAsync(
            $"SELECT updated_at FROM {table} WHERE account_id = '00000000-0000-0000-0000-000000000001' "
            + "ORDER BY updated_at DESC LIMIT 1",
            enableSort: false);

    private async Task<string> ExplainAsync(string query, bool enableSort = true)
    {
        await using var connection = new NpgsqlConnection(factory.ConnectionString);
        await connection.OpenAsync();

        await using (var settings = connection.CreateCommand())
        {
            settings.CommandText = "SET enable_seqscan = off";
            await settings.ExecuteNonQueryAsync();
        }

        if (!enableSort)
        {
            await using var settings = connection.CreateCommand();
            settings.CommandText = "SET enable_sort = off";
            await settings.ExecuteNonQueryAsync();
        }

        await using var explain = connection.CreateCommand();
        explain.CommandText = $"EXPLAIN (FORMAT JSON) {query}";
        return (string)(await explain.ExecuteScalarAsync())!;
    }
}
