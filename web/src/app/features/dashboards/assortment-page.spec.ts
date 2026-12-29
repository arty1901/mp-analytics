import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { vi } from 'vitest';
import type { AssortmentResponse } from '../../core/api/api.models';
import {
  ChartFactory,
  type ChartLike,
  type LineChartConfig,
} from '../../shared/chart/chart-factory';
import { AssortmentPage } from './assortment-page';

function createAssortment(overrides: Partial<AssortmentResponse> = {}): AssortmentResponse {
  return {
    from: '2026-11-29',
    to: '2026-12-28',
    marketplace: null,
    category: null,
    sku: null,
    abcThresholdA: 80,
    abcThresholdB: 95,
    xyzThresholdX: 10,
    xyzThresholdY: 25,
    productCount: 1,
    gmvBought: 12345.5,
    cogs: 4000,
    grossProfit: 8345.5,
    grossMarginPercent: 67.6,
    unitsWithoutCost: 2,
    cogsComplete: false,
    abcRevenueCounts: { a: 1, b: 0, c: 0 },
    abcProfitCounts: { a: 0, b: 1, c: 0 },
    xyzCounts: { x: 0, y: 1, z: 0 },
    deadStockCount: 1,
    newCount: 1,
    categories: ['Футболки', 'Худи'],
    series: [{ date: '2026-12-27', gmvBought: 500, grossProfit: 300, unitsBought: 2 }],
    bySku: [
      {
        productId: 'p1',
        marketplace: 'wb',
        vendorCode: 'TSH-BASIC-01',
        title: 'Футболка',
        category: 'Футболки',
        gmvBought: 12345.5,
        cogs: 4000,
        grossProfit: 8345.5,
        grossMarginPercent: 67.6,
        gmvSharePercent: 100,
        grossProfitSharePercent: 100,
        unitsBought: 5,
        unitsWithoutCost: 2,
        cogsComplete: false,
        abcRevenue: 'A',
        abcProfit: 'B',
        xyz: 'Y',
        coefficientOfVariationPercent: 12.5,
        latestStock: 7,
        deadStock: true,
        isNew: true,
      },
    ],
    ...overrides,
  };
}

