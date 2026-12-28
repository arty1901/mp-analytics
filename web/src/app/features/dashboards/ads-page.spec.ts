import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { vi } from 'vitest';
import type { AdsResponse } from '../../core/api/api.models';
import {
  ChartFactory,
  type ChartLike,
  type LineChartConfig,
} from '../../shared/chart/chart-factory';
import { AdsPage } from './ads-page';

function createAds(overrides: Partial<AdsResponse> = {}): AdsResponse {
  return {
    from: '2026-11-29',
    to: '2026-12-28',
    previousFrom: '2026-10-30',
    previousTo: '2026-11-28',
    marketplace: null,
    category: null,
    sku: null,
    campaign: null,
    current: {
      impressions: 100000,
      clicks: 2000,
      spend: 1200,
      attributedRevenue: 4500,
      orders: 5,
      ctrPercent: 2,
      cpc: 0.6,
      drrPercent: 26.67,
      roas: 3.75,
    },
    previous: {
      impressions: 90000,
      clicks: 1800,
      spend: 1000,
      attributedRevenue: 3000,
      orders: 3,
      ctrPercent: 2,
      cpc: 0.56,
      drrPercent: 33.33,
      roas: 3,
    },
    gmvBought: 9000,
    previousGmvBought: 7000,
    categories: ['Футболки', 'Худи'],
    campaigns: [{ marketplace: 'wb', campaignId: 'camp-1', campaignName: 'Поиск' }],
    series: [
      {
        date: '2026-12-27',
        spend: 500,
        attributedRevenue: 1500,
        clicks: 1000,
        impressions: 50000,
        orders: 2,
      },
    ],
    byCampaign: [
      {
        marketplace: 'wb',
        campaignId: 'camp-1',
        campaignName: 'Поиск',
        skuCount: 1,
        impressions: 100000,
        clicks: 2000,
        spend: 1200,
        attributedRevenue: 4500,
        orders: 5,
        ctrPercent: 2,
        cpc: 0.6,
        drrPercent: 26.67,
        roas: 3.75,
      },
    ],
    bySku: [
      {
        productId: 'p1',
        marketplace: 'wb',
        vendorCode: 'TSH-BASIC-01',
        title: 'Футболка',
        impressions: 100000,
        clicks: 2000,
        spend: 1200,
        attributedRevenue: 4500,
        orders: 5,
        ctrPercent: 2,
        cpc: 0.6,
        drrPercent: 26.67,
        roas: 3.75,
      },
    ],
    ...overrides,
  };
}

