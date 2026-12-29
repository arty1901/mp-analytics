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
using MpAnalytics.Core.Workspaces;

namespace MpAnalytics.Infrastructure.Persistence;

public sealed class AppDbContext : DbContext
{
    private readonly IWorkspaceContext workspaceContext;

    public AppDbContext(
        DbContextOptions<AppDbContext> options,
        IWorkspaceContext? workspaceContext = null)
        : base(options)
    {
        this.workspaceContext = workspaceContext ?? new WorkspaceContext();
    }

    public DbSet<AllowedUser> AllowedUsers => Set<AllowedUser>();

    public DbSet<Workspace> Workspaces => Set<Workspace>();

    public DbSet<WorkspaceMember> WorkspaceMembers => Set<WorkspaceMember>();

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

        modelBuilder.Entity<Account>()
            .HasQueryFilter(account =>
                !workspaceContext.IsScoped
                || account.WorkspaceId == workspaceContext.WorkspaceId);
        modelBuilder.Entity<CostHistory>()
            .HasQueryFilter(cost =>
                !workspaceContext.IsScoped
                || cost.WorkspaceId == workspaceContext.WorkspaceId);
        modelBuilder.Entity<CostImport>()
            .HasQueryFilter(import =>
                !workspaceContext.IsScoped
                || import.WorkspaceId == workspaceContext.WorkspaceId);
        modelBuilder.Entity<ProductLink>()
            .HasQueryFilter(link =>
                !workspaceContext.IsScoped
                || link.WorkspaceId == workspaceContext.WorkspaceId);
        modelBuilder.Entity<ProductLinkHistory>()
            .HasQueryFilter(history =>
                !workspaceContext.IsScoped
                || history.WorkspaceId == workspaceContext.WorkspaceId);
        modelBuilder.Entity<AlertRule>()
            .HasQueryFilter(rule =>
                !workspaceContext.IsScoped
                || rule.WorkspaceId == workspaceContext.WorkspaceId);
        modelBuilder.Entity<AlertEvent>()
            .HasQueryFilter(alert =>
                !workspaceContext.IsScoped
                || alert.WorkspaceId == workspaceContext.WorkspaceId);
        modelBuilder.Entity<ReportJob>()
            .HasQueryFilter(job =>
                !workspaceContext.IsScoped
                || job.WorkspaceId == workspaceContext.WorkspaceId);
        modelBuilder.Entity<AiMessage>()
            .HasQueryFilter(message =>
                !workspaceContext.IsScoped
                || message.WorkspaceId == workspaceContext.WorkspaceId);
        modelBuilder.Entity<AiUsageRecord>()
            .HasQueryFilter(usage =>
                !workspaceContext.IsScoped
                || usage.WorkspaceId == workspaceContext.WorkspaceId);
        modelBuilder.Entity<AuditLogEntry>()
            .HasQueryFilter(entry =>
                !workspaceContext.IsScoped
                || entry.WorkspaceId == workspaceContext.WorkspaceId);

