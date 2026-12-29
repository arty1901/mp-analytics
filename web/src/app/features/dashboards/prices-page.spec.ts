import { vi } from 'vitest';
import {
  configureDashboardTest,
  expectDashboardTableAccessibility,
  readAskAiUrl,
  renderDashboardPage,
  type DashboardTestContext,
} from '../../../testing/dashboard-test-helpers';
import {
  createEmptyPricesResponse,
  createPricesResponse,
} from '../../../testing/dashboard-fixtures';
import { PricesPage } from './prices-page';

describe('PricesPage', () => {
  let context: DashboardTestContext;

  beforeEach(() => {
    context = configureDashboardTest(PricesPage);
  });

  afterEach(() => {
    vi.useRealTimers();
    vi.restoreAllMocks();
    context.http.verify();
  });

  function expectRequest() {
    return context.http.expectOne((request) => request.url === '/api/v1/dashboard/prices');
  }

  it('loads prices, competitor data, statuses and exports a report', async () => {
    const fixture = await renderDashboardPage(PricesPage);
    expectRequest().flush(createPricesResponse());
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    const text = element.textContent ?? '';
    const askUrl = readAskAiUrl(element, 'dashboards/prices');

    expect(askUrl.searchParams.get('from')).toBe('2026-11-29');
    expect(text).toContain('1\u00A0000,00\u00A0₽');
    expect(text).toContain('950,00\u00A0₽');
    expect(text).toContain('105,26\u00A0%');
    expect(text).toContain('9,09\u00A0%');
    expect(text).toContain('Дороже');
    expect(text).toContain('Конкурент А');
    expect(text).toContain('Мин. цена конкурента');
    expect(text).toContain('Продавец с мин. ценой');
    expect(text).toContain('OZ-1');
    expect(context.createChart).toHaveBeenCalledTimes(1);
    expect(context.createChart.mock.calls[0]?.[1]?.datasets.map((item) => item.label)).toEqual([
      'Средняя своя цена',
      'Средняя цена конкурентов',
    ]);
    expectDashboardTableAccessibility(element, 1);

    (element.querySelector('.dashboard-actions button') as HTMLButtonElement).click();
    await fixture.whenStable();
    const reportRequest = context.http.expectOne('/api/v1/reports');
    expect(reportRequest.request.body).toEqual({
      type: 'prices',
      marketplace: null,
      dateFrom: '2026-11-29',
      dateTo: '2026-12-28',
      category: null,
      sku: null,
    });
    reportRequest.flush({ id: 'report-1', status: 'queued' });
    await fixture.whenStable();
    expect(context.navigateSpy).toHaveBeenCalledWith(['/reports']);
  });

  it('explains unavailable WB competitor data and hides the competitor series', async () => {
    const fixture = await renderDashboardPage(PricesPage);
    const response = createPricesResponse({
      marketplace: 'wb',
      competitorDataAvailable: false,
      totals: {
        ...createPricesResponse().totals,
        productsWithCompetitorData: 0,
        averageCompetitorPrice: null,
        averagePriceIndexPercent: null,
      },
      products: [
        {
          ...createPricesResponse().products[0]!,
          marketplace: 'wb',
          competitorMinPrice: null,
          competitorAveragePrice: null,
          competitorMaxPrice: null,
          cheapestCompetitorName: null,
          priceIndexPercent: null,
          status: 'no_data',
          competitorCount: 0,
        },
      ],
    });
    expectRequest().flush(response);
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    expect(element.textContent).toContain('Для WB данные конкурентов недоступны');
    expect(element.textContent).toContain('Нет данных');
    expect(context.createChart).toHaveBeenCalledTimes(1);
    expect(context.createChart.mock.calls[0]?.[1]?.datasets.map((item) => item.label)).toEqual([
      'Средняя своя цена',
    ]);
  });

  it('filters by category, marketplace and SKU and shows the empty state', async () => {
    const fixture = await renderDashboardPage(PricesPage);
    expectRequest().flush(createPricesResponse());
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    const select = element.querySelector<HTMLSelectElement>('.filter-field select')!;
    select.value = 'Посуда';
    select.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    await fixture.whenStable();
    const categoryRequest = expectRequest();
    expect(categoryRequest.request.params.get('category')).toBe('Посуда');
    categoryRequest.flush(createEmptyPricesResponse());
    fixture.detectChanges();
    await fixture.whenStable();
    expect(element.textContent).toContain('Данных о ценах за период нет');
    expect(element.textContent).not.toContain('синка');
    expect(context.createChart).toHaveBeenCalledTimes(1);

    const toggles = element.querySelectorAll<HTMLButtonElement>('.marketplace-filter button');
    toggles[2]!.click();
    fixture.detectChanges();
    await fixture.whenStable();
    const marketplaceRequest = expectRequest();
    expect(marketplaceRequest.request.params.get('marketplace')).toBe('ozon');
    expect(marketplaceRequest.request.params.get('category')).toBe('Посуда');
    marketplaceRequest.flush(createPricesResponse({ marketplace: 'ozon', category: 'Посуда' }));
    fixture.detectChanges();
    await fixture.whenStable();

    const input = element.querySelector<HTMLInputElement>('.filter-field input')!;
    input.value = 'OZ-1';
    input.dispatchEvent(new Event('input'));
    input.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    await fixture.whenStable();
    const skuRequest = expectRequest();
    expect(skuRequest.request.params.get('sku')).toBe('OZ-1');
    skuRequest.flush(createPricesResponse({ sku: 'OZ-1' }));
  });
});
