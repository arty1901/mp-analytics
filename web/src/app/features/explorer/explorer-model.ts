import type {
  AssortmentResponse,
  CostHistory,
  FinanceResponse,
  MarketplaceValue,
  StocksResponse,
  SummaryResponse,
} from '../../core/api/api.models';
import {
  moscowToday,
  periodForPreset,
  periodValidationError,
  type PeriodRange,
} from '../../shared/format/period';

export type ExplorerDatasetId = 'sku' | 'assortment' | 'stocks' | 'finance-operations' | 'costs';

export type ExplorerColumnKind =
  'text' | 'integer' | 'decimal' | 'money' | 'percent' | 'date' | 'boolean';

export type ExplorerValue = string | number | boolean | null | undefined;
export type ExplorerRow = Record<string, ExplorerValue>;

export interface ExplorerColumn {
  key: string;
  label: string;
  kind: ExplorerColumnKind;
  getValue: (row: ExplorerRow) => ExplorerValue;
}

export interface ExplorerSortRule {
  key: string;
  direction: 'asc' | 'desc';
}

export interface ExplorerGroup {
  key: string;
  label: string;
  rows: ExplorerRow[];
  count: number;
  summary: Record<string, number | null>;
}

export interface ExplorerDatasetDefinition {
  id: ExplorerDatasetId;
  label: string;
  description: string;
  columns: ExplorerColumn[];
}

export interface ExplorerPage {
  rows: ExplorerRow[];
  page: number;
  pageSize: number;
  total: number;
  totalPages: number;
}

export interface VirtualWindow {
  startIndex: number;
  endIndex: number;
  topSpacer: number;
  bottomSpacer: number;
  rows: ExplorerRow[];
}

export interface ExplorerQueryState {
  dataset: ExplorerDatasetId;
  period: PeriodRange;
  marketplace: '' | MarketplaceValue;
  category: string;
  search: string;
  groupBy: string;
  density: 'standard' | 'compact';
  sort: ExplorerSortRule[];
  hidden: string[];
}

export interface QueryParamReader {
  get(name: string): string | null;
}

function col(key: string, label: string, kind: ExplorerColumnKind): ExplorerColumn {
  return {
    key,
    label,
    kind,
    getValue: (row) => row[key],
  };
}

const SKU_COLUMNS: ExplorerColumn[] = [
  col('sku', 'SKU', 'text'),
  col('title', 'Название', 'text'),
  col('category', 'Категория', 'text'),
  col('marketplace', 'Маркетплейс', 'text'),
  col('orders', 'Заказы, шт.', 'integer'),
  col('buyouts', 'Выкупы, шт.', 'integer'),
  col('cancellations', 'Отмены, шт.', 'integer'),
  col('returns', 'Возвраты, шт.', 'integer'),
  col('gmvOrdered', 'GMV заказанный, ₽', 'money'),
  col('gmvBought', 'GMV выкупленный, ₽', 'money'),
  col('cogs', 'Себестоимость, ₽', 'money'),
  col('grossProfit', 'Валовая прибыль, ₽', 'money'),
  col('grossMarginPercent', 'Маржа', 'percent'),
  col('averageCheck', 'Средний чек, ₽', 'money'),
  col('unitsWithoutCost', 'Ед. без себестоимости', 'integer'),
  col('cogsComplete', 'Себестоимость указана', 'boolean'),
];

const ASSORTMENT_COLUMNS: ExplorerColumn[] = [
  col('sku', 'SKU', 'text'),
  col('title', 'Название', 'text'),
  col('category', 'Категория', 'text'),
  col('marketplace', 'Маркетплейс', 'text'),
  col('abcRevenue', 'ABC (выручка)', 'text'),
  col('abcProfit', 'ABC (прибыль)', 'text'),
  col('xyz', 'XYZ', 'text'),
  col('gmvBought', 'GMV выкупленный, ₽', 'money'),
  col('cogs', 'Себестоимость, ₽', 'money'),
  col('grossProfit', 'Валовая прибыль, ₽', 'money'),
  col('grossMarginPercent', 'Маржа', 'percent'),
  col('unitsBought', 'Выкуплено, ед.', 'integer'),
  col('gmvSharePercent', 'Доля GMV', 'percent'),
  col('grossProfitSharePercent', 'Доля прибыли', 'percent'),
  col('coefficientOfVariationPercent', 'CV, %', 'percent'),
  col('latestStock', 'Остаток, шт.', 'integer'),
  col('deadStock', 'Неликвид', 'boolean'),
  col('isNew', 'Новинка', 'boolean'),
  col('cogsComplete', 'Себестоимость указана', 'boolean'),
];

