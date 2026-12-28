import { vi } from 'vitest';
import {
  configureDashboardTest,
  expectDashboardTableAccessibility,
  readAskAiUrl,
  renderDashboardPage,
  type DashboardTestContext,
} from '../../../testing/dashboard-test-helpers';
import {
  createEmptyFunnelResponse,
  createFunnelResponse,
} from '../../../testing/dashboard-fixtures';
import { FunnelPage } from './funnel-page';

describe('FunnelPage', () => {
  let context: DashboardTestContext;

  beforeEach(() => {
    context = configureDashboardTest(FunnelPage);
  });

  afterEach(() => {
    vi.useRealTimers();
    vi.restoreAllMocks();
    context.http.verify();
  });

  function expectRequest() {
    return context.http.expectOne((request) => request.url === '/api/v1/dashboard/funnel');
  }

  it('loads funnel metrics, chart and accessible table and exports a report', async () => {
    const fixture = await renderDashboardPage(FunnelPage);
    const request = expectRequest();
    expect(request.request.params.get('from')).toBe('2026-11-29');
    expect(request.request.params.get('to')).toBe('2026-12-28');
    request.flush(createFunnelResponse());
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    const text = element.textContent ?? '';
    const askUrl = readAskAiUrl(element, 'dashboards/funnel');

    expect(askUrl.searchParams.get('from')).toBe('2026-11-29');
    expect(askUrl.searchParams.get('to')).toBe('2026-12-28');
    expect(text).toContain('29.11.2026 – 28.12.2026');
    expect(text).toContain('1\u00A0000');
    expect(text).toContain('20,00\u00A0%');
    expect(text).toContain('4,00\u00A0%');
    expect(text).toContain('+33,3\u00A0%');
    expect(text).toContain('TSH-BASIC-01');
    expect(text).toContain('Футболка базовая');
    expect(context.createChart).toHaveBeenCalledTimes(1);
    expect(context.createChart.mock.calls[0]?.[1]).toMatchObject({
      labels: ['27.12'],
      datasets: [
        { label: 'Просмотры', format: 'count' },
        { label: 'В корзину', format: 'count' },
        { label: 'Заказы', format: 'count' },
        { label: 'Выкупы', format: 'count' },
      ],
    });
    expectDashboardTableAccessibility(element, 1);

    (element.querySelector('.dashboard-actions button') as HTMLButtonElement).click();
    await fixture.whenStable();
    const reportRequest = context.http.expectOne('/api/v1/reports');
    expect(reportRequest.request.body).toEqual({
      type: 'funnel',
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

  it('applies marketplace, category and SKU filters and resets them', async () => {
    const fixture = await renderDashboardPage(FunnelPage);
    expectRequest().flush(createFunnelResponse());
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    const select = element.querySelector<HTMLSelectElement>('.filter-field select')!;
    select.value = 'Футболки';
    select.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    await fixture.whenStable();
    const categoryRequest = expectRequest();
    expect(categoryRequest.request.params.get('category')).toBe('Футболки');
    categoryRequest.flush(createFunnelResponse({ category: 'Футболки' }));
    fixture.detectChanges();
    await fixture.whenStable();

    const toggles = element.querySelectorAll<HTMLButtonElement>('.marketplace-filter button');
    toggles[2]!.click();
    fixture.detectChanges();
    await fixture.whenStable();
    const marketplaceRequest = expectRequest();
    expect(marketplaceRequest.request.params.get('marketplace')).toBe('ozon');
    marketplaceRequest.flush(createFunnelResponse({ category: 'Футболки', marketplace: 'ozon' }));
    fixture.detectChanges();
    await fixture.whenStable();

    const input = element.querySelector<HTMLInputElement>('.filter-field input')!;
    input.value = 'TSH-BASIC-01';
    input.dispatchEvent(new Event('input'));
    input.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    await fixture.whenStable();
    const skuRequest = expectRequest();
    expect(skuRequest.request.params.get('sku')).toBe('TSH-BASIC-01');
    expect(skuRequest.request.params.get('marketplace')).toBe('ozon');
    skuRequest.flush(
      createFunnelResponse({
        category: 'Футболки',
        marketplace: 'ozon',
        sku: 'TSH-BASIC-01',
      }),
    );
    fixture.detectChanges();
    await fixture.whenStable();

    expect(
      Array.from(element.querySelectorAll('.filter-chip')).map((chip) => chip.textContent?.trim()),
    ).toEqual(['Маркетплейс: Ozon ×', 'Категория: Футболки ×', 'SKU: TSH-BASIC-01 ×']);

    (element.querySelector('.filter-reset') as HTMLButtonElement).click();
    fixture.detectChanges();
    await fixture.whenStable();
    const resetRequest = expectRequest();
    expect(resetRequest.request.params.has('category')).toBe(false);
    expect(resetRequest.request.params.has('marketplace')).toBe(false);
    expect(resetRequest.request.params.has('sku')).toBe(false);
    resetRequest.flush(createFunnelResponse());
  });

  it('shows an empty state without a chart or table', async () => {
    const fixture = await renderDashboardPage(FunnelPage);
    expectRequest().flush(createEmptyFunnelResponse());
    fixture.detectChanges();
    await fixture.whenStable();
    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';

    expect(text).toContain('Данных воронки за период нет');
    expect(context.createChart).not.toHaveBeenCalled();
    expect((fixture.nativeElement as HTMLElement).querySelector('.dashboard-table')).toBeNull();
  });
});
