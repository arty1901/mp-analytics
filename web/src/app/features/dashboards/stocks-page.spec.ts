import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { vi } from 'vitest';
import type { StocksResponse } from '../../core/api/api.models';
import {
  ChartFactory,
  type ChartLike,
  type LineChartConfig,
} from '../../shared/chart/chart-factory';
import { StocksPage } from './stocks-page';

function createStocks(overrides: Partial<StocksResponse> = {}): StocksResponse {
  return {
    from: '2026-11-29',
    to: '2026-12-28',
    marketplace: null,
    category: null,
    sku: null,
    warehouse: null,
    totalStockUnits: 1250,
    totalStockValue: 98765.5,
    stockUnitsWithoutCost: 3,
    skuCount: 2,
    zeroStockSkuCount: 1,
    totalOosDays: 4,
    lostSalesUnits: 12.5,
    lostSalesEstimate: 4500.75,
    observedDays: 18,
    latestCapturedAt: '2026-12-28T10:05:00Z',
    categories: ['Футболки', 'Худи'],
    warehouses: ['Коледино', 'Казань'],
    series: [
      { date: '2026-12-27', observed: true, stockUnits: 1200, oosSkuCount: 0 },
      { date: '2026-12-28', observed: false, stockUnits: null, oosSkuCount: null },
    ],
    byWarehouse: [
      {
        warehouse: 'Коледино',
        stockUnits: 900,
        skuCount: 2,
        zeroStockSkuCount: 1,
        oosDays: 3,
        observedDays: 18,
      },
    ],
    bySku: [
      {
        productId: 'p1',
        marketplace: 'wb',
        vendorCode: 'TSH-BASIC-01',
        title: 'Футболка',
        category: 'Футболки',
        stockKnown: true,
        currentStock: 25,
        daysOfCover: 12.5,
        turnoverDays: 20.25,
        avgDailySales: 2,
        oosDays: 3,
        observedDays: 18,
        lostSalesUnits: 12.5,
        lostSalesEstimate: 4500.75,
        gmvBought: 30000,
        cogs: 12000,
        stockValue: 12000,
        stockUnitsWithoutCost: 3,
        cogsComplete: false,
        warehouses: [
          { warehouse: 'Коледино', quantity: 20, oosDays: 3, observedDays: 18 },
          { warehouse: 'Казань', quantity: 5, oosDays: 0, observedDays: 10 },
        ],
      },
    ],
    ...overrides,
  };
}

