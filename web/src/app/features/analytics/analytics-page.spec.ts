import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed, type ComponentFixture } from '@angular/core/testing';
import {
  ActivatedRoute,
  Router,
  convertToParamMap,
  provideRouter,
  type ParamMap,
} from '@angular/router';
import { BehaviorSubject } from 'rxjs';
import { vi } from 'vitest';
import type { DailyMetrics, PnlMetrics, SummaryResponse } from '../../core/api/api.models';
import { SavedViewsService } from '../../core/saved-views/saved-views.service';
import {
  ChartFactory,
  type BarChartConfig,
  type ChartLike,
  type LineChartConfig,
} from '../../shared/chart/chart-factory';
import { AnalyticsPage } from './analytics-page';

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
    from: '2026-11-29',
    to: '2026-12-28',
    previousFrom: '2026-10-30',
    previousTo: '2026-11-28',
    marketplace: null,
    current: pnl({
      gmvOrdered: 1_200_000,
      gmvBought: 1_000_000,
      orders: 40,
      buyouts: 32,
      averageCheck: 30_000,
      cogs: 400_000,
      grossProfit: 600_000,
      grossMarginPercent: 60,
    }),
    previous: pnl({
      gmvOrdered: 900_000,
      gmvBought: 800_000,
      orders: 32,
      buyouts: 26,
      averageCheck: 28_125,
      cogs: 300_000,
      grossProfit: 500_000,
      grossMarginPercent: 62.5,
    }),
    byMarketplace: [
      { marketplace: 'wb', metrics: pnl({ gmvBought: 600, grossProfit: 350 }) },
      { marketplace: 'ozon', metrics: pnl({ gmvBought: 400, grossProfit: 250 }) },
    ],
    series: [
      day('2026-12-27', {
        gmvOrdered: 1000,
        gmvBought: 800,
        orders: 2,
        buyouts: 2,
        cogs: 300,
        grossProfit: 500,
      }),
      day('2026-12-28', {
        gmvOrdered: 2000,
        gmvBought: 1500,
        orders: 3,
        buyouts: 2,
        cogs: 600,
        grossProfit: 900,
      }),
    ],
    bySku: [
      {
        productId: 'p1',
        marketplace: 'wb',
        vendorCode: 'TSH-01',
        title: 'Футболка',
        category: 'Одежда',
        metrics: pnl({ gmvBought: 300, grossProfit: 90 }),
      },
      {
        productId: 'p2',
        marketplace: 'ozon',
        vendorCode: 'HUD-02',
        title: 'Худи',
        category: 'Одежда',
        metrics: pnl({ gmvBought: 700, grossProfit: 280 }),
      },
    ],
    byCategory: [
      { category: 'Одежда', metrics: pnl({ gmvBought: 700, grossProfit: 280 }) },
      { category: 'Обувь', metrics: pnl({ gmvBought: 300, grossProfit: 90 }) },
    ],
    notAvailable: [],
    ...overrides,
  };
}

function createPreviousSummary(overrides: Partial<SummaryResponse> = {}): SummaryResponse {
  return createSummary({
    from: '2026-10-30',
    to: '2026-11-28',
    previousFrom: '2026-10-01',
    previousTo: '2026-10-29',
    series: [
      day('2026-11-27', {
        gmvOrdered: 800,
        gmvBought: 600,
        orders: 2,
        cogs: 250,
        grossProfit: 350,
      }),
      day('2026-11-28', {
        gmvOrdered: 1000,
        gmvBought: 900,
        orders: 3,
        cogs: 400,
        grossProfit: 500,
      }),
    ],
    byCategory: [
      { category: 'Одежда', metrics: pnl({ gmvBought: 500, grossProfit: 200 }) },
      { category: 'Обувь', metrics: pnl({ gmvBought: 200, grossProfit: 60 }) },
    ],
    ...overrides,
  });
}

