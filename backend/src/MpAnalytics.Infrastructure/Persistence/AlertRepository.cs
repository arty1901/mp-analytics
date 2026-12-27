using Microsoft.EntityFrameworkCore;
using MpAnalytics.Core.Alerts;

namespace MpAnalytics.Infrastructure.Persistence;

public sealed class AlertRepository(AppDbContext dbContext) : IAlertRepository
{
    public async Task<IReadOnlyList<AlertRule>> ListRulesAsync(CancellationToken cancellationToken)
        => await dbContext.AlertRules
            .AsNoTracking()
            .OrderBy(rule => rule.CreatedAt)
            .ThenBy(rule => rule.Id)
            .ToListAsync(cancellationToken);

    public Task<AlertRule?> FindRuleAsync(Guid ruleId, CancellationToken cancellationToken)
        => dbContext.AlertRules.FirstOrDefaultAsync(rule => rule.Id == ruleId, cancellationToken);

    public void AddRule(AlertRule rule) => dbContext.AlertRules.Add(rule);

    public void RemoveRule(AlertRule rule) => dbContext.AlertRules.Remove(rule);

    public async Task<IReadOnlyList<AlertEvent>> ListEventsAsync(
        int limit,
        CancellationToken cancellationToken)
        => await dbContext.Alerts
            .AsNoTracking()
            .OrderByDescending(alertEvent => alertEvent.TriggeredAt)
            .ThenByDescending(alertEvent => alertEvent.Id)
            .Take(limit)
            .ToListAsync(cancellationToken);

    public void AddEvent(AlertEvent alertEvent) => dbContext.Alerts.Add(alertEvent);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => dbContext.SaveChangesAsync(cancellationToken);
}
