import type {
  DailyMetrics,
  MarketplaceValue,
  PnlMetrics,
  SummaryResponse,
} from '../../core/api/api.models';
import { percentChange } from '../../shared/format/percent-change';
import {
  addDays,
  moscowToday,
  periodForPreset,
  periodValidationError,
  type PeriodRange,
} from '../../shared/format/period';

export type AnalyticsMetricKey =
  | 'gmvOrdered'
  | 'gmvBought'
  | 'grossProfit'
  | 'grossMarginPercent'
  | 'orders'
  | 'buyouts'
  | 'cancellations'
  | 'returns'
  | 'averageCheck'
  | 'cogs';

export type AnalyticsGroupBy = 'day' | 'week' | 'month' | 'category' | 'marketplace' | 'sku';
export type AnalyticsChartType = 'line' | 'area' | 'bar' | 'horizontalBar' | 'stackedBar';
export type AnalyticsMetricFormat = 'money' | 'count' | 'percent';

export interface AnalyticsMetricOption {
  key: AnalyticsMetricKey;
  label: string;
  shortLabel: string;
  format: AnalyticsMetricFormat;
}

export interface AnalyticsOption<T extends string> {
  key: T;
  label: string;
}

export const ANALYTICS_METRICS: readonly AnalyticsMetricOption[] = [
  { key: 'gmvOrdered', label: 'GMV заказанный, ₽', shortLabel: 'GMV заказанный', format: 'money' },
  { key: 'gmvBought', label: 'GMV выкупленный, ₽', shortLabel: 'GMV выкупленный', format: 'money' },
  {
    key: 'grossProfit',
    label: 'Валовая прибыль, ₽',
    shortLabel: 'Валовая прибыль',
    format: 'money',
  },
  { key: 'grossMarginPercent', label: 'Маржа, %', shortLabel: 'Маржа', format: 'percent' },
  { key: 'orders', label: 'Заказы, шт.', shortLabel: 'Заказы', format: 'count' },
  { key: 'buyouts', label: 'Выкупы, шт.', shortLabel: 'Выкупы', format: 'count' },
  { key: 'cancellations', label: 'Отмены, шт.', shortLabel: 'Отмены', format: 'count' },
  { key: 'returns', label: 'Возвраты, шт.', shortLabel: 'Возвраты', format: 'count' },
  { key: 'averageCheck', label: 'Средний чек, ₽', shortLabel: 'Средний чек', format: 'money' },
  { key: 'cogs', label: 'Себестоимость (COGS), ₽', shortLabel: 'Себестоимость', format: 'money' },
];

export const ANALYTICS_GROUPS: readonly AnalyticsOption<AnalyticsGroupBy>[] = [
  { key: 'day', label: 'По дням' },
  { key: 'week', label: 'По неделям' },
  { key: 'month', label: 'По месяцам' },
  { key: 'category', label: 'По категориям' },
  { key: 'marketplace', label: 'По маркетплейсам' },
  { key: 'sku', label: 'По SKU' },
];

export const ANALYTICS_CHART_TYPES: readonly AnalyticsOption<AnalyticsChartType>[] = [
  { key: 'line', label: 'Линейный' },
  { key: 'area', label: 'С областями' },
  { key: 'bar', label: 'Столбчатый' },
  { key: 'horizontalBar', label: 'Горизонтальный' },
  { key: 'stackedBar', label: 'С накоплением' },
];

export interface AnalyticsPoint {
  key: string;
  label: string;
  value: number | null;
}

export type AnalyticsSeriesPoint = AnalyticsPoint;
export type AnalyticsBreakdownRow = AnalyticsPoint;

export interface AnalyticsComparisonRow {
  key: string;
  label: string;
  current: number | null;
  previous: number | null;
  deltaPercent: number | null;
}

export interface AnalyticsQueryState {
  period: PeriodRange;
  marketplace: '' | MarketplaceValue;
  metric: AnalyticsMetricKey;
  secondaryMetric: '' | AnalyticsMetricKey;
  groupBy: AnalyticsGroupBy;
  chartType: AnalyticsChartType;
  compare: boolean;
}

export interface QueryParamReader {
  get(name: string): string | null;
}

const METRIC_KEYS = ANALYTICS_METRICS.map((metric) => metric.key);
const GROUP_KEYS = ANALYTICS_GROUPS.map((group) => group.key);
const CHART_KEYS = ANALYTICS_CHART_TYPES.map((chart) => chart.key);
const TIME_GROUPINGS: readonly AnalyticsGroupBy[] = ['day', 'week', 'month'];
const MONTH_NAMES = [
  'Январь',
  'Февраль',
  'Март',
  'Апрель',
  'Май',
  'Июнь',
  'Июль',
  'Август',
  'Сентябрь',
  'Октябрь',
  'Ноябрь',
  'Декабрь',
];

interface SeriesBucket {
  gmvOrdered: number;
  gmvBought: number;
  grossProfit: number;
  orders: number;
  buyouts: number;
  cancellations: number;
  returns: number;
  cogs: number;
}

