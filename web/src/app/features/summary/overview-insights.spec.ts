import type { DailyMetrics, PnlMetrics, SummaryResponse } from '../../core/api/api.models';
import { buildKpiCards, detectImportantChanges } from './overview-insights';

function pnl(overrides: Partial<PnlMetrics> = {}): PnlMetrics {
  return {
    gmvOrdered: 0,
    gmvBought: 0,
    orders: 0,
    buyouts: 0,
    cancellations: 0,
    returns: 0,
    unitsOrdered: 0,
    unitsBought: 0,
    averageCheck: 0,
    cogs: 0,
    grossProfit: 0,
    grossMarginPercent: null,
    unitsWithoutCost: 0,
    cogsComplete: true,
    ...overrides,
  };
}

function day(date: string, overrides: Partial<DailyMetrics> = {}): DailyMetrics {
  return {
    date,
    gmvOrdered: 0,
    gmvBought: 0,
    orders: 0,
    buyouts: 0,
    cancellations: 0,
    returns: 0,
    unitsOrdered: 0,
    unitsBought: 0,
    cogs: 0,
    grossProfit: 0,
    grossMarginPercent: null,
    unitsWithoutCost: 0,
    ...overrides,
  };
}

function createSummary(overrides: Partial<SummaryResponse> = {}): SummaryResponse {
  return {
    from: '2026-12-01',
    to: '2026-12-10',
    previousFrom: '2026-11-21',
    previousTo: '2026-11-30',
    marketplace: null,
    current: pnl({
      gmvOrdered: 300,
      gmvBought: 200,
      orders: 4,
      buyouts: 3,
      cancellations: 1,
      returns: 0,
      averageCheck: 75,
      cogs: 110,
      grossProfit: 90,
      grossMarginPercent: 45,
      unitsWithoutCost: 0,
      cogsComplete: true,
    }),
    previous: pnl({
      gmvOrdered: 250,
      gmvBought: 250,
      orders: 2,
      buyouts: 2,
      averageCheck: 125,
      cogs: 140,
      grossProfit: 60,
      grossMarginPercent: 24,
      unitsWithoutCost: 0,
      cogsComplete: true,
    }),
    byMarketplace: [],
    series: [
      day('2026-12-01', {
        gmvOrdered: 100,
        gmvBought: 80,
        orders: 1,
        cogs: 40,
        grossProfit: 30,
      }),
      day('2026-12-02', {
        gmvOrdered: 200,
        gmvBought: 120,
        orders: 3,
        cogs: 70,
        grossProfit: 60,
      }),
      day('2026-12-03', {
        gmvOrdered: 0,
        gmvBought: 0,
        orders: 0,
        cogs: 0,
        grossProfit: 0,
      }),
    ],
    bySku: [],
    byCategory: [],
    notAvailable: [],
    ...overrides,
  };
}

