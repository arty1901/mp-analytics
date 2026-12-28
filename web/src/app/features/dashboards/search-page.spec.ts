import { vi } from 'vitest';
import {
  configureDashboardTest,
  expectDashboardTableAccessibility,
  readAskAiUrl,
  renderDashboardPage,
  type DashboardTestContext,
} from '../../../testing/dashboard-test-helpers';
import {
  createEmptySearchResponse,
  createSearchResponse,
} from '../../../testing/dashboard-fixtures';
import { SearchPage } from './search-page';

describe('SearchPage', () => {
  let context: DashboardTestContext;

  beforeEach(() => {
    context = configureDashboardTest(SearchPage);
  });

  afterEach(() => {
    vi.useRealTimers();
    vi.restoreAllMocks();
    context.http.verify();
  });

  function expectRequest() {
    return context.http.expectOne((request) => request.url === '/api/v1/dashboard/search');
  }

  it('loads search metrics, top queries, SKU table and exports a report', async () => {
    const fixture = await renderDashboardPage(SearchPage);
    expectRequest().flush(createSearchResponse());
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    const text = element.textContent ?? '';
    const askUrl = readAskAiUrl(element, 'dashboards/search');

    expect(askUrl.searchParams.get('marketplace')).toBeNull();
    expect(text).toContain('12,50\u00A0%');
    expect(text).toContain('125\u00A0000,00\u00A0₽');
    expect(text).toContain('12,50');
    expect(text).toContain('футболка базовая');
    expect(text).toContain('TSH-BASIC-01');
    expect(text).toContain('8,50');
    expect(context.createChart).toHaveBeenCalledTimes(1);
    expect(context.createChart.mock.calls[0]?.[1]?.datasets.map((item) => item.label)).toEqual([
      'Показы',
      'Клики',
      'Заказы',
    ]);
    expectDashboardTableAccessibility(element, 2);

    (element.querySelector('.dashboard-actions button') as HTMLButtonElement).click();
    await fixture.whenStable();
    const reportRequest = context.http.expectOne('/api/v1/reports');
    expect(reportRequest.request.body).toEqual({
      type: 'search',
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

  it('applies marketplace and SKU filters and shows the empty state', async () => {
    const fixture = await renderDashboardPage(SearchPage);
    expectRequest().flush(createEmptySearchResponse());
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    expect(element.textContent).toContain('Данных поисковых запросов за период нет');
    expect(context.createChart).not.toHaveBeenCalled();

    const toggles = element.querySelectorAll<HTMLButtonElement>('.marketplace-filter button');
    toggles[1]!.click();
    fixture.detectChanges();
    await fixture.whenStable();
    const marketplaceRequest = expectRequest();
    expect(marketplaceRequest.request.params.get('marketplace')).toBe('wb');
    marketplaceRequest.flush(createSearchResponse({ marketplace: 'wb' }));
    fixture.detectChanges();
    await fixture.whenStable();

    expect(element.textContent).toContain('футболка базовая');
    const input = element.querySelector<HTMLInputElement>('.filter-field input')!;
    input.value = 'TSH-BASIC-01';
    input.dispatchEvent(new Event('input'));
    input.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    await fixture.whenStable();
    const skuRequest = expectRequest();
    expect(skuRequest.request.params.get('sku')).toBe('TSH-BASIC-01');
    expect(skuRequest.request.params.get('marketplace')).toBe('wb');
    skuRequest.flush(createSearchResponse({ marketplace: 'wb', sku: 'TSH-BASIC-01' }));
  });
});