describe('StocksPage', () => {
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
      imports: [StocksPage],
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

  async function createPage() {
    const fixture = TestBed.createComponent(StocksPage);
    fixture.detectChanges();
    await fixture.whenStable();
    return fixture;
  }

  function expectRequest() {
    return http.expectOne((request) => request.url === '/api/v1/dashboard/stocks');
  }

  it('loads stocks, renders KPIs, count/null chart and accessible tables', async () => {
    const fixture = await createPage();

    const request = expectRequest();
    expect(request.request.params.get('from')).toBe('2026-11-29');
    expect(request.request.params.get('to')).toBe('2026-12-28');
    request.flush(createStocks());
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    const text = element.textContent ?? '';
    const askUrl = new URL(
      element.querySelector<HTMLAnchorElement>('app-ask-ai-button a.ask-ai-button')?.href ?? '',
    );

    expect(askUrl.pathname).toBe('/ai');
    expect(askUrl.searchParams.get('context')).toBe('dashboards/stocks');
    expect(askUrl.searchParams.get('from')).toBe('2026-11-29');
    expect(askUrl.searchParams.get('to')).toBe('2026-12-28');
    expect(askUrl.searchParams.has('marketplace')).toBe(false);
    expect(text).toContain('1\u00A0250');
    expect(text).toContain('98\u00A0765,50\u00A0₽');
    expect(text).toContain('без себестоимости: 3 ед.');
    expect(text).toContain('OOS-дни');
    expect(text).toContain('4\u00A0500,75\u00A0₽');
    expect(text).toContain('12,50 ед.');
    expect(text).toContain('18');
    expect(text).toContain('28.12.2026 13:05');
    expect(text).toContain('Себестоимость указана не для всех SKU: 3 ед. без себестоимости');
    expect(text).toContain('TSH-BASIC-01');
    expect(text).toContain('Коледино: 20; Казань: 5');
    expect(text).toContain('12,50');
    expect(text).toContain('20,25');
    expect(createChart).toHaveBeenCalledTimes(1);
    const config = createChart.mock.calls[0]?.[1];
    expect(config?.labels).toEqual(['27.12', '28.12']);
    expect(config?.datasets).toEqual([
      {
        label: 'Остаток, ед.',
        data: [1200, null],
        color: '#2563eb',
        format: 'count',
      },
      {
        label: 'SKU с нулевым остатком',
        data: [0, null],
        color: '#b45309',
        format: 'count',
      },
    ]);

    const regions = Array.from(element.querySelectorAll<HTMLElement>('.dashboard-table-scroll'));
    expect(regions).toHaveLength(2);
    for (const region of regions) {
      expect(region.getAttribute('tabindex')).toBe('0');
      expect(region.getAttribute('role')).toBe('region');
      expect(region.getAttribute('aria-label')).toBeTruthy();
    }

    expect(element.querySelectorAll('.dashboard-table caption')).toHaveLength(2);
    const headers = Array.from(
      element.querySelectorAll<HTMLTableCellElement>('.dashboard-table th'),
    );
    expect(headers.every((header) => header.getAttribute('scope') !== null)).toBe(true);
  });

  it('drills down into SKU, applies warehouse filter and clears chips', async () => {
    const fixture = await createPage();
    expectRequest().flush(createStocks());
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    (element.querySelector('.dashboard-table .link-button') as HTMLButtonElement).click();
    fixture.detectChanges();
    await fixture.whenStable();
    const skuRequest = expectRequest();
    expect(skuRequest.request.params.get('sku')).toBe('TSH-BASIC-01');
    skuRequest.flush(createStocks({ sku: 'TSH-BASIC-01', warehouses: ['Коледино'] }));
    fixture.detectChanges();
    await fixture.whenStable();
    expect(element.querySelector('.filter-chips')?.textContent).toContain('SKU: TSH-BASIC-01');

    const selects = element.querySelectorAll<HTMLSelectElement>('.filter-field select');
    selects[1]!.value = 'Коледино';
    selects[1]!.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    await fixture.whenStable();
    const warehouseRequest = expectRequest();
    expect(warehouseRequest.request.params.get('warehouse')).toBe('Коледино');
    expect(warehouseRequest.request.params.get('sku')).toBe('TSH-BASIC-01');
    warehouseRequest.flush(
      createStocks({ sku: 'TSH-BASIC-01', warehouse: 'Коледино', warehouses: ['Коледино'] }),
    );
    fixture.detectChanges();
    await fixture.whenStable();
    expect(element.querySelector('.filter-chips')?.textContent).toContain('Склад: Коледино');

    const warehouseChip = Array.from(
      element.querySelectorAll<HTMLButtonElement>('.filter-chip'),
    ).find((chip) => chip.textContent?.includes('Склад: Коледино'))!;
    warehouseChip.click();
    fixture.detectChanges();
    await fixture.whenStable();
    const clearedRequest = expectRequest();
    expect(clearedRequest.request.params.has('warehouse')).toBe(false);
    expect(clearedRequest.request.params.get('sku')).toBe('TSH-BASIC-01');
    clearedRequest.flush(createStocks({ sku: 'TSH-BASIC-01', warehouses: ['Коледино'] }));
  });

  it('shows errors and retries loading', async () => {
    const fixture = await createPage();
    expectRequest().flush(
      { title: 'Сервис недоступен' },
      { status: 503, statusText: 'Service Unavailable' },
    );
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    expect(element.textContent).toContain('Сервис недоступен');

    (element.querySelector('.dashboard-error-card button') as HTMLButtonElement).click();
    fixture.detectChanges();
    await fixture.whenStable();
    expectRequest().flush(createStocks());
    fixture.detectChanges();
    await fixture.whenStable();
    expect(element.textContent).toContain('1\u00A0250');
  });

  it('sorts the SKU table by stock and exposes aria-sort', async () => {
    const fixture = await createPage();
    const response = createStocks();
    const base = response.bySku[0]!;
    expectRequest().flush({
      ...response,
      bySku: [
        { ...base, productId: 'p1', vendorCode: 'SKU-A', currentStock: 5 },
        { ...base, productId: 'p2', vendorCode: 'SKU-B', currentStock: 20 },
      ],
    });
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    const firstSku = () =>
      element
        .querySelectorAll('.dashboard-table')[1]
        ?.querySelector('tbody .link-button')
        ?.textContent?.trim();
    const button = Array.from(element.querySelectorAll<HTMLButtonElement>('.sort-button')).find(
      (candidate) => candidate.textContent?.trim().startsWith('Остаток'),
    )!;

    expect(firstSku()).toBe('SKU-A');
    expect(button.closest('th')?.getAttribute('aria-sort')).toBe('none');
    button.click();
    fixture.detectChanges();
    expect(button.closest('th')?.getAttribute('aria-sort')).toBe('descending');
    expect(firstSku()).toBe('SKU-B');
    button.click();
    fixture.detectChanges();
    expect(button.closest('th')?.getAttribute('aria-sort')).toBe('ascending');
    expect(firstSku()).toBe('SKU-A');
  });

  it('creates a stocks report with displayed filters and navigates to reports', async () => {
    const fixture = await createPage();
    expectRequest().flush(
      createStocks({
        marketplace: 'ozon',
        category: 'Худи',
        sku: 'HD-BASIC-01',
        warehouse: 'FBO',
      }),
    );
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    (element.querySelector('.dashboard-actions button') as HTMLButtonElement).click();
    await fixture.whenStable();

    const request = http.expectOne('/api/v1/reports');
    expect(request.request.body).toEqual({
      type: 'stocks',
      marketplace: 'ozon',
      dateFrom: '2026-11-29',
      dateTo: '2026-12-28',
      category: 'Худи',
      sku: 'HD-BASIC-01',
      warehouse: 'FBO',
    });
    request.flush({ id: 'report-1', status: 'queued' });
    await fixture.whenStable();
    expect(navigateSpy).toHaveBeenCalledWith(['/reports']);
  });
});
