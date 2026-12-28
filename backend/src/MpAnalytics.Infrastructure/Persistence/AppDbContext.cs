using Microsoft.EntityFrameworkCore;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Ads;
using MpAnalytics.Core.Ai;
using MpAnalytics.Core.Alerts;
using MpAnalytics.Core.Analytics;
using MpAnalytics.Core.Audit;
using MpAnalytics.Core.Auth;
using MpAnalytics.Core.Catalog;
using MpAnalytics.Core.Costs;
using MpAnalytics.Core.Orders;
using MpAnalytics.Core.Raw;
using MpAnalytics.Core.Reports;
using MpAnalytics.Core.Sales;
using MpAnalytics.Core.Sync;

namespace MpAnalytics.Infrastructure.Persistence;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<AllowedUser> AllowedUsers => Set<AllowedUser>();

    public DbSet<Account> Accounts => Set<Account>();

    public DbSet<Product> Products => Set<Product>();

    public DbSet<PriceSnapshot> PriceSnapshots => Set<PriceSnapshot>();

    public DbSet<StockSnapshot> StockSnapshots => Set<StockSnapshot>();

    public DbSet<Order> Orders => Set<Order>();

    public DbSet<OrderItem> OrderItems => Set<OrderItem>();

    public DbSet<Sale> Sales => Set<Sale>();

    public DbSet<SyncRun> SyncRuns => Set<SyncRun>();

    public DbSet<RawPayload> RawPayloads => Set<RawPayload>();

    public DbSet<ProductLink> ProductLinks => Set<ProductLink>();

    public DbSet<ProductLinkHistory> ProductLinkHistories => Set<ProductLinkHistory>();

    public DbSet<CostHistory> CostHistories => Set<CostHistory>();

    public DbSet<ReportJob> ReportJobs => Set<ReportJob>();

    public DbSet<AdStatDaily> AdStats => Set<AdStatDaily>();

    public DbSet<AiMessage> AiMessages => Set<AiMessage>();

    public DbSet<AiUsageRecord> AiUsage => Set<AiUsageRecord>();

    public DbSet<FunnelDaily> FunnelDaily => Set<FunnelDaily>();

    public DbSet<CustomerReview> Reviews => Set<CustomerReview>();

    public DbSet<CustomerQuestion> Questions => Set<CustomerQuestion>();

    public DbSet<SearchQueryDaily> SearchQueriesDaily => Set<SearchQueryDaily>();

    public DbSet<FinanceOperation> FinanceOperations => Set<FinanceOperation>();

    public DbSet<Supply> Supplies => Set<Supply>();

    public DbSet<CompetitorPrice> CompetitorPrices => Set<CompetitorPrice>();

    public DbSet<AlertRule> AlertRules => Set<AlertRule>();

    public DbSet<AlertEvent> Alerts => Set<AlertEvent>();

    public DbSet<CostImport> CostImports => Set<CostImport>();

    public DbSet<AuditLogEntry> AuditLogEntries => Set<AuditLogEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}
