import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed, type ComponentFixture } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { vi } from 'vitest';
import type { PnlMetrics, SummaryResponse } from '../../core/api/api.models';
import {
  ChartFactory,
  type ChartLike,
  type LineChartConfig,
} from '../../shared/chart/chart-factory';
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
  let createChart: ReturnType<
    typeof vi.fn<(canvas: HTMLCanvasElement, config: LineChartConfig) => ChartLike>
  >;
  let navigateSpy: ReturnType<typeof vi.spyOn>;

  beforeEach(() => {
    vi.useFakeTimers({ toFake: ['Date'] });
    vi.setSystemTime(new Date('2026-12-27T22:30:00Z'));
    const chart: ChartLike = { destroy: vi.fn(), update: vi.fn(), setData: vi.fn() };
    createChart = vi.fn(() => chart);
    TestBed.configureTestingModule({
      imports: [SummaryPage],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        { provide: ChartFactory, useValue: { create: createChart } },
      ],
    });
    http = TestBed.inject(HttpTestingController);
    navigateSpy = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
  });

  afterEach(() => {
    vi.useRealTimers();
    http.verify();
  });

  async function createPage(): Promise<ComponentFixture<SummaryPage>> {
    const fixture = TestBed.createComponent(SummaryPage);
    fixture.detectChanges();
    await fixture.whenStable();
    return fixture;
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

    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).toContain('29.11.2026 – 28.12.2026');
    expect(text).toContain('1 234 567,50 ₽');
    expect(text).toContain('1 000 000,00 ₽');
    expect(text).toContain('+25,0% к прошлому периоду');
    expect(text).toContain('маржа 60,00%');
    expect(text).toContain('выкупы 8 · отмены 1 · возвраты 1');
    expect(text).toContain('125 000,00 ₽');
    expect(text).toContain('COGS неполная — 2 ед. без себестоимости');
    expect(text).toContain('TSH-BASIC-01');
    expect(text).toContain('Футболка');
    expect(text).toContain('Одежда');
    expect(text).toContain('Комиссия МП');
    expect(text).toContain('Финансы и реклама маркетплейсов не синхронизированы — нет данных.');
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
    expect(element.textContent).toContain('1 234 567,50 ₽');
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

    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).toContain('0,00 ₽');
    expect(text).toContain('Нет данных за период');
    expect(text).not.toContain('COGS неполная');
  });
});