const STOCK_COLUMNS: ExplorerColumn[] = [
  col('sku', 'SKU', 'text'),
  col('title', 'Название', 'text'),
  col('category', 'Категория', 'text'),
  col('marketplace', 'Маркетплейс', 'text'),
  col('currentStock', 'Остаток, шт.', 'integer'),
  col('daysOfCover', 'Покрытие, дн.', 'decimal'),
  col('turnoverDays', 'Оборот, дн.', 'decimal'),
  col('avgDailySales', 'Продажи в день', 'decimal'),
  col('oosDays', 'OOS, дн.', 'integer'),
  col('observedDays', 'Наблюдений, дн.', 'integer'),
  col('lostSalesUnits', 'Упущенные продажи, шт.', 'integer'),
  col('lostSalesEstimate', 'Оценка упущенных продаж, ₽', 'money'),
  col('stockValue', 'Стоимость остатка, ₽', 'money'),
  col('gmvBought', 'GMV выкупленный, ₽', 'money'),
  col('cogs', 'Себестоимость, ₽', 'money'),
  col('stockKnown', 'Остаток известен', 'boolean'),
  col('warehouses', 'Склады', 'text'),
  col('cogsComplete', 'Себестоимость указана', 'boolean'),
];

const FINANCE_OPERATION_COLUMNS: ExplorerColumn[] = [
  col('operationDate', 'Дата', 'date'),
  col('marketplace', 'Маркетплейс', 'text'),
  col('operationTypeLabel', 'Тип операции', 'text'),
  col('orderNumber', 'Заказ', 'text'),
  col('sku', 'SKU', 'text'),
  col('amount', 'Сумма, ₽', 'money'),
];

const COST_COLUMNS: ExplorerColumn[] = [
  col('sku', 'SKU', 'text'),
  col('cost', 'Себестоимость, ₽', 'money'),
  col('packagingCost', 'Упаковка, ₽', 'money'),
  col('otherCosts', 'Прочие расходы, ₽', 'money'),
  col('totalUnitCost', 'Итого за ед., ₽', 'money'),
  col('effectiveFrom', 'Действует с', 'date'),
  col('note', 'Комментарий', 'text'),
  col('createdBy', 'Автор', 'text'),
];

export const EXPLORER_DATASETS: readonly ExplorerDatasetDefinition[] = [
  {
    id: 'sku',
    label: 'SKU: продажи и прибыль',
    description: 'Агрегаты P&L по SKU за выбранный период',
    columns: SKU_COLUMNS,
  },
  {
    id: 'assortment',
    label: 'Ассортимент ABC/XYZ',
    description: 'ABC/XYZ-классификация, неликвид и новинки по SKU',
    columns: ASSORTMENT_COLUMNS,
  },
  {
    id: 'stocks',
    label: 'Стоки и OOS',
    description: 'Остатки, покрытие, OOS-дни и упущенные продажи по SKU',
    columns: STOCK_COLUMNS,
  },
  {
    id: 'finance-operations',
    label: 'Финансовые операции',
    description: 'Операции начислений и удержаний за период',
    columns: FINANCE_OPERATION_COLUMNS,
  },
  {
    id: 'costs',
    label: 'Себестоимость',
    description: 'Текущие записи себестоимости по SKU',
    columns: COST_COLUMNS,
  },
];

export function explorerDatasetDefinition(dataset: ExplorerDatasetId): ExplorerDatasetDefinition {
  return EXPLORER_DATASETS.find((item) => item.id === dataset) ?? EXPLORER_DATASETS[0]!;
}

export function buildSkuRows(summary: SummaryResponse): ExplorerRow[] {
  return summary.bySku.map((row) => ({
    id: `${row.marketplace}:${row.productId}`,
    marketplace: row.marketplace,
    sku: row.vendorCode,
    title: row.title,
    category: row.category,
    orders: row.metrics.orders,
    buyouts: row.metrics.buyouts,
    cancellations: row.metrics.cancellations,
    returns: row.metrics.returns,
    gmvOrdered: row.metrics.gmvOrdered,
    gmvBought: row.metrics.gmvBought,
    cogs: row.metrics.cogs,
    grossProfit: row.metrics.grossProfit,
    grossMarginPercent: row.metrics.grossMarginPercent,
    averageCheck: row.metrics.averageCheck,
    unitsWithoutCost: row.metrics.unitsWithoutCost,
    cogsComplete: row.metrics.cogsComplete,
  }));
}

