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
import type { PnlMetrics, SummaryResponse } from '../../core/api/api.models';
import {
  ChartFactory,
  type BarChartConfig,
  type ChartLike,
  type LineChartConfig,
} from '../../shared/chart/chart-factory';
import { SavedViewsService } from '../../core/saved-views/saved-views.service';
import { SummaryPage } from './summary-page';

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

function createSummary(overrides: Partial<SummaryResponse> = {}): SummaryResponse {
  const current = pnl({
    gmvOrdered: 1234567.5,
    gmvBought: 1000000,
    orders: 10,
    buyouts: 8,
    cancellations: 1,
    returns: 1,
    unitsOrdered: 12,
    unitsBought: 9,
    averageCheck: 125000,
    cogs: 400000,
    grossProfit: 600000,
    grossMarginPercent: 60,
    unitsWithoutCost: 2,
    cogsComplete: false,
  });
  const previous = pnl({
    gmvOrdered: 900000,
    gmvBought: 800000,
    orders: 9,
    buyouts: 7,
    cogs: 300000,
    grossProfit: 500000,
    grossMarginPercent: 50,
  });
  return {
    from: '2026-11-29',
    to: '2026-12-28',
    previousFrom: '2026-10-30',
    previousTo: '2026-11-28',
    marketplace: null,
    current,
    previous,
    byMarketplace: [
      {
        marketplace: 'wb',
        metrics: pnl({
          gmvOrdered: 700000,
          gmvBought: 600000,
          grossProfit: 350000,
          grossMarginPercent: 58.33,
        }),
      },
      {
        marketplace: 'ozon',
        metrics: pnl({
          gmvOrdered: 534567.5,
          gmvBought: 400000,
          grossProfit: 250000,
          grossMarginPercent: 62.5,
        }),
      },
    ],
    series: [
      {
        date: '2026-12-27',
        gmvOrdered: 1000,
        gmvBought: 800,
        orders: 1,
        buyouts: 1,
        cancellations: 0,
        returns: 0,
        unitsOrdered: 1,
        unitsBought: 1,
        cogs: 300,
        grossProfit: 500,
        grossMarginPercent: 62.5,
        unitsWithoutCost: 0,
      },
      {
        date: '2026-12-28',
        gmvOrdered: 2000,
        gmvBought: 1500,
        orders: 2,
        buyouts: 1,
        cancellations: 0,
        returns: 0,
        unitsOrdered: 2,
        unitsBought: 1,
        cogs: 600,
        grossProfit: 900,
        grossMarginPercent: 60,
        unitsWithoutCost: 0,
      },
    ],
    bySku: [
      {
        productId: 'p1',
        marketplace: 'wb',
        vendorCode: 'TSH-BASIC-01',
        title: 'Футболка',
        category: 'Одежда',
        metrics: pnl({
          unitsOrdered: 5,
          unitsBought: 4,
          gmvBought: 50000,
          cogs: 20000,
          grossProfit: 30000,
          grossMarginPercent: 60,
        }),
      },
    ],
    byCategory: [
      {
        category: 'Одежда',
        metrics: pnl({
          gmvOrdered: 60000,
          gmvBought: 50000,
          orders: 4,
          buyouts: 4,
          cogs: 20000,
          grossProfit: 30000,
          grossMarginPercent: 60,
        }),
      },
    ],
    notAvailable: [{ code: 'commission', title: 'Комиссия МП', note: 'нет данных' }],
    ...overrides,
  };
}