        modelBuilder.Entity<Product>().HasQueryFilter(product =>
            !workspaceContext.IsScoped
            || Accounts.Any(account =>
                account.Id == product.AccountId
                && account.WorkspaceId == workspaceContext.WorkspaceId));
        modelBuilder.Entity<PriceSnapshot>().HasQueryFilter(snapshot =>
            !workspaceContext.IsScoped
            || Accounts.Any(account =>
                account.Id == snapshot.AccountId
                && account.WorkspaceId == workspaceContext.WorkspaceId));
        modelBuilder.Entity<StockSnapshot>().HasQueryFilter(snapshot =>
            !workspaceContext.IsScoped
            || Accounts.Any(account =>
                account.Id == snapshot.AccountId
                && account.WorkspaceId == workspaceContext.WorkspaceId));
        modelBuilder.Entity<Order>().HasQueryFilter(order =>
            !workspaceContext.IsScoped
            || Accounts.Any(account =>
                account.Id == order.AccountId
                && account.WorkspaceId == workspaceContext.WorkspaceId));
        modelBuilder.Entity<OrderItem>().HasQueryFilter(item =>
            !workspaceContext.IsScoped
            || Accounts.Any(account =>
                account.Id == item.AccountId
                && account.WorkspaceId == workspaceContext.WorkspaceId));
        modelBuilder.Entity<Sale>().HasQueryFilter(sale =>
            !workspaceContext.IsScoped
            || Accounts.Any(account =>
                account.Id == sale.AccountId
                && account.WorkspaceId == workspaceContext.WorkspaceId));
        modelBuilder.Entity<SyncRun>().HasQueryFilter(run =>
            !workspaceContext.IsScoped
            || Accounts.Any(account =>
                account.Id == run.AccountId
                && account.WorkspaceId == workspaceContext.WorkspaceId));
        modelBuilder.Entity<RawPayload>().HasQueryFilter(payload =>
            !workspaceContext.IsScoped
            || Accounts.Any(account =>
                account.Id == payload.AccountId
                && account.WorkspaceId == workspaceContext.WorkspaceId));
        modelBuilder.Entity<AdStatDaily>().HasQueryFilter(stat =>
            !workspaceContext.IsScoped
            || Accounts.Any(account =>
                account.Id == stat.AccountId
                && account.WorkspaceId == workspaceContext.WorkspaceId));
        modelBuilder.Entity<FunnelDaily>().HasQueryFilter(funnel =>
            !workspaceContext.IsScoped
            || Accounts.Any(account =>
                account.Id == funnel.AccountId
                && account.WorkspaceId == workspaceContext.WorkspaceId));
        modelBuilder.Entity<CustomerReview>().HasQueryFilter(review =>
            !workspaceContext.IsScoped
            || Accounts.Any(account =>
                account.Id == review.AccountId
                && account.WorkspaceId == workspaceContext.WorkspaceId));
        modelBuilder.Entity<CustomerQuestion>().HasQueryFilter(question =>
            !workspaceContext.IsScoped
            || Accounts.Any(account =>
                account.Id == question.AccountId
                && account.WorkspaceId == workspaceContext.WorkspaceId));
        modelBuilder.Entity<SearchQueryDaily>().HasQueryFilter(query =>
            !workspaceContext.IsScoped
            || Accounts.Any(account =>
                account.Id == query.AccountId
                && account.WorkspaceId == workspaceContext.WorkspaceId));
        modelBuilder.Entity<FinanceOperation>().HasQueryFilter(operation =>
            !workspaceContext.IsScoped
            || Accounts.Any(account =>
                account.Id == operation.AccountId
                && account.WorkspaceId == workspaceContext.WorkspaceId));
        modelBuilder.Entity<Supply>().HasQueryFilter(supply =>
            !workspaceContext.IsScoped
            || Accounts.Any(account =>
                account.Id == supply.AccountId
                && account.WorkspaceId == workspaceContext.WorkspaceId));
        modelBuilder.Entity<CompetitorPrice>().HasQueryFilter(price =>
            !workspaceContext.IsScoped
            || Accounts.Any(account =>
                account.Id == price.AccountId
                && account.WorkspaceId == workspaceContext.WorkspaceId));
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        AssignWorkspaceIds();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        AssignWorkspaceIds();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void AssignWorkspaceIds()
    {
        if (!workspaceContext.IsScoped || workspaceContext.WorkspaceId is not { } workspaceId)
        {
            return;
        }

        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.State != EntityState.Added)
            {
                continue;
            }

            var property = entry.Metadata.FindProperty("WorkspaceId");
            if (property is null || property.ClrType != typeof(Guid))
            {
                continue;
            }

            var current = property.PropertyInfo?.GetValue(entry.Entity) is Guid value
                ? value
                : Guid.Empty;
            if (current == Guid.Empty)
            {
                entry.Property("WorkspaceId").CurrentValue = workspaceId;
            }
        }
    }
}