export function buildAssortmentRows(response: AssortmentResponse): ExplorerRow[] {
  return response.bySku.map((row) => ({
    id: `${row.marketplace}:${row.productId}`,
    marketplace: row.marketplace,
    sku: row.vendorCode,
    title: row.title,
    category: row.category,
    abcRevenue: row.abcRevenue,
    abcProfit: row.abcProfit,
    xyz: row.xyz,
    gmvBought: row.gmvBought,
    cogs: row.cogs,
    grossProfit: row.grossProfit,
    grossMarginPercent: row.grossMarginPercent,
    unitsBought: row.unitsBought,
    gmvSharePercent: row.gmvSharePercent,
    grossProfitSharePercent: row.grossProfitSharePercent,
    coefficientOfVariationPercent: row.coefficientOfVariationPercent,
    latestStock: row.latestStock,
    deadStock: row.deadStock,
    isNew: row.isNew,
    cogsComplete: row.cogsComplete,
  }));
}

export function buildStockRows(response: StocksResponse): ExplorerRow[] {
  return response.bySku.map((row) => ({
    id: `${row.marketplace}:${row.productId}`,
    marketplace: row.marketplace,
    sku: row.vendorCode,
    title: row.title,
    category: row.category,
    currentStock: row.currentStock,
    daysOfCover: row.daysOfCover,
    turnoverDays: row.turnoverDays,
    avgDailySales: row.avgDailySales,
    oosDays: row.oosDays,
    observedDays: row.observedDays,
    lostSalesUnits: row.lostSalesUnits,
    lostSalesEstimate: row.lostSalesEstimate,
    stockValue: row.stockValue,
    gmvBought: row.gmvBought,
    cogs: row.cogs,
    stockKnown: row.stockKnown,
    warehouses: row.warehouses
      .map((warehouse) => `${warehouse.warehouse} (${warehouse.quantity})`)
      .join(', '),
    cogsComplete: row.cogsComplete,
  }));
}

export function buildFinanceOperationRows(response: FinanceResponse): ExplorerRow[] {
  return response.operations.map((operation, index) => ({
    id: `${operation.operationDate}:${operation.marketplace}:${operation.operationType}:${operation.orderNumber ?? ''}:${operation.vendorCode ?? ''}:${index}`,
    operationDate: operation.operationDate,
    marketplace: operation.marketplace,
    operationTypeLabel: operation.operationTypeLabel,
    orderNumber: operation.orderNumber,
    sku: operation.vendorCode,
    amount: operation.amount,
  }));
}

export function buildCostRows(history: CostHistory[]): ExplorerRow[] {
  return history.map((cost) => ({
    id: cost.id,
    sku: cost.sku,
    cost: cost.cost,
    packagingCost: cost.packagingCost,
    otherCosts: cost.otherCosts,
    totalUnitCost: cost.totalUnitCost,
    effectiveFrom: cost.effectiveFrom,
    note: cost.note,
    createdBy: cost.createdBy,
  }));
}

export function applySearch(
  rows: ExplorerRow[],
  search: string,
  columns: ExplorerColumn[],
): ExplorerRow[] {
  const tokens = search.trim().toLowerCase().split(/\s+/).filter(Boolean);
  if (tokens.length === 0) {
    return rows;
  }
  return rows.filter((row) => {
    const haystack = columns
      .map((column) => String(column.getValue(row) ?? ''))
      .join(' ')
      .toLowerCase();
    return tokens.every((token) => haystack.includes(token));
  });
}

export function applyColumnFilters(
  rows: ExplorerRow[],
  filters: Record<string, string>,
): ExplorerRow[] {
  const active = Object.entries(filters)
    .map(([key, value]) => [key, value.trim().toLowerCase()] as const)
    .filter(([, value]) => value.length > 0);
  if (active.length === 0) {
    return rows;
  }
  return rows.filter((row) =>
    active.every(([key, filter]) =>
      String(row[key] ?? '')
        .toLowerCase()
        .includes(filter),
    ),
  );
}