function emptySummary(overrides: Partial<SummaryResponse> = {}): SummaryResponse {
  return createSummary({
    current: pnl(),
    previous: pnl(),
    byMarketplace: [],
    bySku: [],
    byCategory: [],
    series: [],
    ...overrides,
  });
}

describe('AnalyticsPage', () => {
  let http: HttpTestingController;
  let queryParamMap$: BehaviorSubject<ParamMap> | null = null;
  let chart: ChartLike;
  let createChart: ReturnType<
    typeof vi.fn<(canvas: HTMLCanvasElement, config: LineChartConfig) => ChartLike>
  >;
  let createBar: ReturnType<
    typeof vi.fn<(canvas: HTMLCanvasElement, config: BarChartConfig) => ChartLike>
  >;
  let navigateSpy: ReturnType<typeof vi.spyOn>;

  beforeEach(() => {
    vi.useFakeTimers({ toFake: ['Date'] });
    vi.setSystemTime(new Date('2026-12-27T22:30:00Z'));
    localStorage.clear();
    chart = { destroy: vi.fn(), update: vi.fn(), setData: vi.fn() };
    createChart = vi.fn(() => chart);
    createBar = vi.fn(() => chart);
    configurePage();
  });

  afterEach(() => {
    vi.useRealTimers();
    vi.restoreAllMocks();
    http.verify();
    localStorage.clear();
  });

  function configurePage(queryParams: Record<string, string> = {}): void {
    queryParamMap$ = new BehaviorSubject(convertToParamMap(queryParams));
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({
      imports: [AnalyticsPage],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        { provide: ChartFactory, useValue: { create: createChart, createBar } },
        {
          provide: ActivatedRoute,
          useValue: {
            snapshot: { queryParamMap: queryParamMap$.value },
            queryParamMap: queryParamMap$,
          },
        },
      ],
    });
    http = TestBed.inject(HttpTestingController);
    navigateSpy = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
  }

  async function createPage(): Promise<ComponentFixture<AnalyticsPage>> {
    const fixture = TestBed.createComponent(AnalyticsPage);
    fixture.detectChanges();
    await fixture.whenStable();
    return fixture;
  }

  function summaryRequests() {
    return http.match((request) => request.url === '/api/v1/dashboard/summary');
  }

  function flushRequests(
    fixture: ComponentFixture<AnalyticsPage>,
    current = createSummary(),
    previous = createPreviousSummary(),
  ): void {
    const requests = summaryRequests();
    const currentRequest = requests.find(
      (request) =>
        request.request.params.get('from') === current.from &&
        request.request.params.get('to') === current.to,
    );
    const previousRequest = requests.find(
      (request) =>
        request.request.params.get('from') === previous.from &&
        request.request.params.get('to') === previous.to,
    );
    expect(currentRequest).toBeDefined();
    expect(previousRequest).toBeDefined();
    currentRequest!.flush(current);
    previousRequest!.flush(previous);
    fixture.detectChanges();
  }

  async function loadInitial(
    current = createSummary(),
    previous = createPreviousSummary(),
  ): Promise<ComponentFixture<AnalyticsPage>> {
    const fixture = await createPage();
    flushRequests(fixture, current, previous);
    await fixture.whenStable();
    return fixture;
  }

  it('loads the constructor, chart, breakdown table, drill-down and exports a report', async () => {
    const fixture = await createPage();
    const requests = summaryRequests();
    expect(requests).toHaveLength(2);
    const initial = requests.find((request) => request.request.params.get('from') === '2026-11-29');
    const previous = requests.find(
      (request) => request.request.params.get('from') === '2026-10-30',
    );
    expect(initial?.request.params.get('to')).toBe('2026-12-28');
    expect(previous?.request.params.get('to')).toBe('2026-11-28');
    initial!.flush(createSummary());
    previous!.flush(createPreviousSummary());
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    expect(element.querySelector('h1')?.textContent?.trim()).toBe('Аналитика');
    expect(element.querySelector<HTMLSelectElement>('.analytics-metric')?.value).toBe('gmvBought');
    expect(element.querySelector<HTMLSelectElement>('.analytics-group')?.value).toBe('day');
    expect(element.querySelector<HTMLSelectElement>('.analytics-chart-type')?.value).toBe('line');
    expect(element.querySelector<HTMLInputElement>('.analytics-compare')?.checked).toBe(true);
    expect(element.querySelector('.analytics-kpi')?.textContent).toContain(
      '1\u00A0000\u00A0000,00',
    );
    expect(element.querySelector('.analytics-kpi')?.textContent).toContain('+25,0');
    expect(element.querySelectorAll('.analytics-table tbody tr')).toHaveLength(2);
    expect(element.querySelector('.table-scroll')?.getAttribute('role')).toBe('region');
    expect(createChart).toHaveBeenCalledTimes(1);
    const lineConfig = createChart.mock.calls[0]?.[1];
    expect(lineConfig?.labels).toEqual(['27.12', '28.12']);
    expect(lineConfig?.datasets[0]).toMatchObject({
      label: 'GMV выкупленный',
      data: [800, 1500],
      format: 'money',
    });
    expect(lineConfig?.datasets[1]).toMatchObject({
      label: 'Прошлый период: GMV выкупленный',
      data: [600, 900],
      borderDash: [4, 4],
    });

    const rowButton = Array.from(
      element.querySelectorAll<HTMLButtonElement>('.breakdown-row-button'),
    ).find((button) => button.textContent?.includes('27.12'))!;
    rowButton.click();
    fixture.detectChanges();
    await fixture.whenStable();
    const drawer = element.querySelector<HTMLElement>('[role="dialog"]')!;
    expect(drawer).not.toBeNull();
    expect(drawer.textContent).toContain('27.12');
    const explorerLink = drawer.querySelector<HTMLAnchorElement>('.explorer-link')!;
    const explorerUrl = new URL(explorerLink.href);
    expect(explorerUrl.pathname).toBe('/explorer');
    expect(explorerUrl.searchParams.get('dataset')).toBe('sku');
    expect(explorerUrl.searchParams.get('from')).toBe('2026-11-29');
    expect(explorerUrl.searchParams.get('to')).toBe('2026-12-28');
    expect(explorerUrl.searchParams.get('search')).toBe('27.12');
    drawer.querySelector<HTMLButtonElement>('.drawer-close')!.click();
    fixture.detectChanges();
    expect(element.querySelector('[role="dialog"]')).toBeNull();

    const exportButton = element.querySelector<HTMLButtonElement>('.analytics-export')!;
    expect(exportButton.disabled).toBe(false);
    exportButton.click();
    await fixture.whenStable();
    const reportRequest = http.expectOne('/api/v1/reports');
    expect(reportRequest.request.body).toEqual({
      type: 'summary',
      marketplace: null,
      dateFrom: '2026-11-29',
      dateTo: '2026-12-28',
    });
    reportRequest.flush({ id: 'report-1', status: 'queued' });
    await fixture.whenStable();
    expect(navigateSpy).toHaveBeenCalledWith(['/reports']);
  });

  it('saves the current analytics configuration as a view', async () => {
    const fixture = await loadInitial();
    const element = fixture.nativeElement as HTMLElement;

    element.querySelector<HTMLButtonElement>('.save-view-button')!.click();
    fixture.detectChanges();
    await fixture.whenStable();
    const nameInput = element.querySelector<HTMLInputElement>('.saved-view-name')!;
    nameInput.value = 'Продажи по дням';
    nameInput.dispatchEvent(new Event('input'));
    element.querySelector<HTMLFormElement>('form')!.dispatchEvent(new Event('submit'));
    fixture.detectChanges();

    const views = TestBed.inject(SavedViewsService).views();
    expect(views).toHaveLength(1);
    expect(views[0]).toMatchObject({
      name: 'Продажи по дням',
      section: 'analytics',
      route: '/analytics',
      queryParams: {
        from: '2026-11-29',
        to: '2026-12-28',
        metric: 'gmvBought',
        groupBy: 'day',
        chartType: 'line',
        compare: '1',
      },
      metricIds: ['gmvBought'],
      groupBy: 'day',
      chartType: 'line',
    });
  });

  it('switches metric, secondary metric, grouping and chart type with compatibility fallback', async () => {
    const fixture = await loadInitial();
    const element = fixture.nativeElement as HTMLElement;

    const metricSelect = element.querySelector<HTMLSelectElement>('.analytics-metric')!;
    metricSelect.value = 'grossProfit';
    metricSelect.dispatchEvent(new Event('change'));
    const secondarySelect = element.querySelector<HTMLSelectElement>('.analytics-secondary')!;
    secondarySelect.value = 'orders';
    secondarySelect.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    await fixture.whenStable();

    expect(element.querySelector('.analytics-kpi')?.textContent).toContain('600\u00A0000,00');
    const updatedLine = vi.mocked(chart.setData).mock.calls.at(-1);
    expect(updatedLine?.[1].map((dataset) => dataset.label)).toEqual([
      'Валовая прибыль',
      'Заказы',
      'Прошлый период: Валовая прибыль',
    ]);
    expect(updatedLine?.[1][1]).toMatchObject({ format: 'count' });

    const groupSelect = element.querySelector<HTMLSelectElement>('.analytics-group')!;
    groupSelect.value = 'category';
    groupSelect.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    await fixture.whenStable();

    const chartTypeSelect = element.querySelector<HTMLSelectElement>('.analytics-chart-type')!;
    expect(chartTypeSelect.value).toBe('bar');
    expect(Array.from(chartTypeSelect.options).map((option) => option.value)).toEqual([
      'bar',
      'horizontalBar',
      'stackedBar',
    ]);
    expect(createBar).toHaveBeenCalled();
    const firstBar = createBar.mock.calls.at(-1)?.[1];
    expect(firstBar?.labels).toEqual(['Одежда', 'Обувь']);
    expect(firstBar?.datasets[0]).toMatchObject({
      label: 'Валовая прибыль',
      data: [280, 90],
    });
    expect(firstBar?.horizontal).toBe(false);
    expect(element.querySelectorAll('.analytics-table tbody tr')).toHaveLength(2);

    chartTypeSelect.value = 'horizontalBar';
    chartTypeSelect.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    await fixture.whenStable();
    const horizontalBar = createBar.mock.calls.at(-1)?.[1];
    expect(horizontalBar?.horizontal).toBe(true);
    expect(horizontalBar?.stacked).toBe(false);
  });

  it('re-requests only the previous period when comparison is toggled and tolerates its failure', async () => {
    const fixture = await loadInitial();
    const element = fixture.nativeElement as HTMLElement;
    const compareInput = element.querySelector<HTMLInputElement>('.analytics-compare')!;

    compareInput.checked = false;
    compareInput.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    await fixture.whenStable();
    expect(summaryRequests()).toHaveLength(0);
    const withoutCompare = vi.mocked(chart.setData).mock.calls.at(-1);
    expect(withoutCompare?.[1]).toHaveLength(1);

    compareInput.checked = true;
    compareInput.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    await fixture.whenStable();
    const previousRequest = http.expectOne(
      (request) =>
        request.url === '/api/v1/dashboard/summary' && request.params.get('from') === '2026-10-30',
    );
    expect(previousRequest.request.params.get('to')).toBe('2026-11-28');
    previousRequest.flush(
      { title: 'Прошлый период недоступен' },
      { status: 503, statusText: 'Service Unavailable' },
    );
    fixture.detectChanges();
    await fixture.whenStable();

    expect(element.querySelector('.analytics-kpi')?.textContent).toContain(
      '1\u00A0000\u00A0000,00',
    );
    expect(element.querySelector('.analytics-previous-error')?.textContent).toContain(
      'Прошлый период недоступен',
    );
    const afterFailure = vi.mocked(chart.setData).mock.calls.at(-1);
    expect(afterFailure?.[1]).toHaveLength(1);
  });

  it('blocks requests and export while the period is invalid', async () => {
    const fixture = await loadInitial();
    const element = fixture.nativeElement as HTMLElement;
    const fromInput = element.querySelectorAll<HTMLInputElement>('input[type="date"]')[0]!;

    fromInput.value = '2026-12-31';
    fromInput.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    await fixture.whenStable();

    expect(summaryRequests()).toHaveLength(0);
    expect(element.textContent).toContain('Дата начала должна быть не позже даты окончания');
    expect(element.querySelector<HTMLButtonElement>('.analytics-export')?.disabled).toBe(true);
    expect(element.querySelector('.analytics-kpi')?.textContent).toContain(
      '1\u00A0000\u00A0000,00',
    );
    expect(element.querySelector('.analytics-chart-panel')).not.toBeNull();
  });

  it('shows loading, error with retry, partial data and empty states', async () => {
    const fixture = await createPage();
    const element = fixture.nativeElement as HTMLElement;
    expect(element.querySelector('.analytics-loading')).not.toBeNull();

    const requests = summaryRequests();
    const initial = requests.find(
      (request) => request.request.params.get('from') === '2026-11-29',
    )!;
    const previous = requests.find(
      (request) => request.request.params.get('from') === '2026-10-30',
    )!;
    previous.flush(createPreviousSummary());
    initial.flush(
      { title: 'Сервис временно недоступен' },
      { status: 503, statusText: 'Service Unavailable' },
    );
    fixture.detectChanges();
    await fixture.whenStable();
    expect(element.querySelector('.analytics-error')?.textContent).toContain(
      'Сервис временно недоступен',
    );

    element.querySelector<HTMLButtonElement>('.analytics-error button')!.click();
    fixture.detectChanges();
    await fixture.whenStable();
    const retryRequests = summaryRequests();
    expect(retryRequests).toHaveLength(2);
    const retryCurrent = retryRequests.find(
      (request) => request.request.params.get('from') === '2026-11-29',
    )!;
    const retryPrevious = retryRequests.find(
      (request) => request.request.params.get('from') === '2026-10-30',
    )!;
    retryCurrent.flush(
      createSummary({
        current: pnl({
          gmvOrdered: 100,
          gmvBought: 100,
          orders: 1,
          cogs: 50,
          grossProfit: 50,
          unitsWithoutCost: 2,
          cogsComplete: false,
        }),
        notAvailable: [{ code: 'commission', title: 'Комиссия МП', note: 'нет данных' }],
      }),
    );
    retryPrevious.flush(createPreviousSummary());
    fixture.detectChanges();
    await fixture.whenStable();
    expect(element.querySelector('.analytics-partial')?.textContent).toContain(
      'Себестоимость указана не для всех SKU',
    );
    expect(element.textContent).toContain('Комиссия МП');

    const fresh = await createPageWithEmpty();
    const freshElement = fresh.nativeElement as HTMLElement;
    const emptyRequests = summaryRequests();
    const emptyCurrent = emptyRequests.find(
      (request) => request.request.params.get('from') === '2026-11-29',
    )!;
    const emptyPrevious = emptyRequests.find(
      (request) => request.request.params.get('from') === '2026-10-30',
    )!;
    emptyCurrent.flush(emptySummary());
    emptyPrevious.flush(emptySummary({ from: '2026-10-30', to: '2026-11-28' }));
    fresh.detectChanges();
    await fresh.whenStable();
    expect(freshElement.querySelector('.analytics-empty')?.textContent).toContain(
      'Нет данных за выбранный период',
    );
    expect(freshElement.querySelector('.analytics-chart-panel')).toBeNull();
  });

  async function createPageWithEmpty(): Promise<ComponentFixture<AnalyticsPage>> {
    configurePage();
    return createPage();
  }

  it('hydrates configuration from query params and supports sortable breakdown rows', async () => {
    configurePage({
      from: '2026-12-01',
      to: '2026-12-15',
      marketplace: 'ozon',
      metric: 'grossProfit',
      secondary: 'orders',
      groupBy: 'sku',
      chartType: 'horizontalBar',
      compare: '0',
    });
    const fixture = await createPage();
    const requests = summaryRequests();
    expect(requests).toHaveLength(1);
    expect(requests[0]?.request.params.get('from')).toBe('2026-12-01');
    expect(requests[0]?.request.params.get('to')).toBe('2026-12-15');
    expect(requests[0]?.request.params.get('marketplace')).toBe('ozon');
    requests[0]!.flush(createSummary({ marketplace: 'ozon' }));
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    expect(element.querySelector<HTMLSelectElement>('.analytics-metric')?.value).toBe(
      'grossProfit',
    );
    expect(element.querySelector<HTMLSelectElement>('.analytics-secondary')?.value).toBe('orders');
    expect(element.querySelector<HTMLSelectElement>('.analytics-group')?.value).toBe('sku');
    expect(element.querySelector<HTMLSelectElement>('.analytics-chart-type')?.value).toBe(
      'horizontalBar',
    );
    expect(element.querySelector<HTMLInputElement>('.analytics-compare')?.checked).toBe(false);
    expect(createBar.mock.calls.at(-1)?.[1].horizontal).toBe(true);
    expect(element.querySelectorAll('.analytics-table tbody tr')).toHaveLength(2);

    const sortButton = element.querySelector<HTMLButtonElement>('.breakdown-sort')!;
    sortButton.click();
    fixture.detectChanges();
    expect(element.querySelector('.analytics-table tbody tr td button')?.textContent).toContain(
      'TSH-01',
    );
  });

  it('rehydrates configuration when route query params change on the same route', async () => {
    configurePage({
      from: '2026-12-01',
      to: '2026-12-07',
      metric: 'gmvBought',
      groupBy: 'day',
      chartType: 'line',
      compare: '0',
    });
    const fixture = await createPage();
    const initialRequest = summaryRequests()[0]!;
    expect(initialRequest.request.params.get('from')).toBe('2026-12-01');
    initialRequest.flush(createSummary({ from: '2026-12-01', to: '2026-12-07' }));
    fixture.detectChanges();
    await fixture.whenStable();

    queryParamMap$!.next(
      convertToParamMap({
        from: '2026-12-10',
        to: '2026-12-20',
        marketplace: 'wb',
        metric: 'grossProfit',
        groupBy: 'category',
        chartType: 'bar',
        compare: '0',
      }),
    );
    fixture.detectChanges();
    await fixture.whenStable();

    const requests = summaryRequests();
    expect(requests).toHaveLength(1);
    expect(requests[0]?.request.params.get('from')).toBe('2026-12-10');
    expect(requests[0]?.request.params.get('to')).toBe('2026-12-20');
    expect(requests[0]?.request.params.get('marketplace')).toBe('wb');
    requests[0]!.flush(createSummary({ from: '2026-12-10', to: '2026-12-20' }));
    fixture.detectChanges();
    await fixture.whenStable();

    const element = fixture.nativeElement as HTMLElement;
    expect(element.querySelector<HTMLSelectElement>('.analytics-metric')?.value).toBe(
      'grossProfit',
    );
    expect(element.querySelector<HTMLSelectElement>('.analytics-group')?.value).toBe('category');
    expect(element.querySelector<HTMLSelectElement>('.analytics-chart-type')?.value).toBe('bar');
    expect(element.querySelector('.analytics-kpi-label')?.textContent).toContain('Валовая прибыль');
  });
});