describe('AssortmentPage', () => {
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
      imports: [AssortmentPage],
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
    const fixture = TestBed.createComponent(AssortmentPage);
    fixture.detectChanges();
    await fixture.whenStable();
    return fixture;
  }

  function expectRequest() {
    return http.expectOne((request) => request.url === '/api/v1/dashboard/assortment');
  }

  it('loads the default period and renders KPIs, chart, warning and accessible table', async () => {
    const fixture = await createPage();

    const request = expectRequest();
    expect(request.request.params.get('from')).toBe('2026-11-29');
    expect(request.request.params.get('to')).toBe('2026-12-28');
    expect(request.request.params.has('marketplace')).toBe(false);
    expect(request.request.params.has('category')).toBe(false);
    expect(request.request.params.has('sku')).toBe(false);
    request.flush(createAssortment());
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    const text = element.textContent ?? '';
    const askUrl = new URL(
      element.querySelector<HTMLAnchorElement>('app-ask-ai-button a.ask-ai-button')?.href ?? '',
    );

    expect(askUrl.pathname).toBe('/ai');
    expect(askUrl.searchParams.get('context')).toBe('dashboards/assortment');
    expect(askUrl.searchParams.get('from')).toBe('2026-11-29');
    expect(askUrl.searchParams.get('to')).toBe('2026-12-28');
    expect(askUrl.searchParams.has('marketplace')).toBe(false);
    expect(text).toContain('29.11.2026 – 28.12.2026');
    expect(text).toContain('12\u00A0345,50\u00A0₽');
    expect(text).toContain('8\u00A0345,50\u00A0₽');
    expect(text).toContain('маржа 67,60\u00A0%');
    expect(text).toContain('A 1 · B 0 · C 0');
    expect(text).toContain('X 0 · Y 1 · Z 0');
    expect(text).toContain('Себестоимость указана не для всех SKU: 2 ед. без себестоимости');
    expect(text).toContain('TSH-BASIC-01');
    expect(text).toContain('Футболка');
    expect(text).toContain('новинка');
    expect(text).toContain('неликвид');
    expect(createChart).toHaveBeenCalledTimes(1);
    const config = createChart.mock.calls[0]?.[1];
    expect(config?.labels).toEqual(['27.12']);
    expect(config?.datasets.map((dataset) => dataset.label)).toEqual([
      'GMV выкупленный',
      'Валовая прибыль',
    ]);

    const region = element.querySelector<HTMLElement>('.dashboard-table-scroll');
    expect(region?.getAttribute('tabindex')).toBe('0');
    expect(region?.getAttribute('role')).toBe('region');
    expect(region?.getAttribute('aria-label')).toBe('Таблица ассортимента по SKU');
    expect(element.querySelectorAll('.dashboard-table caption')).toHaveLength(1);
    const headers = Array.from(
      element.querySelectorAll<HTMLTableCellElement>('.dashboard-table th'),
    );
    expect(headers.length).toBeGreaterThan(0);
    expect(headers.every((header) => header.getAttribute('scope') !== null)).toBe(true);
  });

  it('applies filters, renders chips and resets them', async () => {
    const fixture = await createPage();
    expectRequest().flush(createAssortment());
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    const toggles = element.querySelectorAll<HTMLButtonElement>('.marketplace-filter button');
    toggles[1]!.click();
    fixture.detectChanges();
    await fixture.whenStable();
    const marketplaceRequest = expectRequest();
    expect(marketplaceRequest.request.params.get('marketplace')).toBe('wb');
    marketplaceRequest.flush(createAssortment({ marketplace: 'wb' }));
    fixture.detectChanges();
    await fixture.whenStable();

    const categorySelect = element.querySelector<HTMLSelectElement>('.filter-field select')!;
    categorySelect.value = 'Футболки';
    categorySelect.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    await fixture.whenStable();
    const categoryRequest = expectRequest();
    expect(categoryRequest.request.params.get('category')).toBe('Футболки');
    categoryRequest.flush(createAssortment({ marketplace: 'wb', category: 'Футболки' }));
    fixture.detectChanges();
    await fixture.whenStable();

    const skuInput = element.querySelector<HTMLInputElement>('.filter-field input')!;
    skuInput.value = ' TSH-BASIC-01 ';
    skuInput.dispatchEvent(new Event('input'));
    skuInput.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
    fixture.detectChanges();
    await fixture.whenStable();
    const skuRequest = expectRequest();
    expect(skuRequest.request.params.get('sku')).toBe('TSH-BASIC-01');
    skuRequest.flush(
      createAssortment({ marketplace: 'wb', category: 'Футболки', sku: 'TSH-BASIC-01' }),
    );
    fixture.detectChanges();
    await fixture.whenStable();

    expect(element.querySelector('.filter-chips')?.getAttribute('role')).toBe('group');
    const chipsText = Array.from(element.querySelectorAll('.filter-chip')).map((chip) =>
      chip.textContent?.trim(),
    );
    expect(chipsText).toEqual([
      'Маркетплейс: WB ×',
      'Категория: Футболки ×',
      'SKU: TSH-BASIC-01 ×',
    ]);

    (element.querySelector('.filter-reset') as HTMLButtonElement).click();
    fixture.detectChanges();
    await fixture.whenStable();
    const resetRequest = expectRequest();
    expect(resetRequest.request.params.has('marketplace')).toBe(false);
    expect(resetRequest.request.params.has('category')).toBe(false);
    expect(resetRequest.request.params.has('sku')).toBe(false);
    resetRequest.flush(createAssortment());
  });

  it('renders section card titles as level-2 headings', async () => {
    const fixture = await createPage();
    expectRequest().flush(createAssortment());
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    const headings = Array.from(element.querySelectorAll('h2')).map((heading) =>
      heading.textContent?.trim(),
    );
    expect(headings).toEqual(
      expect.arrayContaining(['GMV и валовая прибыль по дням', 'Ассортимент по SKU']),
    );
    expect(element.querySelectorAll('mat-card-title')).toHaveLength(0);
  });

  it('drills down into a SKU when clicking a table row SKU', async () => {
    const fixture = await createPage();
    expectRequest().flush(createAssortment());
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    (element.querySelector('.dashboard-table .link-button') as HTMLButtonElement).click();
    fixture.detectChanges();
    await fixture.whenStable();

    const request = expectRequest();
    expect(request.request.params.get('sku')).toBe('TSH-BASIC-01');
    request.flush(createAssortment({ sku: 'TSH-BASIC-01' }));
    fixture.detectChanges();
    await fixture.whenStable();
    expect(element.querySelector('.filter-chips')?.textContent).toContain('SKU: TSH-BASIC-01');
  });

  it('shows errors with retry, clears stale data and cancels requests for invalid periods', async () => {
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
    expectRequest().flush(createAssortment());
    fixture.detectChanges();
    await fixture.whenStable();
    expect(element.textContent).toContain('12\u00A0345,50\u00A0₽');

    const toggles = element.querySelectorAll<HTMLButtonElement>('.marketplace-filter button');
    toggles[2]!.click();
    fixture.detectChanges();
    await fixture.whenStable();
    const pending = expectRequest();
    expect(element.textContent).not.toContain('12\u00A0345,50\u00A0₽');

    const fromInput = element.querySelectorAll<HTMLInputElement>('input[type="date"]')[0]!;
    fromInput.value = '2026-02-31';
    fromInput.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    await fixture.whenStable();

    expect(pending.cancelled).toBe(true);
    http.expectNone((request) => request.url === '/api/v1/dashboard/assortment');
    expect(element.textContent).toContain('Укажите даты начала и окончания периода');
    expect(element.querySelector('.dashboard-actions')).toBeNull();
  });

  it('sorts the SKU table by a numeric column and exposes aria-sort', async () => {
    const fixture = await createPage();
    const response = createAssortment();
    const base = response.bySku[0]!;
    expectRequest().flush({
      ...response,
      bySku: [
        { ...base, productId: 'p1', vendorCode: 'SKU-A', gmvBought: 100 },
        { ...base, productId: 'p2', vendorCode: 'SKU-B', gmvBought: 300 },
      ],
    });
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    const firstSku = () =>
      element.querySelector('.dashboard-table tbody .link-button')?.textContent?.trim();
    const button = Array.from(element.querySelectorAll<HTMLButtonElement>('.sort-button')).find(
      (candidate) => candidate.textContent?.includes('GMV выкупленный'),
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

  it('creates an assortment report with the displayed filters and navigates to reports', async () => {
    const fixture = await createPage();
    expectRequest().flush(
      createAssortment({
        marketplace: 'wb',
        category: 'Футболки',
        sku: 'TSH-BASIC-01',
      }),
    );
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    (element.querySelector('.dashboard-actions button') as HTMLButtonElement).click();
    await fixture.whenStable();

    const request = http.expectOne('/api/v1/reports');
    expect(request.request.method).toBe('POST');
    expect(request.request.body).toEqual({
      type: 'assortment',
      marketplace: 'wb',
      dateFrom: '2026-11-29',
      dateTo: '2026-12-28',
      category: 'Футболки',
      sku: 'TSH-BASIC-01',
    });
    request.flush({ id: 'report-1', status: 'queued' });
    await fixture.whenStable();
    expect(navigateSpy).toHaveBeenCalledWith(['/reports']);
  });
});