describe('overview insights', () => {
  it('builds six KPI cards with deltas, sparklines, tones and formulas', () => {
    const cards = buildKpiCards(createSummary());

    expect(cards.map((card) => card.key)).toEqual([
      'gmvOrdered',
      'gmvBought',
      'grossProfit',
      'orders',
      'averageCheck',
      'cogs',
    ]);
    expect(cards.map((card) => card.label)).toEqual([
      'GMV заказанный, ₽',
      'GMV выкупленный, ₽',
      'Валовая прибыль, ₽',
      'Заказы, шт.',
      'Средний чек, ₽',
      'Себестоимость, ₽',
    ]);

    const [gmvOrdered, gmvBought, grossProfit, orders, averageCheck, cogs] = cards;
    expect(gmvOrdered?.value).toBe(300);
    expect(gmvOrdered?.deltaAbs).toBe(50);
    expect(gmvOrdered?.deltaPercent).toBeCloseTo(20);
    expect(gmvOrdered?.tone).toBe('positive');
    expect(gmvOrdered?.sparkline).toEqual([100, 200, 0]);

    expect(gmvBought?.deltaAbs).toBe(-50);
    expect(gmvBought?.deltaPercent).toBeCloseTo(-20);
    expect(gmvBought?.tone).toBe('negative');
    expect(gmvBought?.sparkline).toEqual([80, 120, 0]);

    expect(grossProfit?.deltaAbs).toBe(30);
    expect(grossProfit?.deltaPercent).toBeCloseTo(50);
    expect(grossProfit?.tone).toBe('positive');
    expect(grossProfit?.formula).toContain('GMV выкупленный − COGS');
    expect(grossProfit?.sparkline).toEqual([30, 60, 0]);

    expect(orders?.deltaAbs).toBe(2);
    expect(orders?.deltaPercent).toBeCloseTo(100);
    expect(orders?.sparkline).toEqual([1, 3, 0]);

    expect(averageCheck?.deltaAbs).toBe(-50);
    expect(averageCheck?.deltaPercent).toBeCloseTo(-40);
    expect(averageCheck?.tone).toBe('negative');
    expect(averageCheck?.sparkline[0]).toBeCloseTo(100);
    expect(averageCheck?.sparkline[1]).toBeCloseTo(200 / 3);
    expect(averageCheck?.sparkline[2]).toBeNull();

    expect(cogs?.deltaAbs).toBe(-30);
    expect(cogs?.deltaPercent).toBeCloseTo(-21.43, 1);
    expect(cogs?.tone).toBe('positive');
    expect(cogs?.sparkline).toEqual([40, 70, 0]);
  });

  it('marks COGS as partial and neutral when previous values are empty', () => {
    const cards = buildKpiCards(
      createSummary({
        current: pnl({ gmvOrdered: 300, cogs: 100, unitsWithoutCost: 2, cogsComplete: false }),
        previous: pnl(),
      }),
    );

    expect(cards[0]?.deltaAbs).toBe(300);
    expect(cards[0]?.deltaPercent).toBeNull();
    expect(cards[0]?.tone).toBe('neutral');
    expect(cards[5]?.partial).toBe(true);
    expect(cards[5]?.partialNote).toContain('2');
  });

  it('detects threshold changes, incomplete COGS, unavailable metrics and zero sales', () => {
    const changes = detectImportantChanges(
      createSummary({
        current: pnl({
          gmvOrdered: 100,
          gmvBought: 85,
          orders: 10,
          averageCheck: 200,
          cogs: 50,
          grossProfit: 50,
          unitsWithoutCost: 2,
          cogsComplete: false,
        }),
        previous: pnl({
          gmvOrdered: 100,
          gmvBought: 100,
          orders: 10,
          averageCheck: 100,
          cogs: 50,
          grossProfit: 50,
        }),
        notAvailable: [{ code: 'commission', title: 'Комиссия МП', note: 'нет данных' }],
      }),
    );

    expect(changes.map((change) => change.kind)).toEqual([
      'cogs-incomplete',
      'metric-change',
      'metric-change',
      'not-available',
    ]);
    const cogs = changes[0]!;
    expect(cogs.severity).toBe('warning');
    expect(cogs.link).toBe('/costs');

    const gmvDrop = changes[1]!;
    expect(gmvDrop.metric).toBe('gmvBought');
    expect(gmvDrop.deltaPercent).toBeCloseTo(-15);
    expect(gmvDrop.severity).toBe('warning');
    expect(gmvDrop.title).toContain('GMV выкупленный');
    expect(gmvDrop.link).toBe('/analytics');
    expect(gmvDrop.queryParams).toEqual({
      metric: 'gmvBought',
      from: '2026-12-01',
      to: '2026-12-10',
    });

    const checkGrowth = changes[2]!;
    expect(checkGrowth.metric).toBe('averageCheck');
    expect(checkGrowth.severity).toBe('info');

    const unavailable = changes[3]!;
    expect(unavailable.title).toContain('Комиссия МП');
    expect(unavailable.description).toContain('нет данных');
    expect(unavailable.severity).toBe('info');
  });

  it('emits a single zero-sales signal when the period has no sales', () => {
    const changes = detectImportantChanges(
      createSummary({
        current: pnl(),
        previous: pnl({
          gmvOrdered: 1000,
          gmvBought: 900,
          orders: 10,
          cogs: 400,
          grossProfit: 500,
        }),
      }),
    );

    expect(changes).toHaveLength(1);
    expect(changes[0]).toMatchObject({
      kind: 'zero-sales',
      severity: 'critical',
      title: 'Нет продаж за период',
    });
  });

  it('returns no changes when metrics are stable and complete', () => {
    const stable = pnl({
      gmvOrdered: 100,
      gmvBought: 90,
      orders: 5,
      averageCheck: 20,
      cogs: 40,
      grossProfit: 50,
    });
    const changes = detectImportantChanges(createSummary({ current: stable, previous: stable }));

    expect(changes).toEqual([]);
  });
});
