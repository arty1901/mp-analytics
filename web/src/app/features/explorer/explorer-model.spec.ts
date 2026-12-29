import type {
  AssortmentResponse,
  CostHistory,
  FinanceResponse,
  PnlMetrics,
  StockSku,
  StocksResponse,
  SummaryResponse,
} from '../../core/api/api.models';
import {
  EXPLORER_DATASETS,
  applyColumnFilters,
  applySearch,
  applySort,
  buildAssortmentRows,
  buildCostRows,
  buildFinanceOperationRows,
  buildSkuRows,
  buildStockRows,
  explorerDatasetDefinition,
  groupRows,
  paginate,
  parseExplorerQuery,
  toCsv,
  toExplorerQuery,
  virtualWindow,
  type ExplorerColumn,
  type ExplorerRow,
  type ExplorerSortRule,
} from './explorer-model';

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

const columns: ExplorerColumn[] = [
  { key: 'name', label: 'Название', kind: 'text', getValue: (row) => row['name'] },
  { key: 'category', label: 'Категория', kind: 'text', getValue: (row) => row['category'] },
  { key: 'amount', label: 'Сумма', kind: 'money', getValue: (row) => row['amount'] },
  { key: 'margin', label: 'Маржа', kind: 'percent', getValue: (row) => row['margin'] },
  { key: 'active', label: 'Активен', kind: 'boolean', getValue: (row) => row['active'] },
];

const sampleRows: ExplorerRow[] = [
  { name: 'SKU-10', category: 'Одежда', amount: 300, margin: 30, active: true },
  { name: 'SKU-2', category: 'Одежда', amount: 100, margin: 10, active: false },
  { name: 'SKU-1', category: 'Обувь', amount: 200, margin: 20, active: true },
  { name: 'SKU-3', category: 'Обувь', amount: null, margin: null, active: null },
  { name: 'SKU-4', category: null, amount: 200, margin: 40, active: false },
];