export function applySort(
  rows: ExplorerRow[],
  sortRules: ExplorerSortRule[],
  columns: ExplorerColumn[],
): ExplorerRow[] {
  const columnMap = new Map(columns.map((column) => [column.key, column]));
  const activeRules = sortRules.filter((rule) => columnMap.has(rule.key));
  if (activeRules.length === 0) {
    return rows;
  }
  return rows
    .map((row, index) => ({ row, index }))
    .sort((left, right) => {
      for (const rule of activeRules) {
        const column = columnMap.get(rule.key)!;
        const comparison = compareValues(
          column.getValue(left.row),
          column.getValue(right.row),
          rule.direction,
        );
        if (comparison !== 0) {
          return comparison;
        }
      }
      return left.index - right.index;
    })
    .map((entry) => entry.row);
}

export function groupRows(
  rows: ExplorerRow[],
  groupKey: string,
  columns: ExplorerColumn[],
): ExplorerGroup[] {
  if (!groupKey) {
    return [];
  }
  const groupColumn = columns.find((column) => column.key === groupKey);
  if (!groupColumn) {
    return [];
  }
  const numericColumns = columns.filter((column) =>
    (['money', 'integer', 'decimal', 'percent'] as const).includes(
      column.kind as 'money' | 'integer' | 'decimal' | 'percent',
    ),
  );
  const groups = new Map<string, { key: string; label: string; rows: ExplorerRow[] }>();
  for (const row of rows) {
    const raw = groupColumn.getValue(row);
    const label =
      raw === null || raw === undefined || raw === ''
        ? 'Без значения'
        : typeof raw === 'boolean'
          ? raw
            ? 'Да'
            : 'Нет'
          : String(raw);
    const entry = groups.get(label) ?? { key: label, label, rows: [] };
    entry.rows.push(row);
    groups.set(label, entry);
  }
  return [...groups.values()].map((group) => ({
    ...group,
    count: group.rows.length,
    summary: buildSummary(group.rows, numericColumns),
  }));
}

export function paginate(rows: ExplorerRow[], page: number, pageSize: number): ExplorerPage {
  const size = Math.max(1, Math.floor(pageSize) || 1);
  const total = rows.length;
  const totalPages = Math.max(1, Math.ceil(total / size));
  const clampedPage = Math.min(Math.max(1, Math.floor(page)), totalPages);
  const start = (clampedPage - 1) * size;
  return {
    rows: rows.slice(start, start + size),
    page: clampedPage,
    pageSize: size,
    total,
    totalPages,
  };
}

export function virtualWindow(
  rows: ExplorerRow[],
  scrollTop: number,
  viewportHeight: number,
  rowHeight: number,
  overscan: number,
): VirtualWindow {
  if (rows.length === 0) {
    return { startIndex: 0, endIndex: 0, topSpacer: 0, bottomSpacer: 0, rows: [] };
  }
  const height = Math.max(1, rowHeight);
  const viewport = Math.max(0, viewportHeight);
  const maxScroll = Math.max(0, rows.length * height - viewport);
  const safeScrollTop = Math.min(Math.max(0, scrollTop), maxScroll);
  const visibleStart = Math.floor(safeScrollTop / height);
  const visibleEnd = Math.ceil((safeScrollTop + viewport) / height);
  const safeOverscan = Math.max(0, Math.floor(overscan));
  const startIndex = Math.max(0, visibleStart - safeOverscan);
  const endIndex = Math.min(rows.length, Math.max(startIndex, visibleEnd + safeOverscan));
  return {
    startIndex,
    endIndex,
    topSpacer: startIndex * height,
    bottomSpacer: Math.max(0, (rows.length - endIndex) * height),
    rows: rows.slice(startIndex, endIndex),
  };
}

export function toCsv(rows: ExplorerRow[], columns: ExplorerColumn[]): string {
  const header = columns.map((column) => escapeCsv(column.label)).join(',');
  const lines = rows.map((row) =>
    columns.map((column) => escapeCsv(formatCsvValue(column.getValue(row)))).join(','),
  );
  return [header, ...lines].join('\n');
}

