import type { DailyMetrics, PnlMetrics, SummaryResponse } from '../../core/api/api.models';
import {
  ANALYTICS_CHART_TYPES,
  ANALYTICS_GROUPS,
  ANALYTICS_METRICS,
  aggregateSeries,
  availableChartTypes,
  buildBreakdown,
  buildComparison,
  defaultChartType,
  parseAnalyticsQuery,
  previousPeriod,
  toAnalyticsQuery,
  type AnalyticsQueryState,
} from './analytics-model';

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

function summary(overrides: Partial<SummaryResponse> = {}): SummaryResponse {
  return {
    from: '2026-12-21',
    to: '2026-12-28',
    previousFrom: '2026-12-13',
    previousTo: '2026-12-20',
    marketplace: null,
    current: pnl(),
    previous: pnl(),
    byMarketplace: [
      {
        marketplace: 'wb',
        metrics: pnl({ gmvBought: 400, grossProfit: 120, grossMarginPercent: 30 }),
      },
      {
        marketplace: 'ozon',
        metrics: pnl({ gmvBought: 600, grossProfit: 240, grossMarginPercent: 40 }),
      },
    ],
    series: [
      day('2026-12-21', { gmvOrdered: 100, gmvBought: 80, orders: 2, cogs: 30, grossProfit: 50 }),
      day('2026-12-22', { gmvOrdered: 200, gmvBought: 120, orders: 4, cogs: 50, grossProfit: 70 }),
      day('2026-12-27', { gmvOrdered: 50, gmvBought: 40, orders: 0, cogs: 20, grossProfit: 20 }),
      day('2026-12-28', { gmvOrdered: 300, gmvBought: 200, orders: 5, cogs: 60, grossProfit: 140 }),
    ],
    bySku: [
      {
        productId: 'p1',
        marketplace: 'wb',
        vendorCode: 'TSH-01',
        title: 'Футболка',
        category: 'Одежда',
        metrics: pnl({ gmvBought: 300, grossProfit: 90, grossMarginPercent: 30 }),
      },
      {
        productId: 'p2',
        marketplace: 'ozon',
        vendorCode: null,
        title: 'Худи',
        category: 'Одежда',
        metrics: pnl({ gmvBought: 700, grossProfit: 280, grossMarginPercent: 40 }),
      },
      {
        productId: 'p3',
        marketplace: 'wb',
        vendorCode: 'NO-GMV',
        title: 'Новинка',
        category: 'Одежда',
        metrics: pnl(),
      },
    ],
    byCategory: [
      {
        category: 'Одежда',
        metrics: pnl({ gmvBought: 900, grossProfit: 350, grossMarginPercent: 38.9 }),
      },
      {
        category: 'Обувь',
        metrics: pnl({ gmvBought: 300, grossProfit: 90, grossMarginPercent: 30 }),
      },
      { category: 'Аксессуары', metrics: pnl() },
    ],
    notAvailable: [],
    ...overrides,
  };
}

const baseState: AnalyticsQueryState = {
  period: { from: '2026-12-01', to: '2026-12-15', preset: null },
  marketplace: 'ozon',
  metric: 'gmvBought',
  secondaryMetric: 'grossProfit',
  groupBy: 'category',
  chartType: 'horizontalBar',
  compare: true,
};