export function metricDefinition(metric: AnalyticsMetricKey): AnalyticsMetricOption {
  return ANALYTICS_METRICS.find((option) => option.key === metric) ?? ANALYTICS_METRICS[1]!;
}

export function groupDefinition(groupBy: AnalyticsGroupBy): AnalyticsOption<AnalyticsGroupBy> {
  return ANALYTICS_GROUPS.find((option) => option.key === groupBy) ?? ANALYTICS_GROUPS[0]!;
}

export function chartDefinition(
  chartType: AnalyticsChartType,
): AnalyticsOption<AnalyticsChartType> {
  return (
    ANALYTICS_CHART_TYPES.find((option) => option.key === chartType) ?? ANALYTICS_CHART_TYPES[0]!
  );
}

export function isTimeGrouping(groupBy: AnalyticsGroupBy): boolean {
  return TIME_GROUPINGS.includes(groupBy);
}

export function availableChartTypes(groupBy: AnalyticsGroupBy): AnalyticsChartType[] {
  return isTimeGrouping(groupBy)
    ? ['line', 'area', 'bar', 'stackedBar']
    : ['bar', 'horizontalBar', 'stackedBar'];
}

export function defaultChartType(groupBy: AnalyticsGroupBy): AnalyticsChartType {
  return isTimeGrouping(groupBy) ? 'line' : 'bar';
}

export function aggregateSeries(
  series: DailyMetrics[],
  metric: AnalyticsMetricKey,
  groupBy: AnalyticsGroupBy,
): AnalyticsSeriesPoint[] {
  if (!isTimeGrouping(groupBy)) {
    return [];
  }

  const buckets = new Map<string, SeriesBucket>();
  for (const point of series) {
    const key = bucketKey(point.date, groupBy);
    const bucket = buckets.get(key) ?? {
      gmvOrdered: 0,
      gmvBought: 0,
      grossProfit: 0,
      orders: 0,
      buyouts: 0,
      cancellations: 0,
      returns: 0,
      cogs: 0,
    };
    bucket.gmvOrdered += point.gmvOrdered;
    bucket.gmvBought += point.gmvBought;
    bucket.grossProfit += point.grossProfit;
    bucket.orders += point.orders;
    bucket.buyouts += point.buyouts;
    bucket.cancellations += point.cancellations;
    bucket.returns += point.returns;
    bucket.cogs += point.cogs;
    buckets.set(key, bucket);
  }

  return [...buckets.entries()]
    .sort(([left], [right]) => left.localeCompare(right))
    .map(([key, bucket]) => ({
      key,
      label: bucketLabel(key, groupBy),
      value: bucketValue(bucket, metric),
    }));
}

export function buildBreakdown(
  summary: SummaryResponse,
  metric: AnalyticsMetricKey,
  groupBy: AnalyticsGroupBy,
): AnalyticsBreakdownRow[] {
  if (isTimeGrouping(groupBy)) {
    return aggregateSeries(summary.series, metric, groupBy);
  }

  let rows: AnalyticsBreakdownRow[];
  if (groupBy === 'category') {
    rows = summary.byCategory.map((row) => ({
      key: row.category,
      label: row.category || 'Без категории',
      value: metricValue(row.metrics, metric),
    }));
  } else if (groupBy === 'marketplace') {
    rows = summary.byMarketplace.map((row) => ({
      key: row.marketplace,
      label: marketplaceLabel(row.marketplace),
      value: metricValue(row.metrics, metric),
    }));
  } else {
    rows = summary.bySku.map((row) => ({
      key: `${row.marketplace}:${row.productId}`,
      label: row.vendorCode ?? row.title ?? row.productId,
      value: metricValue(row.metrics, metric),
    }));
  }

  return rows.sort(compareRowsDesc);
}

export function buildComparison(
  current: AnalyticsPoint[],
  previous: AnalyticsPoint[],
  align: 'key' | 'index' = 'key',
): AnalyticsComparisonRow[] {
  const previousByKey = new Map(previous.map((point) => [point.key, point]));
  return current.map((row, index) => {
    const match = align === 'index' ? previous[index] : previousByKey.get(row.key);
    const previousValue = match?.value ?? null;
    const deltaPercent =
      row.value !== null && previousValue !== null ? percentChange(row.value, previousValue) : null;
    return {
      key: row.key,
      label: row.label,
      current: row.value,
      previous: previousValue,
      deltaPercent,
    };
  });
}

export function previousPeriod(period: PeriodRange): PeriodRange {
  const fromMs = Date.parse(`${period.from}T00:00:00.000Z`);
  const toMs = Date.parse(`${period.to}T00:00:00.000Z`);
  const days = Math.max(1, Math.round((toMs - fromMs) / 86_400_000) + 1);
  return {
    from: addDays(period.from, -days),
    to: addDays(period.from, -1),
    preset: null,
  };
}