export function parseExplorerQuery(
  params: QueryParamReader,
  today: string = moscowToday(),
): ExplorerQueryState {
  const datasetParam = params.get('dataset');
  const dataset: ExplorerDatasetId = EXPLORER_DATASETS.some((item) => item.id === datasetParam)
    ? (datasetParam as ExplorerDatasetId)
    : 'sku';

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
  const category = params.get('category')?.trim() ?? '';
  const search = params.get('search')?.trim() ?? '';
  const density = params.get('density') === 'compact' ? 'compact' : 'standard';

  const definition = explorerDatasetDefinition(dataset);
  const groupParam = params.get('groupBy');
  const groupBy =
    groupParam &&
    definition.columns.some((column) => column.key === groupParam && column.kind === 'text')
      ? groupParam
      : '';
  const sort = parseSortRules(params.get('sort'), definition.columns);
  const hidden = parseHiddenColumns(params.get('hidden'), definition.columns);

  return {
    dataset,
    period,
    marketplace,
    category,
    search,
    groupBy,
    density,
    sort,
    hidden,
  };
}

export function toExplorerQuery(state: ExplorerQueryState): Record<string, string> {
  const query: Record<string, string> = {
    dataset: state.dataset,
    from: state.period.from,
    to: state.period.to,
    density: state.density,
  };
  if (state.marketplace) {
    query['marketplace'] = state.marketplace;
  }
  if (state.category) {
    query['category'] = state.category;
  }
  if (state.search) {
    query['search'] = state.search;
  }
  if (state.groupBy) {
    query['groupBy'] = state.groupBy;
  }
  const sort = serializeSortRules(state.sort);
  if (sort) {
    query['sort'] = sort;
  }
  if (state.hidden.length > 0) {
    query['hidden'] = state.hidden.join(',');
  }
  return query;
}

export function serializeSortRules(rules: ExplorerSortRule[]): string {
  return rules.map((rule) => `${rule.key}:${rule.direction}`).join(',');
}

export function parseSortRules(
  value: string | null,
  columns: ExplorerColumn[],
): ExplorerSortRule[] {
  if (!value) {
    return [];
  }
  const columnKeys = new Set(columns.map((column) => column.key));
  const rules: ExplorerSortRule[] = [];
  for (const part of value.split(',')) {
    const [key, direction] = part.split(':');
    if (
      key &&
      columnKeys.has(key) &&
      (direction === 'asc' || direction === 'desc') &&
      !rules.some((rule) => rule.key === key)
    ) {
      rules.push({ key, direction });
    }
  }
  return rules;
}

function parseHiddenColumns(value: string | null, columns: ExplorerColumn[]): string[] {
  if (!value) {
    return [];
  }
  const columnKeys = new Set(columns.map((column) => column.key));
  const hidden: string[] = [];
  for (const key of value.split(',')) {
    const trimmed = key.trim();
    if (trimmed && columnKeys.has(trimmed) && !hidden.includes(trimmed)) {
      hidden.push(trimmed);
    }
  }
  return hidden;
}

function compareValues(
  left: ExplorerValue,
  right: ExplorerValue,
  direction: 'asc' | 'desc',
): number {
  const leftEmpty = left === null || left === undefined || left === '';
  const rightEmpty = right === null || right === undefined || right === '';
  if (leftEmpty && rightEmpty) {
    return 0;
  }
  if (leftEmpty) {
    return 1;
  }
  if (rightEmpty) {
    return -1;
  }
  let result: number;
  if (typeof left === 'number' && typeof right === 'number') {
    result = left - right;
  } else if (typeof left === 'boolean' && typeof right === 'boolean') {
    result = Number(left) - Number(right);
  } else {
    result = String(left).localeCompare(String(right), 'ru', {
      numeric: true,
      sensitivity: 'base',
    });
  }
  return direction === 'asc' ? result : -result;
}

function buildSummary(
  rows: ExplorerRow[],
  columns: ExplorerColumn[],
): Record<string, number | null> {
  const summary: Record<string, number | null> = {};
  for (const column of columns) {
    const values = rows
      .map((row) => column.getValue(row))
      .filter((value): value is number => typeof value === 'number' && Number.isFinite(value));
    if (values.length === 0) {
      summary[column.key] = null;
    } else if (column.kind === 'percent') {
      summary[column.key] = values.reduce((sum, value) => sum + value, 0) / values.length;
    } else {
      summary[column.key] = values.reduce((sum, value) => sum + value, 0);
    }
  }
  return summary;
}

function formatCsvValue(value: ExplorerValue): string {
  if (value === null || value === undefined) {
    return '';
  }
  return String(value);
}

function escapeCsv(value: string): string {
  if (/[",\n\r]/.test(value)) {
    return `"${value.replace(/"/g, '""')}"`;
  }
  return value;
}