describe('AdsPage', () => {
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
      imports: [AdsPage],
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
    const fixture = TestBed.createComponent(AdsPage);
    fixture.detectChanges();
    await fixture.whenStable();
    return fixture;
  }

  function expectRequest() {
    return http.expectOne((request) => request.url === '/api/v1/dashboard/ads');
  }

  it('loads ads metrics, changes, chart and accessible tables', async () => {
    const fixture = await createPage();

    const request = expectRequest();
    expect(request.request.params.get('from')).toBe('2026-11-29');
    expect(request.request.params.get('to')).toBe('2026-12-28');
    request.flush(createAds());
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    const text = element.textContent ?? '';
    const askUrl = new URL(
      element.querySelector<HTMLAnchorElement>('app-ask-ai-button a.ask-ai-button')?.href ?? '',
    );

    expect(askUrl.pathname).toBe('/ai');
    expect(askUrl.searchParams.get('context')).toBe('dashboards/ads');
    expect(askUrl.searchParams.get('from')).toBe('2026-11-29');
    expect(askUrl.searchParams.get('to')).toBe('2026-12-28');
    expect(askUrl.searchParams.has('marketplace')).toBe(false);
    expect(text).toContain('29.11.2026 – 28.12.2026');
    expect(text).toContain('1\u00A0200,00\u00A0₽');
    expect(text).toContain('4\u00A0500,00\u00A0₽');
    expect(text).toContain('+20,0\u00A0% к прошлому периоду');
    expect(text).toContain('+50,0\u00A0% к прошлому периоду');
    expect(text).toContain('26,67\u00A0%');
    expect(text).toContain('3,75');
    expect(text).toContain('2\u00A0000');
    expect(text).toContain('CTR 2,00\u00A0%');
    expect(text).toContain('CPC 0,60\u00A0₽');
    expect(text).toContain('показы 100\u00A0000');
    expect(text).toContain('Поиск');
    expect(text).toContain('TSH-BASIC-01');
    expect(createChart).toHaveBeenCalledTimes(1);
    const config = createChart.mock.calls[0]?.[1];
    expect(config?.labels).toEqual(['27.12']);
    expect(config?.datasets.map((dataset) => dataset.label)).toEqual([
      'Расходы',
      'Атрибутированная выручка',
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

  it('applies category, campaign and SKU filters and resets chips', async () => {
    const fixture = await createPage();
    expectRequest().flush(createAds());
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    const selects = element.querySelectorAll<HTMLSelectElement>('.filter-field select');
    selects[0]!.value = 'Футболки';
    selects[0]!.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    await fixture.whenStable();
    const categoryRequest = expectRequest();
    expect(categoryRequest.request.params.get('category')).toBe('Футболки');
    categoryRequest.flush(createAds({ category: 'Футболки' }));
    fixture.detectChanges();
    await fixture.whenStable();

    selects[1]!.value = 'camp-1';
    selects[1]!.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    await fixture.whenStable();
    const campaignRequest = expectRequest();
    expect(campaignRequest.request.params.get('campaign')).toBe('camp-1');
    expect(campaignRequest.request.params.get('category')).toBe('Футболки');
    campaignRequest.flush(createAds({ category: 'Футболки', campaign: 'camp-1' }));
    fixture.detectChanges();
    await fixture.whenStable();

    const skuInput = element.querySelector<HTMLInputElement>('.filter-field input')!;
    skuInput.value = 'TSH-BASIC-01';
    skuInput.dispatchEvent(new Event('input'));
    skuInput.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    await fixture.whenStable();
    const skuRequest = expectRequest();
    expect(skuRequest.request.params.get('sku')).toBe('TSH-BASIC-01');
    skuRequest.flush(createAds({ category: 'Футболки', campaign: 'camp-1', sku: 'TSH-BASIC-01' }));
    fixture.detectChanges();
    await fixture.whenStable();

    const chipsText = Array.from(element.querySelectorAll('.filter-chip')).map((chip) =>
      chip.textContent?.trim(),
    );
    expect(chipsText).toEqual([
      'Категория: Футболки ×',
      'SKU: TSH-BASIC-01 ×',
      'Кампания: Поиск ×',
    ]);

    (element.querySelector('.filter-reset') as HTMLButtonElement).click();
    fixture.detectChanges();
    await fixture.whenStable();
    const resetRequest = expectRequest();
    expect(resetRequest.request.params.has('category')).toBe(false);
    expect(resetRequest.request.params.has('campaign')).toBe(false);
    expect(resetRequest.request.params.has('sku')).toBe(false);
    resetRequest.flush(createAds());
  });

  it('drills down by campaign and by SKU', async () => {
    const fixture = await createPage();
    expectRequest().flush(createAds());
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    const campaignButton = element.querySelector<HTMLButtonElement>(
      'button[aria-label="Показать кампанию camp-1"]',
    )!;
    campaignButton.click();
    fixture.detectChanges();
    await fixture.whenStable();
    const campaignRequest = expectRequest();
    expect(campaignRequest.request.params.get('campaign')).toBe('camp-1');
    campaignRequest.flush(createAds({ campaign: 'camp-1' }));
    fixture.detectChanges();
    await fixture.whenStable();

    const skuButton = element.querySelector<HTMLButtonElement>(
      'button[aria-label="Показать SKU TSH-BASIC-01"]',
    )!;
    skuButton.click();
    fixture.detectChanges();
    await fixture.whenStable();
    const skuRequest = expectRequest();
    expect(skuRequest.request.params.get('campaign')).toBe('camp-1');
    expect(skuRequest.request.params.get('sku')).toBe('TSH-BASIC-01');
    skuRequest.flush(createAds({ campaign: 'camp-1', sku: 'TSH-BASIC-01' }));
    fixture.detectChanges();
    await fixture.whenStable();
    expect(element.querySelector('.filter-chips')?.textContent).toContain('Кампания: Поиск');
    expect(element.querySelector('.filter-chips')?.textContent).toContain('SKU: TSH-BASIC-01');
  });

  it('shows an empty state with sync and Performance key hints', async () => {
    const fixture = await createPage();
    const emptyTotals = {
      impressions: 0,
      clicks: 0,
      spend: 0,
      attributedRevenue: 0,
      orders: 0,
      ctrPercent: null,
      cpc: null,
      drrPercent: null,
      roas: null,
    };
    expectRequest().flush(
      createAds({
        current: emptyTotals,
        previous: emptyTotals,
        gmvBought: 0,
        previousGmvBought: 0,
        categories: [],
        campaigns: [],
        series: [],
        byCampaign: [],
        bySku: [],
      }),
    );
    fixture.detectChanges();
    await fixture.whenStable();
    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';

    expect(text).toContain('полную синхронизацию');
    expect(text).toContain('Performance API-Key');
    expect(createChart).not.toHaveBeenCalled();
    expect((fixture.nativeElement as HTMLElement).querySelector('.dashboard-table')).toBeNull();
  });

  it('shows errors with retry and exports with current filters', async () => {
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
    expectRequest().flush(
      createAds({
        marketplace: 'wb',
        category: 'Футболки',
        sku: 'TSH-BASIC-01',
        campaign: 'camp-1',
      }),
    );
    fixture.detectChanges();
    await fixture.whenStable();

    (element.querySelector('.dashboard-actions button') as HTMLButtonElement).click();
    await fixture.whenStable();
    const reportRequest = http.expectOne('/api/v1/reports');
    expect(reportRequest.request.body).toEqual({
      type: 'ads',
      marketplace: 'wb',
      dateFrom: '2026-11-29',
      dateTo: '2026-12-28',
      category: 'Футболки',
      sku: 'TSH-BASIC-01',
      campaign: 'camp-1',
    });
    reportRequest.flush({ id: 'report-1', status: 'queued' });
    await fixture.whenStable();
    expect(navigateSpy).toHaveBeenCalledWith(['/reports']);
  });
});