describe('explorer model', () => {
  it('defines the five datasets with columns', () => {
    expect(EXPLORER_DATASETS.map((dataset) => dataset.id)).toEqual([
      'sku',
      'assortment',
      'stocks',
      'finance-operations',
      'costs',
    ]);
    for (const dataset of EXPLORER_DATASETS) {
      expect(dataset.columns.length).toBeGreaterThan(0);
      for (const column of dataset.columns) {
        expect(column.key).toBeTruthy();
        expect(column.label).toBeTruthy();
        expect(typeof column.getValue).toBe('function');
      }
    }
    expect(explorerDatasetDefinition('sku').columns.map((column) => column.key)).toContain(
      'gmvBought',
    );
    expect(
      explorerDatasetDefinition('finance-operations').columns.map((column) => column.key),
    ).toContain('operationDate');
  });

  it('builds flat rows from API payloads', () => {
    const summary = {
      bySku: [
        {
          productId: 'p1',
          marketplace: 'wb',
          vendorCode: 'TSH-01',
          title: 'Футболка',
          category: 'Одежда',
          metrics: pnl({ gmvBought: 500, orders: 3, grossProfit: 150, grossMarginPercent: 30 }),
        },
      ],
    } as unknown as SummaryResponse;
    expect(buildSkuRows(summary)).toEqual([
      expect.objectContaining({
        sku: 'TSH-01',
        title: 'Футболка',
        category: 'Одежда',
        marketplace: 'wb',
        orders: 3,
        gmvBought: 500,
        grossProfit: 150,
        grossMarginPercent: 30,
      }),
    ]);

    const assortment = {
      bySku: [
        {
          productId: 'p1',
          marketplace: 'ozon',
          vendorCode: 'HUD-02',
          title: 'Худи',
          category: 'Одежда',
          gmvBought: 700,
          cogs: 200,
          grossProfit: 500,
          grossMarginPercent: 71.4,
          gmvSharePercent: 60,
          grossProfitSharePercent: 65,
          unitsBought: 10,
          unitsWithoutCost: 0,
          cogsComplete: true,
          abcRevenue: 'A',
          abcProfit: 'A',
          xyz: 'X',
          coefficientOfVariationPercent: 12,
          latestStock: 25,
          deadStock: false,
          isNew: true,
        },
      ],
    } as unknown as AssortmentResponse;
    expect(buildAssortmentRows(assortment)[0]).toMatchObject({
      sku: 'HUD-02',
      abcRevenue: 'A',
      abcProfit: 'A',
      xyz: 'X',
      gmvBought: 700,
      deadStock: false,
      isNew: true,
    });

    const stockSku: StockSku = {
      productId: 'p1',
      marketplace: 'wb',
      vendorCode: 'TSH-01',
      title: 'Футболка',
      category: 'Одежда',
      stockKnown: true,
      currentStock: 12,
      daysOfCover: 4.5,
      turnoverDays: 8.2,
      avgDailySales: 2.4,
      oosDays: 1,
      observedDays: 7,
      lostSalesUnits: 3,
      lostSalesEstimate: 1500,
      gmvBought: 400,
      cogs: 120,
      stockValue: 2000,
      stockUnitsWithoutCost: 0,
      cogsComplete: true,
      warehouses: [
        { warehouse: 'Коледино', quantity: 8, oosDays: 0, observedDays: 7 },
        { warehouse: 'Казань', quantity: 4, oosDays: 1, observedDays: 7 },
      ],
    };
    const stocks = { bySku: [stockSku] } as unknown as StocksResponse;
    expect(buildStockRows(stocks)[0]).toMatchObject({
      sku: 'TSH-01',
      currentStock: 12,
      daysOfCover: 4.5,
      oosDays: 1,
      warehouses: 'Коледино (8), Казань (4)',
    });

    const finance = {
      operations: [
        {
          operationDate: '2026-12-27',
          marketplace: 'wb',
          operationType: 'sale',
          operationTypeLabel: 'Продажа',
          orderNumber: 'ORD-1',
          vendorCode: 'TSH-01',
          amount: 1000,
        },
      ],
    } as unknown as FinanceResponse;
    expect(buildFinanceOperationRows(finance)[0]).toMatchObject({
      operationDate: '2026-12-27',
      marketplace: 'wb',
      operationTypeLabel: 'Продажа',
      orderNumber: 'ORD-1',
      sku: 'TSH-01',
      amount: 1000,
    });

    const costs: CostHistory[] = [
      {
        id: 'cost-1',
        sku: 'TSH-01',
        cost: 100,
        packagingCost: 10,
        otherCosts: 5,
        totalUnitCost: 115,
        effectiveFrom: '2026-12-01',
        note: 'Партия 1',
        createdBy: 'user-1',
        createdAt: '2026-11-30T10:00:00Z',
        updatedAt: null,
      },
    ];
    expect(buildCostRows(costs)[0]).toMatchObject({
      sku: 'TSH-01',
      cost: 100,
      totalUnitCost: 115,
      effectiveFrom: '2026-12-01',
      note: 'Партия 1',
    });
  });

  it('searches case-insensitively across visible columns with all tokens', () => {
    expect(applySearch(sampleRows, '  ', columns)).toHaveLength(sampleRows.length);
    expect(applySearch(sampleRows, 'одежда sku-2', columns)).toEqual([sampleRows[1]]);
    expect(applySearch(sampleRows, 'sku-10', columns)).toEqual([sampleRows[0]]);
    expect(applySearch(sampleRows, 'true', columns)).toEqual([sampleRows[0], sampleRows[2]]);
    expect(applySearch(sampleRows, 'tsh', columns)).toEqual([]);
  });

  it('filters rows by column values', () => {
    expect(applyColumnFilters(sampleRows, { category: 'одежд' })).toEqual([
      sampleRows[0],
      sampleRows[1],
    ]);
    expect(applyColumnFilters(sampleRows, { category: 'одежда', active: 'true' })).toEqual([
      sampleRows[0],
    ]);
    expect(applyColumnFilters(sampleRows, { category: '' })).toHaveLength(sampleRows.length);
  });

  it('sorts stably with multi-sort rules and empty values last', () => {
    const byAmountDesc: ExplorerSortRule[] = [{ key: 'amount', direction: 'desc' }];
    expect(applySort(sampleRows, byAmountDesc, columns).map((row) => row['name'])).toEqual([
      'SKU-10',
      'SKU-1',
      'SKU-4',
      'SKU-2',
      'SKU-3',
    ]);

    const byAmountAsc: ExplorerSortRule[] = [{ key: 'amount', direction: 'asc' }];
    expect(applySort(sampleRows, byAmountAsc, columns).map((row) => row['name'])).toEqual([
      'SKU-2',
      'SKU-1',
      'SKU-4',
      'SKU-10',
      'SKU-3',
    ]);

    const multi: ExplorerSortRule[] = [
      { key: 'category', direction: 'asc' },
      { key: 'amount', direction: 'desc' },
    ];
    expect(applySort(sampleRows, multi, columns).map((row) => row['name'])).toEqual([
      'SKU-1',
      'SKU-3',
      'SKU-10',
      'SKU-2',
      'SKU-4',
    ]);

    const byName: ExplorerSortRule[] = [{ key: 'name', direction: 'asc' }];
    expect(applySort(sampleRows, byName, columns).map((row) => row['name'])).toEqual([
      'SKU-1',
      'SKU-2',
      'SKU-3',
      'SKU-4',
      'SKU-10',
    ]);

    const tied: ExplorerRow[] = [
      { name: 'first', category: 'A' },
      { name: 'second', category: 'A' },
      { name: 'third', category: 'A' },
    ];
    const tiedColumns: ExplorerColumn[] = [
      { key: 'name', label: 'Имя', kind: 'text', getValue: (row) => row['name'] },
      { key: 'category', label: 'Категория', kind: 'text', getValue: (row) => row['category'] },
    ];
    expect(
      applySort(tied, [{ key: 'category', direction: 'asc' }], tiedColumns).map(
        (row) => row['name'],
      ),
    ).toEqual(['first', 'second', 'third']);
  });

  it('groups rows with counts and aggregated summaries', () => {
    const groups = groupRows(sampleRows, 'category', columns);
    expect(groups.map((group) => [group.label, group.count])).toEqual([
      ['Одежда', 2],
      ['Обувь', 2],
      ['Без значения', 1],
    ]);
    expect(groups[0]?.summary['amount']).toBe(400);
    expect(groups[0]?.summary['margin']).toBeCloseTo(20);
    expect(groups[1]?.summary['amount']).toBe(200);
    expect(groups[1]?.summary['margin']).toBeCloseTo(20);
    expect(groups[2]?.summary['amount']).toBe(200);
    expect(groupRows(sampleRows, '', columns)).toEqual([]);
  });

  it('paginates with clamping', () => {
    const page2 = paginate(sampleRows, 2, 2);
    expect(page2.page).toBe(2);
    expect(page2.totalPages).toBe(3);
    expect(page2.total).toBe(5);
    expect(page2.rows.map((row) => row['name'])).toEqual(['SKU-1', 'SKU-3']);

    const clamped = paginate(sampleRows, 99, 2);
    expect(clamped.page).toBe(3);
    expect(clamped.rows.map((row) => row['name'])).toEqual(['SKU-4']);

    expect(paginate([], 5, 50)).toEqual({
      rows: [],
      page: 1,
      pageSize: 50,
      total: 0,
      totalPages: 1,
    });
  });

  it('computes a virtual window with overscan and spacers', () => {
    const rows = Array.from({ length: 10 }, (_, index) => ({ id: index }));
    const window = virtualWindow(rows, 40, 80, 20, 1);
    expect(window.startIndex).toBe(1);
    expect(window.endIndex).toBe(7);
    expect(window.topSpacer).toBe(20);
    expect(window.bottomSpacer).toBe(60);
    expect(window.rows).toHaveLength(6);

    const pastEnd = virtualWindow(rows, 1000, 80, 20, 2);
    expect(pastEnd.startIndex).toBe(4);
    expect(pastEnd.endIndex).toBe(10);
    expect(pastEnd.rows).toHaveLength(6);
    expect(pastEnd.bottomSpacer).toBe(0);

    expect(virtualWindow([], 0, 260, 40, 4)).toEqual({
      startIndex: 0,
      endIndex: 0,
      topSpacer: 0,
      bottomSpacer: 0,
      rows: [],
    });
  });

  it('exports CSV with escaping for quotes, commas and newlines', () => {
    const rows: ExplorerRow[] = [
      { name: 'Товар, "премиум"', category: 'Одежда\nНовинка', amount: 1500, active: true },
      { name: 'Обычный', category: null, amount: null, active: false },
    ];
    expect(toCsv(rows, columns)).toBe(
      [
        'Название,Категория,Сумма,Маржа,Активен',
        '"Товар, ""премиум""","Одежда\nНовинка",1500,,true',
        'Обычный,,,,' + 'false',
      ].join('\n'),
    );
  });

  it('parses and serializes explorer query state', () => {
    expect(parseExplorerQuery({ get: () => null }, '2026-12-28')).toEqual({
      dataset: 'sku',
      period: { from: '2026-11-29', to: '2026-12-28', preset: 30 },
      marketplace: '',
      category: '',
      search: '',
      groupBy: '',
      density: 'standard',
      sort: [],
      hidden: [],
    });

    const query = {
      dataset: 'assortment',
      from: '2026-12-01',
      to: '2026-12-15',
      marketplace: 'ozon',
      category: 'Одежда',
      search: 'футболка',
      groupBy: 'abcRevenue',
      density: 'compact',
      sort: 'abcRevenue:asc,gmvBought:desc',
      hidden: 'cogs,cigs',
    };
    const parsed = parseExplorerQuery(
      { get: (name: string) => query[name as keyof typeof query] ?? null },
      '2026-12-28',
    );
    expect(parsed).toEqual({
      dataset: 'assortment',
      period: { from: '2026-12-01', to: '2026-12-15', preset: null },
      marketplace: 'ozon',
      category: 'Одежда',
      search: 'футболка',
      groupBy: 'abcRevenue',
      density: 'compact',
      sort: [
        { key: 'abcRevenue', direction: 'asc' },
        { key: 'gmvBought', direction: 'desc' },
      ],
      hidden: ['cogs'],
    });
    expect(toExplorerQuery(parsed)).toEqual({
      dataset: 'assortment',
      from: '2026-12-01',
      to: '2026-12-15',
      marketplace: 'ozon',
      category: 'Одежда',
      search: 'футболка',
      groupBy: 'abcRevenue',
      density: 'compact',
      sort: 'abcRevenue:asc,gmvBought:desc',
      hidden: 'cogs',
    });

    const invalid = parseExplorerQuery(
      {
        get: (name: string) =>
          ({
            dataset: 'unknown',
            from: '2026-12-31',
            to: '2026-12-01',
            marketplace: 'x',
            groupBy: 'cogs',
            density: 'huge',
            sort: 'nope:asc,gmvBought:up',
            hidden: 'gmvBought,nope',
          })[name] ?? null,
      },
      '2026-12-28',
    );
    expect(invalid).toMatchObject({
      dataset: 'sku',
      marketplace: '',
      groupBy: '',
      density: 'standard',
      sort: [],
      hidden: ['gmvBought'],
    });
    expect(invalid.period).toEqual({ from: '2026-11-29', to: '2026-12-28', preset: 30 });

    const minimal = toExplorerQuery({
      dataset: 'costs',
      period: { from: '2026-12-01', to: '2026-12-15', preset: null },
      marketplace: '',
      category: '',
      search: '',
      groupBy: '',
      density: 'standard',
      sort: [],
      hidden: [],
    });
    expect(minimal).toEqual({
      dataset: 'costs',
      from: '2026-12-01',
      to: '2026-12-15',
      density: 'standard',
    });
  });

  it('uses consistent user-facing labels for stock and cost columns', () => {
    const stocks = explorerDatasetDefinition('stocks');
    const costs = explorerDatasetDefinition('costs');

    expect(stocks.description).toContain('упущенные продажи');
    expect(stocks.columns.find((column) => column.key === 'lostSalesUnits')?.label).toBe(
      'Упущенные продажи, шт.',
    );
    expect(stocks.columns.find((column) => column.key === 'cogsComplete')?.label).toBe(
      'Себестоимость указана',
    );
    expect(stocks.columns.find((column) => column.key === 'cogs')?.label).toBe('Себестоимость, ₽');
    expect(costs.columns.find((column) => column.key === 'otherCosts')?.label).toBe(
      'Прочие расходы, ₽',
    );
    expect(costs.columns.find((column) => column.key === 'totalUnitCost')?.label).toBe(
      'Итого за ед., ₽',
    );
    expect(costs.columns.find((column) => column.key === 'note')?.label).toBe('Комментарий');
  });
});