describe('SummaryPage', () => {
  let http: HttpTestingController;
  let queryParamMap$: BehaviorSubject<ParamMap> | null = null;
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
    const chart: ChartLike = { destroy: vi.fn(), update: vi.fn(), setData: vi.fn() };
    createChart = vi.fn(() => chart);
    createBar = vi.fn(() => chart);
    localStorage.clear();
    TestBed.configureTestingModule({
      imports: [SummaryPage],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        { provide: ChartFactory, useValue: { create: createChart, createBar } },
      ],
    });
    http = TestBed.inject(HttpTestingController);
    navigateSpy = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
  });

  afterEach(() => {
    vi.useRealTimers();
    http.verify();
    localStorage.clear();
  });

  async function createPage(): Promise<ComponentFixture<SummaryPage>> {
    const fixture = TestBed.createComponent(SummaryPage);
    fixture.detectChanges();
    await fixture.whenStable();
    return fixture;
  }

  async function createPageWithQuery(
    queryParams: Record<string, string>,
  ): Promise<ComponentFixture<SummaryPage>> {
    queryParamMap$ = new BehaviorSubject(convertToParamMap(queryParams));
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({
      imports: [SummaryPage],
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
    return createPage();
  }

  function expectSummaryRequest(): ReturnType<HttpTestingController['expectOne']> {
    return http.expectOne((request) => request.url === '/api/v1/dashboard/summary');
  }

  it('loads the default 30-day summary and renders metrics, tables and chart', async () => {
    const fixture = await createPage();

    const request = expectSummaryRequest();
    expect(request.request.params.get('from')).toBe('2026-11-29');
    expect(request.request.params.get('to')).toBe('2026-12-28');
    expect(request.request.params.has('marketplace')).toBe(false);
    request.flush(createSummary());
    fixture.detectChanges();
    await fixture.whenStable();

    const element = fixture.nativeElement as HTMLElement;
    const text = element.textContent ?? '';
    const askUrl = new URL(
      element.querySelector<HTMLAnchorElement>('app-ask-ai-button a.ask-ai-button')?.href ?? '',
    );

    expect(askUrl.pathname).toBe('/ai');
    expect(askUrl.searchParams.get('context')).toBe('summary');
    expect(askUrl.searchParams.get('from')).toBe('2026-11-29');
    expect(askUrl.searchParams.get('to')).toBe('2026-12-28');
    expect(askUrl.searchParams.has('marketplace')).toBe(false);
    expect(text).toContain('29.11.2026 – 28.12.2026');
    expect(text).toContain('1\u00A0234\u00A0567,50\u00A0₽');
    expect(text).toContain('1\u00A0000\u00A0000,00\u00A0₽');
    expect(text).toContain('+25,0\u00A0% к прошлому периоду');
    expect(text).toContain('+20,0\u00A0% к прошлому периоду');
    expect(text).toContain('маржа 60,00\u00A0%');
    expect(text).toContain('выкупы 8 · отмены 1 · возвраты 1');
    expect(text).toContain('125\u00A0000,00\u00A0₽');
    expect(text).toContain('Валовая прибыль = GMV выкупленный − COGS');
    expect(text).toContain('Себестоимость указана не для всех SKU: 2 ед. без себестоимости');
    expect(text).toContain('себестоимость учтена как 0 ₽');
    expect(text).toContain('SKU отсортированы по GMV выкупленному');
    expect(text).toContain('TSH-BASIC-01');
    expect(text).toContain('Футболка');
    expect(text).toContain('Одежда');
    expect(text).toContain('Комиссия МП');
    expect(text).toContain('Комиссия, логистика, хранение и эквайринг ещё не синхронизированы.');
    expect(createChart).toHaveBeenCalledTimes(1);
    const config = createChart.mock.calls[0]?.[1];
    expect(config?.labels).toEqual(['27.12', '28.12']);
    expect(config?.datasets.map((dataset) => dataset.label)).toEqual([
      'GMV заказанный',
      'GMV выкупленный',
      'Валовая прибыль',
    ]);
    expect(config?.datasets[0]?.data).toEqual([1000, 2000]);
  });

  it('reloads when preset, marketplace or manual dates change and skips invalid ranges', async () => {
    const fixture = await createPage();
    expectSummaryRequest().flush(createSummary());
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    (element.querySelectorAll('.preset-button')[0] as HTMLButtonElement).click();
    fixture.detectChanges();
    await fixture.whenStable();
    const weekRequest = expectSummaryRequest();
    expect(weekRequest.request.params.get('from')).toBe('2026-12-22');
    expect(weekRequest.request.params.get('to')).toBe('2026-12-28');
    weekRequest.flush(createSummary());
    fixture.detectChanges();

    const toggles = element.querySelectorAll<HTMLButtonElement>('.marketplace-filter button');
    toggles[1]!.click();
    fixture.detectChanges();
    await fixture.whenStable();
    const wbRequest = expectSummaryRequest();
    expect(wbRequest.request.params.get('marketplace')).toBe('wb');
    wbRequest.flush(createSummary());
    fixture.detectChanges();

    const inputs = element.querySelectorAll<HTMLInputElement>('input[type="date"]');
    const fromInput = inputs[0]!;
    const toInput = inputs[1]!;
    fromInput.value = '2026-12-31';
    fromInput.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    await fixture.whenStable();
    expect(element.textContent).toContain('Дата начала должна быть не позже даты окончания');
    http.expectNone((request) => request.url === '/api/v1/dashboard/summary');

    fromInput.value = '2026-12-01';
    fromInput.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    await fixture.whenStable();
    const customRequest = expectSummaryRequest();
    expect(customRequest.request.params.get('from')).toBe('2026-12-01');
    expect(customRequest.request.params.get('to')).toBe('2026-12-28');
    customRequest.flush(createSummary());
    expect(toInput.value).toBe('2026-12-28');
  });

  it('shows a ProblemDetails error and retries loading', async () => {
    const fixture = await createPage();

    expectSummaryRequest().flush(
      { title: 'Сервис временно недоступен' },
      { status: 503, statusText: 'Service Unavailable' },
    );
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    expect(element.textContent).toContain('Сервис временно недоступен');

    (element.querySelector('.summary-error button') as HTMLButtonElement).click();
    fixture.detectChanges();
    await fixture.whenStable();
    expectSummaryRequest().flush(createSummary());
    fixture.detectChanges();
    await fixture.whenStable();
    expect(element.textContent).toContain('1\u00A0234\u00A0567,50\u00A0₽');
  });

  it('creates a report for the current filters and navigates to reports', async () => {
    const fixture = await createPage();
    expectSummaryRequest().flush(createSummary());
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    (element.querySelector('.summary-actions button') as HTMLButtonElement).click();
    await fixture.whenStable();

    const request = http.expectOne('/api/v1/reports');
    expect(request.request.method).toBe('POST');
    expect(request.request.body).toEqual({
      type: 'summary',
      marketplace: null,
      dateFrom: '2026-11-29',
      dateTo: '2026-12-28',
    });
    request.flush({ id: 'report-1', status: 'queued' });
    await fixture.whenStable();

    expect(navigateSpy).toHaveBeenCalledWith(['/reports']);
  });

  it('shows export errors', async () => {
    const fixture = await createPage();
    expectSummaryRequest().flush(createSummary());
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    (element.querySelector('.summary-actions button') as HTMLButtonElement).click();
    http
      .expectOne('/api/v1/reports')
      .flush({ title: 'Очередь недоступна' }, { status: 503, statusText: 'Service Unavailable' });
    fixture.detectChanges();
    await fixture.whenStable();

    expect(element.textContent).toContain('Очередь недоступна');
    expect(navigateSpy).not.toHaveBeenCalled();
  });

  it('renders an empty summary without errors', async () => {
    const fixture = await createPage();
    expectSummaryRequest().flush(
      createSummary({
        current: pnl(),
        previous: pnl(),
        byMarketplace: [],
        series: [],
        bySku: [],
        byCategory: [],
        notAvailable: [],
      }),
    );
    fixture.detectChanges();
    await fixture.whenStable();

    const element = fixture.nativeElement as HTMLElement;
    const text = element.textContent ?? '';
    expect(text).toContain('0,00\u00A0₽');
    expect(text).toContain('Нет данных за период');
    expect(text).not.toContain('Неполная себестоимость');
    expect(element.querySelector('.summary-empty-card a')?.getAttribute('href')).toBe('/settings');
  });

  it('paginates the top SKU table with an accessible show-more control', async () => {
    const fixture = await createPage();
    const base = createSummary().bySku[0]!;
    const bySku = Array.from({ length: 45 }, (_, index) => ({
      ...base,
      productId: `p-${index}`,
      vendorCode: `SKU-${index}`,
    }));
    expectSummaryRequest().flush(createSummary({ bySku }));
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    const rows = () =>
      element.querySelectorAll('.summary-table')[1]?.querySelectorAll('tbody tr').length ?? 0;

    expect(element.querySelector('.summary-sort-note')?.textContent).toContain(
      'Показаны первые 20 из 45',
    );
    const status = element.querySelector('.show-more [role="status"]');
    expect(status?.textContent).toContain('Показано 20 из 45');
    const showMore = element.querySelector<HTMLButtonElement>('.show-more button')!;
    showMore.click();
    fixture.detectChanges();
    expect(element.querySelector('.show-more [role="status"]')?.textContent).toContain(
      'Показано 40 из 45',
    );
    expect(rows()).toBe(40);
    element.querySelector<HTMLButtonElement>('.show-more button')!.click();
    fixture.detectChanges();
    expect(element.querySelector('.show-more button')).toBeNull();
    expect(element.querySelector('.show-more [role="status"]')?.textContent).toContain(
      'Показано 45 из 45',
    );
  });

  it('clears stale summary and cancels an in-flight request for invalid filters', async () => {
    const fixture = await createPage();
    expectSummaryRequest().flush(createSummary());
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    expect(element.textContent).toContain('1\u00A0234\u00A0567,50\u00A0₽');

    const toggles = element.querySelectorAll<HTMLButtonElement>('.marketplace-filter button');
    toggles[1]!.click();
    fixture.detectChanges();
    await fixture.whenStable();
    const wbRequest = expectSummaryRequest();
    expect(element.textContent).not.toContain('1\u00A0234\u00A0567,50\u00A0₽');
    expect(element.querySelector('.summary-actions')).toBeNull();

    const fromInput = element.querySelectorAll<HTMLInputElement>('input[type="date"]')[0]!;
    fromInput.value = '2026-02-31';
    fromInput.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    await fixture.whenStable();

    expect(wbRequest.cancelled).toBe(true);
    http.expectNone((request) => request.url === '/api/v1/dashboard/summary');
    expect(element.textContent).toContain('Укажите даты начала и окончания периода');
    expect(element.querySelector('.summary-actions')).toBeNull();
  });

  it('keeps the last summary visible while the selected period is invalid', async () => {
    const fixture = await createPage();
    expectSummaryRequest().flush(createSummary());
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    expect(element.textContent).toContain('1\u00A0234\u00A0567,50\u00A0₽');

    const fromInput = element.querySelectorAll<HTMLInputElement>('input[type="date"]')[0]!;
    fromInput.value = '2026-12-31';
    fromInput.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    await fixture.whenStable();

    http.expectNone((request) => request.url === '/api/v1/dashboard/summary');
    expect(element.textContent).toContain('Дата начала должна быть не позже даты окончания');
    expect(element.textContent).toContain('1\u00A0234\u00A0567,50\u00A0₽');
    expect(element.querySelector('.summary-actions')).not.toBeNull();
    expect(element.querySelector<HTMLButtonElement>('.summary-actions button')?.disabled).toBe(
      true,
    );
  });

  it('hides the previous summary when a new request fails', async () => {
    const fixture = await createPage();
    expectSummaryRequest().flush(createSummary());
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    togglesClick(element, 2);
    fixture.detectChanges();
    await fixture.whenStable();
    expectSummaryRequest().flush(
      { title: 'Сервис временно недоступен' },
      { status: 503, statusText: 'Service Unavailable' },
    );
    fixture.detectChanges();
    await fixture.whenStable();

    expect(element.textContent).toContain('Сервис временно недоступен');
    expect(element.textContent).not.toContain('1\u00A0234\u00A0567,50\u00A0₽');
    expect(element.querySelector('.summary-actions')).toBeNull();
  });

  it('exports the period and marketplace of the displayed summary', async () => {
    const fixture = await createPage();
    expectSummaryRequest().flush(createSummary());
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    togglesClick(element, 1);
    fixture.detectChanges();
    await fixture.whenStable();
    expectSummaryRequest().flush(
      createSummary({
        marketplace: 'wb',
        from: '2026-12-01',
        to: '2026-12-07',
        previousFrom: '2026-11-24',
        previousTo: '2026-11-30',
      }),
    );
    fixture.detectChanges();
    await fixture.whenStable();

    const button = element.querySelector<HTMLButtonElement>('.summary-actions button')!;
    expect(button.disabled).toBe(false);
    button.click();
    await fixture.whenStable();
    const request = http.expectOne('/api/v1/reports');
    expect(request.request.body).toEqual({
      type: 'summary',
      marketplace: 'wb',
      dateFrom: '2026-12-01',
      dateTo: '2026-12-07',
    });
    request.flush({ id: 'report-2', status: 'queued' });
    await fixture.whenStable();
    expect(navigateSpy).toHaveBeenCalledWith(['/reports']);
  });

  it('renders accessible scrollable tables with captions and column scopes', async () => {
    const fixture = await createPage();
    expectSummaryRequest().flush(createSummary());
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    const regions = Array.from(element.querySelectorAll<HTMLElement>('.table-scroll'));

    expect(regions).toHaveLength(3);
    for (const region of regions) {
      expect(region.getAttribute('tabindex')).toBe('0');
      expect(region.getAttribute('role')).toBe('region');
      expect(region.getAttribute('aria-label')).toBeTruthy();
    }

    const headers = Array.from(element.querySelectorAll<HTMLTableCellElement>('.summary-table th'));
    expect(headers.length).toBeGreaterThan(0);
    expect(headers.every((header) => header.getAttribute('scope') !== null)).toBe(true);
    expect(element.querySelectorAll('.summary-table caption')).toHaveLength(3);
    expect(element.querySelectorAll('.cell-ellipsis')).toHaveLength(2);
    expect(element.querySelectorAll('.cell-wrap').length).toBeGreaterThan(0);
  });

  it('renders the Overview header, KPI sparklines, insights and category bars', async () => {
    const fixture = await createPage();
    expectSummaryRequest().flush(createSummary());
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    expect(element.querySelector('h1')?.textContent?.trim()).toBe('Обзор');
    expect(element.querySelector('.page-description')?.textContent).toContain(
      'Ключевые показатели',
    );
    expect(element.querySelector('.page-meta')?.textContent).toContain('Данные обновлены');
    expect(element.querySelector('.overview-refresh')).not.toBeNull();
    expect(element.querySelectorAll('.kpi-card')).toHaveLength(6);
    expect(element.querySelectorAll('app-sparkline svg')).toHaveLength(6);
    const gmvBought = element.querySelector('.kpi-card[data-kpi="gmvBought"]');
    expect(gmvBought?.textContent).toContain(`+25,0${'\u00A0'}% к прошлому периоду`);
    expect(gmvBought?.querySelector('.kpi-delta.positive')).not.toBeNull();
    expect(element.querySelector('.kpi-card[data-kpi="cogs"] .kpi-badge')?.textContent).toContain(
      'Неполная себестоимость',
    );
    expect(element.querySelector('.filter-chips')?.textContent).toContain('Период');
    expect(element.querySelector('.filter-reset')?.textContent).toContain('Сбросить');

    const insights = element.querySelector('.overview-insights');
    expect(insights?.textContent).toContain('Важные изменения');
    expect(insights?.textContent).toContain('Неполная себестоимость');
    expect(insights?.textContent).toContain('Рост: GMV выкупленный');
    expect(insights?.textContent).toContain('+25,0');

    expect(createBar).toHaveBeenCalledTimes(1);
    const barConfig = createBar.mock.calls[0]?.[1];
    expect(barConfig?.horizontal).toBe(true);
    expect(barConfig?.labels).toEqual(['Одежда']);
    expect(barConfig?.datasets.map((dataset) => dataset.label)).toEqual([
      'GMV выкупленный',
      'Валовая прибыль',
    ]);
    expect(element.querySelector('app-bar-chart')).not.toBeNull();
  });

  it('hydrates filters from query params and saves the current overview as a view', async () => {
    const fixture = await createPageWithQuery({
      from: '2026-12-01',
      to: '2026-12-15',
      marketplace: 'ozon',
    });
    const request = expectSummaryRequest();
    expect(request.request.params.get('from')).toBe('2026-12-01');
    expect(request.request.params.get('to')).toBe('2026-12-15');
    expect(request.request.params.get('marketplace')).toBe('ozon');
    request.flush(
      createSummary({
        from: '2026-12-01',
        to: '2026-12-15',
        marketplace: 'ozon',
        byMarketplace: [],
      }),
    );
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    expect(element.querySelector('.filter-chips')?.textContent).toContain('01.12.2026');
    expect(element.querySelector('.filter-chips')?.textContent).toContain('15.12.2026');
    expect(element.querySelector('.filter-chips')?.textContent).toContain('Ozon');

    element.querySelector<HTMLButtonElement>('.save-view-button')!.click();
    fixture.detectChanges();
    await fixture.whenStable();
    const nameInput = element.querySelector<HTMLInputElement>('.saved-view-name')!;
    nameInput.value = 'Ozon декабрь';
    nameInput.dispatchEvent(new Event('input'));
    element.querySelector<HTMLFormElement>('form')!.dispatchEvent(new Event('submit'));
    fixture.detectChanges();

    const views = TestBed.inject(SavedViewsService).views();
    expect(views).toHaveLength(1);
    expect(views[0]).toMatchObject({
      name: 'Ozon декабрь',
      section: 'overview',
      route: '/overview',
      queryParams: { from: '2026-12-01', to: '2026-12-15', marketplace: 'ozon' },
    });
  });

  it('resets hydrated filters from the active filter chips', async () => {
    const fixture = await createPageWithQuery({
      from: '2026-12-01',
      to: '2026-12-07',
      marketplace: 'wb',
    });
    expectSummaryRequest().flush(
      createSummary({ from: '2026-12-01', to: '2026-12-07', marketplace: 'wb' }),
    );
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    element.querySelector<HTMLButtonElement>('button[aria-label="Сбросить маркетплейс"]')!.click();
    fixture.detectChanges();
    await fixture.whenStable();
    const noMarketplace = expectSummaryRequest();
    expect(noMarketplace.request.params.has('marketplace')).toBe(false);
    expect(noMarketplace.request.params.get('from')).toBe('2026-12-01');
    noMarketplace.flush(createSummary({ from: '2026-12-01', to: '2026-12-07' }));
    fixture.detectChanges();

    element.querySelector<HTMLButtonElement>('.filter-reset')!.click();
    fixture.detectChanges();
    await fixture.whenStable();
    const defaults = expectSummaryRequest();
    expect(defaults.request.params.get('from')).toBe('2026-11-29');
    expect(defaults.request.params.get('to')).toBe('2026-12-28');
    expect(defaults.request.params.has('marketplace')).toBe(false);
    defaults.flush(createSummary());
    fixture.detectChanges();
  });

  it('rehydrates filters when route query params change on the same route', async () => {
    const fixture = await createPageWithQuery({
      from: '2026-12-01',
      to: '2026-12-07',
      marketplace: 'wb',
    });
    expectSummaryRequest().flush(
      createSummary({ from: '2026-12-01', to: '2026-12-07', marketplace: 'wb' }),
    );
    fixture.detectChanges();
    await fixture.whenStable();

    queryParamMap$!.next(
      convertToParamMap({
        from: '2026-12-10',
        to: '2026-12-20',
        marketplace: 'ozon',
      }),
    );
    fixture.detectChanges();
    await fixture.whenStable();

    const request = expectSummaryRequest();
    expect(request.request.params.get('from')).toBe('2026-12-10');
    expect(request.request.params.get('to')).toBe('2026-12-20');
    expect(request.request.params.get('marketplace')).toBe('ozon');
    request.flush(
      createSummary({
        from: '2026-12-10',
        to: '2026-12-20',
        marketplace: 'ozon',
        byMarketplace: [],
      }),
    );
    fixture.detectChanges();
    await fixture.whenStable();

    const chips = (fixture.nativeElement as HTMLElement).querySelector(
      '.filter-chips',
    )?.textContent;
    expect(chips).toContain('10.12.2026');
    expect(chips).toContain('20.12.2026');
    expect(chips).toContain('Ozon');
  });

  it('renders section card titles as level-2 headings', async () => {
    const fixture = await createPage();
    expectSummaryRequest().flush(createSummary());
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    const headings = Array.from(element.querySelectorAll('h2')).map((heading) =>
      heading.textContent?.trim(),
    );
    expect(headings).toEqual(
      expect.arrayContaining([
        'Динамика по дням',
        'По маркетплейсам',
        'Топ SKU',
        'По категориям',
        'Недоступные метрики',
      ]),
    );
    expect(element.querySelectorAll('mat-card-title')).toHaveLength(0);
  });
});

function togglesClick(element: HTMLElement, index: number): void {
  const toggles = element.querySelectorAll<HTMLButtonElement>('.marketplace-filter button');
  toggles[index]!.click();
}