describe('analytics model', () => {
  it('exposes metric, grouping and chart catalogues', () => {
    expect(ANALYTICS_METRICS.map((metric) => metric.key)).toEqual([
      'gmvOrdered',
      'gmvBought',
      'grossProfit',
      'grossMarginPercent',
      'orders',
      'buyouts',
      'cancellations',
      'returns',
      'averageCheck',
      'cogs',
    ]);
    expect(ANALYTICS_GROUPS.map((group) => group.key)).toEqual([
      'day',
      'week',
      'month',
      'category',
      'marketplace',
      'sku',
    ]);
    expect(ANALYTICS_CHART_TYPES.map((chart) => chart.key)).toEqual([
      'line',
      'area',
      'bar',
      'horizontalBar',
      'stackedBar',
    ]);
  });

  it('aggregates daily series by day, week and month', () => {
    const data = summary();
    const byDay = aggregateSeries(data.series, 'gmvBought', 'day');
    expect(byDay).toEqual([
      { key: '2026-12-21', label: '21.12', value: 80 },
      { key: '2026-12-22', label: '22.12', value: 120 },
      { key: '2026-12-27', label: '27.12', value: 40 },
      { key: '2026-12-28', label: '28.12', value: 200 },
    ]);

    const byWeek = aggregateSeries(data.series, 'gmvBought', 'week');
    expect(byWeek).toEqual([
      { key: '2026-12-21', label: '21.12', value: 240 },
      { key: '2026-12-28', label: '28.12', value: 200 },
    ]);
    expect(aggregateSeries(data.series, 'orders', 'week').map((point) => point.value)).toEqual([
      6, 5,
    ]);

    const byMonth = aggregateSeries(data.series, 'gmvBought', 'month');
    expect(byMonth).toEqual([{ key: '2026-12', label: 'Декабрь 2026', value: 440 }]);
    const crossMonth = aggregateSeries(
      [
        day('2026-12-31', { gmvBought: 100, grossProfit: 30 }),
        day('2027-01-01', { gmvBought: 200, grossProfit: 100 }),
      ],
      'gmvBought',
      'month',
    );
    expect(crossMonth).toEqual([
      { key: '2026-12', label: 'Декабрь 2026', value: 100 },
      { key: '2027-01', label: 'Январь 2027', value: 200 },
    ]);
  });

  it('computes ratio metrics for aggregated buckets and handles zero denominators', () => {
    const data = summary();
    const margin = aggregateSeries(data.series, 'grossMarginPercent', 'week');
    expect(margin[0]?.value).toBeCloseTo((140 / 240) * 100);
    expect(margin[1]?.value).toBeCloseTo(70);

    const averageCheck = aggregateSeries(data.series, 'averageCheck', 'day');
    expect(averageCheck.map((point) => point.value)).toEqual([50, 50, null, 60]);
    const weeklyCheck = aggregateSeries(data.series, 'averageCheck', 'week');
    expect(weeklyCheck[0]?.value).toBeCloseTo(350 / 6);
    expect(weeklyCheck[1]?.value).toBeCloseTo(300 / 5);
  });

  it('returns no time series for categorical groupings', () => {
    expect(aggregateSeries(summary().series, 'gmvBought', 'category')).toEqual([]);
  });

  it('builds sorted breakdowns for categories, marketplaces and SKUs', () => {
    const data = summary();
    expect(buildBreakdown(data, 'gmvBought', 'category')).toEqual([
      { key: 'Одежда', label: 'Одежда', value: 900 },
      { key: 'Обувь', label: 'Обувь', value: 300 },
      { key: 'Аксессуары', label: 'Аксессуары', value: 0 },
    ]);
    expect(buildBreakdown(data, 'grossMarginPercent', 'category').map((row) => row.key)).toEqual([
      'Одежда',
      'Обувь',
      'Аксессуары',
    ]);
    expect(buildBreakdown(data, 'gmvBought', 'marketplace')).toEqual([
      { key: 'ozon', label: 'Ozon', value: 600 },
      { key: 'wb', label: 'WB', value: 400 },
    ]);
    expect(buildBreakdown(data, 'gmvBought', 'sku')).toEqual([
      { key: 'ozon:p2', label: 'Худи', value: 700 },
      { key: 'wb:p1', label: 'TSH-01', value: 300 },
      { key: 'wb:p3', label: 'NO-GMV', value: 0 },
    ]);
    expect(buildBreakdown(data, 'gmvBought', 'week').map((row) => row.key)).toEqual([
      '2026-12-21',
      '2026-12-28',
    ]);
  });

  it('builds comparisons aligned by key or by index', () => {
    const current = [
      { key: 'Одежда', label: 'Одежда', value: 900 },
      { key: 'Обувь', label: 'Обувь', value: 300 },
      { key: 'Аксессуары', label: 'Аксессуары', value: null },
    ];
    const previous = [
      { key: 'Обувь', label: 'Обувь', value: 250 },
      { key: 'Одежда', label: 'Одежда', value: 600 },
      { key: 'Аксессуары', label: 'Аксессуары', value: 0 },
    ];
    const byKey = buildComparison(current, previous);
    expect(byKey).toEqual([
      { key: 'Одежда', label: 'Одежда', current: 900, previous: 600, deltaPercent: 50 },
      { key: 'Обувь', label: 'Обувь', current: 300, previous: 250, deltaPercent: 20 },
      {
        key: 'Аксессуары',
        label: 'Аксессуары',
        current: null,
        previous: 0,
        deltaPercent: null,
      },
    ]);

    const currentSeries = [
      { key: '2026-12-21', label: '21.12', value: 100 },
      { key: '2026-12-22', label: '22.12', value: 50 },
    ];
    const previousSeries = [
      { key: '2026-12-19', label: '19.12', value: 80 },
      { key: '2026-12-20', label: '20.12', value: 100 },
    ];
    expect(buildComparison(currentSeries, previousSeries, 'index')).toEqual([
      { key: '2026-12-21', label: '21.12', current: 100, previous: 80, deltaPercent: 25 },
      { key: '2026-12-22', label: '22.12', current: 50, previous: 100, deltaPercent: -50 },
    ]);
  });

  it('limits chart types by grouping', () => {
    expect(availableChartTypes('day')).toEqual(['line', 'area', 'bar', 'stackedBar']);
    expect(availableChartTypes('month')).toEqual(['line', 'area', 'bar', 'stackedBar']);
    expect(availableChartTypes('category')).toEqual(['bar', 'horizontalBar', 'stackedBar']);
    expect(availableChartTypes('sku')).toEqual(['bar', 'horizontalBar', 'stackedBar']);
    expect(defaultChartType('week')).toBe('line');
    expect(defaultChartType('marketplace')).toBe('bar');
  });

  it('calculates the previous equal period', () => {
    expect(previousPeriod({ from: '2026-11-29', to: '2026-12-28', preset: 30 })).toEqual({
      from: '2026-10-30',
      to: '2026-11-28',
      preset: null,
    });
    expect(previousPeriod({ from: '2026-12-01', to: '2026-12-01', preset: null })).toEqual({
      from: '2026-11-30',
      to: '2026-11-30',
      preset: null,
    });
  });

  it('parses query params with defaults and validation', () => {
    expect(parseAnalyticsQuery({ get: () => null }, '2026-12-28')).toEqual({
      period: { from: '2026-11-29', to: '2026-12-28', preset: 30 },
      marketplace: '',
      metric: 'gmvBought',
      secondaryMetric: '',
      groupBy: 'day',
      chartType: 'line',
      compare: true,
    });

    const parsed = parseAnalyticsQuery(
      {
        get: (name: string) =>
          ({
            from: '2026-12-01',
            to: '2026-12-15',
            marketplace: 'ozon',
            metric: 'grossProfit',
            secondary: 'averageCheck',
            groupBy: 'category',
            chartType: 'horizontalBar',
            compare: '0',
          })[name] ?? null,
      },
      '2026-12-28',
    );
    expect(parsed).toEqual({
      period: { from: '2026-12-01', to: '2026-12-15', preset: null },
      marketplace: 'ozon',
      metric: 'grossProfit',
      secondaryMetric: 'averageCheck',
      groupBy: 'category',
      chartType: 'horizontalBar',
      compare: false,
    });

    const invalid = parseAnalyticsQuery(
      {
        get: (name: string) =>
          ({
            from: '2026-13-01',
            to: '2026-12-15',
            marketplace: 'unknown',
            metric: 'bogus',
            secondary: 'gmvBought',
            groupBy: 'category',
            chartType: 'line',
            compare: 'maybe',
          })[name] ?? null,
      },
      '2026-12-28',
    );
    expect(invalid).toEqual({
      period: { from: '2026-11-29', to: '2026-12-28', preset: 30 },
      marketplace: '',
      metric: 'gmvBought',
      secondaryMetric: '',
      groupBy: 'category',
      chartType: 'bar',
      compare: true,
    });
  });

  it('serializes state into query params and round-trips it', () => {
    const query = toAnalyticsQuery(baseState);
    expect(query).toEqual({
      from: '2026-12-01',
      to: '2026-12-15',
      marketplace: 'ozon',
      metric: 'gmvBought',
      secondary: 'grossProfit',
      groupBy: 'category',
      chartType: 'horizontalBar',
      compare: '1',
    });
    const parsed = parseAnalyticsQuery(
      { get: (name: string) => query[name] ?? null },
      '2026-12-28',
    );
    expect(parsed).toEqual(baseState);

    const minimal = toAnalyticsQuery({
      ...baseState,
      marketplace: '',
      secondaryMetric: '',
      compare: false,
      chartType: 'bar',
      groupBy: 'day',
    });
    expect(minimal['marketplace']).toBeUndefined();
    expect(minimal['secondary']).toBeUndefined();
    expect(minimal['compare']).toBe('0');
  });
});