export function parseAnalyticsQuery(
  params: QueryParamReader,
  today: string = moscowToday(),
): AnalyticsQueryState {
  const from = params.get('from')?.trim() ?? '';
  const to = params.get('to')?.trim() ?? '';
  let period = periodForPreset(30, today);
  if (from && to && periodValidationError({ from, to }, today) === null) {
    const preset =
      ([7, 30, 90] as const).find((candidate) => {
        const range = periodForPreset(candidate, today);
        return range.from === from && range.to === to;
      }) ?? null;
    period = { from, to, preset };
  }

  const marketplaceParam = params.get('marketplace');
  const marketplace: '' | MarketplaceValue =
    marketplaceParam === 'wb' || marketplaceParam === 'ozon' ? marketplaceParam : '';

  const metricParam = params.get('metric');
  const metric: AnalyticsMetricKey = isMetricKey(metricParam) ? metricParam : 'gmvBought';
  const secondaryParam = params.get('secondary');
  const secondaryMetric: '' | AnalyticsMetricKey =
    isMetricKey(secondaryParam) && secondaryParam !== metric ? secondaryParam : '';

  const groupParam = params.get('groupBy');
  const groupBy: AnalyticsGroupBy = isGroupKey(groupParam) ? groupParam : 'day';
  const chartParam = params.get('chartType');
  const allowedCharts = availableChartTypes(groupBy);
  const chartType: AnalyticsChartType =
    isChartKey(chartParam) && allowedCharts.includes(chartParam)
      ? chartParam
      : defaultChartType(groupBy);
  const compareParam = params.get('compare');
  const compare = compareParam !== '0' && compareParam !== 'false';

  return { period, marketplace, metric, secondaryMetric, groupBy, chartType, compare };
}

export function toAnalyticsQuery(state: AnalyticsQueryState): Record<string, string> {
  const query: Record<string, string> = {
    from: state.period.from,
    to: state.period.to,
    metric: state.metric,
    groupBy: state.groupBy,
    chartType: state.chartType,
    compare: state.compare ? '1' : '0',
  };
  if (state.marketplace) {
    query['marketplace'] = state.marketplace;
  }
  if (state.secondaryMetric) {
    query['secondary'] = state.secondaryMetric;
  }
  return query;
}

export function metricValue(metrics: PnlMetrics, metric: AnalyticsMetricKey): number | null {
  return metrics[metric];
}

export function marketplaceLabel(marketplace: string): string {
  if (marketplace === 'wb') {
    return 'WB';
  }
  if (marketplace === 'ozon') {
    return 'Ozon';
  }
  return marketplace;
}

function bucketKey(date: string, groupBy: AnalyticsGroupBy): string {
  if (groupBy === 'day') {
    return date;
  }
  if (groupBy === 'week') {
    return shiftToMonday(date);
  }
  return date.slice(0, 7);
}

function bucketLabel(key: string, groupBy: AnalyticsGroupBy): string {
  if (groupBy === 'day' || groupBy === 'week') {
    return `${key.slice(8, 10)}.${key.slice(5, 7)}`;
  }
  const [year, month] = key.split('-');
  const index = Number(month) - 1;
  return `${MONTH_NAMES[index] ?? month} ${year}`;
}

function shiftToMonday(date: string): string {
  const value = new Date(`${date}T00:00:00.000Z`);
  const offset = (value.getUTCDay() + 6) % 7;
  value.setUTCDate(value.getUTCDate() - offset);
  return value.toISOString().slice(0, 10);
}

function bucketValue(bucket: SeriesBucket, metric: AnalyticsMetricKey): number | null {
  switch (metric) {
    case 'gmvOrdered':
      return bucket.gmvOrdered;
    case 'gmvBought':
      return bucket.gmvBought;
    case 'grossProfit':
      return bucket.grossProfit;
    case 'grossMarginPercent':
      return bucket.gmvBought > 0 ? (bucket.grossProfit / bucket.gmvBought) * 100 : null;
    case 'orders':
      return bucket.orders;
    case 'buyouts':
      return bucket.buyouts;
    case 'cancellations':
      return bucket.cancellations;
    case 'returns':
      return bucket.returns;
    case 'averageCheck':
      return bucket.orders > 0 ? bucket.gmvOrdered / bucket.orders : null;
    case 'cogs':
      return bucket.cogs;
  }
}

function compareRowsDesc(left: AnalyticsBreakdownRow, right: AnalyticsBreakdownRow): number {
  if (left.value === null && right.value === null) {
    return left.label.localeCompare(right.label, 'ru');
  }
  if (left.value === null) {
    return 1;
  }
  if (right.value === null) {
    return -1;
  }
  if (right.value !== left.value) {
    return right.value - left.value;
  }
  return left.label.localeCompare(right.label, 'ru');
}

function isMetricKey(value: string | null): value is AnalyticsMetricKey {
  return value !== null && METRIC_KEYS.includes(value as AnalyticsMetricKey);
}

function isGroupKey(value: string | null): value is AnalyticsGroupBy {
  return value !== null && GROUP_KEYS.includes(value as AnalyticsGroupBy);
}

function isChartKey(value: string | null): value is AnalyticsChartType {
  return value !== null && CHART_KEYS.includes(value as AnalyticsChartType);
}
