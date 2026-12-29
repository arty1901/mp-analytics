import { vi } from 'vitest';
import {
  configureDashboardTest,
  expectDashboardTableAccessibility,
  readAskAiUrl,
  renderDashboardPage,
  type DashboardTestContext,
} from '../../../testing/dashboard-test-helpers';
import {
  createEmptyFinanceResponse,
  createFinanceResponse,
} from '../../../testing/dashboard-fixtures';
import { FinancePage } from './finance-page';

describe('FinancePage', () => {
  let context: DashboardTestContext;

  beforeEach(() => {
    context = configureDashboardTest(FinancePage);
  });

  afterEach(() => {
    vi.useRealTimers();
    vi.restoreAllMocks();
    context.http.verify();
  });

  function expectRequest() {
    return context.http.expectOne((request) => request.url === '/api/v1/dashboard/finance');
  }

  it('loads finance KPIs, reconciliation, unit economics, operations and exports', async () => {
    const fixture = await renderDashboardPage(FinancePage);
    expectRequest().flush(createFinanceResponse());
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    const text = element.textContent ?? '';
    const askUrl = readAskAiUrl(element, 'dashboards/finance');

    expect(askUrl.searchParams.get('from')).toBe('2026-11-29');
    expect(text).toContain('100\u00A0000,00\u00A0₽');
    expect(text).toContain('22\u00A0100,00\u00A0₽');
    expect(text).toContain('32,90\u00A0%');
    expect(text).toContain('Расхождение');
    expect(text).toContain('Сходится');
    expect(text).toContain('Себестоимость указана не для всех SKU');
    expect(text).toContain('TSH-BASIC-01');
    expect(text).toContain('Продажа');
    expect(text).toContain('Комиссия');
    expect(text).toContain('ORD-1');
    expect(context.createChart).toHaveBeenCalledTimes(1);
    expect(context.createChart.mock.calls[0]?.[1]?.datasets.map((item) => item.label)).toEqual([
      'Выручка',
      'Чистая выручка',
      'Маржинальная прибыль',
    ]);
    expect(element.querySelectorAll('.dashboard-kpi-card')).toHaveLength(7);
    expect(element.querySelector('.dashboard-kpi-grid--seven')).not.toBeNull();
    expectDashboardTableAccessibility(element, 4);

    (element.querySelector('.dashboard-actions button') as HTMLButtonElement).click();
    await fixture.whenStable();
    const reportRequest = context.http.expectOne('/api/v1/reports');
    expect(reportRequest.request.body).toEqual({
      type: 'finance',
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

  it('applies category and SKU filters and resets them', async () => {
    const fixture = await renderDashboardPage(FinancePage);
    expectRequest().flush(createFinanceResponse());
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
    categoryRequest.flush(createFinanceResponse({ category: 'Футболки' }));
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
    expect(skuRequest.request.params.get('category')).toBe('Футболки');
    skuRequest.flush(createFinanceResponse({ category: 'Футболки', sku: 'TSH-BASIC-01' }));
    fixture.detectChanges();
    await fixture.whenStable();
    expect(element.querySelector('.filter-chips')?.textContent).toContain('SKU: TSH-BASIC-01');

    (element.querySelector('.filter-reset') as HTMLButtonElement).click();
    fixture.detectChanges();
    await fixture.whenStable();
    const resetRequest = expectRequest();
    expect(resetRequest.request.params.has('category')).toBe(false);
    expect(resetRequest.request.params.has('sku')).toBe(false);
    resetRequest.flush(createFinanceResponse());
  });

  it('shows a filter-aware empty state, disables export and resets filters', async () => {
    const fixture = await renderDashboardPage(FinancePage);
    expectRequest().flush(createFinanceResponse());
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    const input = element.querySelector<HTMLInputElement>('.filter-field input')!;
    input.value = 'HD-404';
    input.dispatchEvent(new Event('input'));
    input.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    await fixture.whenStable();
    const filteredRequest = expectRequest();
    expect(filteredRequest.request.params.get('sku')).toBe('HD-404');
    filteredRequest.flush(createEmptyFinanceResponse());
    fixture.detectChanges();
    await fixture.whenStable();

    expect(element.textContent).toContain('По выбранным фильтрам');
    expect(element.textContent).not.toContain('Запустите полную синхронизацию');
    expect(element.querySelector('.filter-chips')?.textContent).toContain('SKU: HD-404');
    expect(element.querySelector<HTMLButtonElement>('.dashboard-actions button')?.disabled).toBe(
      true,
    );
    const resetButton = Array.from(
      element.querySelectorAll<HTMLButtonElement>('.dashboard-empty-card button'),
    ).find((button) => button.textContent?.includes('Сбросить фильтры'))!;
    expect(resetButton).toBeTruthy();

    resetButton.click();
    fixture.detectChanges();
    await fixture.whenStable();
    const resetRequest = expectRequest();
    expect(resetRequest.request.params.has('sku')).toBe(false);
    resetRequest.flush(createFinanceResponse());
  });

  it('sorts the SKU unit economics table by revenue and exposes aria-sort', async () => {
    const fixture = await renderDashboardPage(FinancePage);
    const response = createFinanceResponse();
    const base = response.bySku[0]!;
    expectRequest().flush({
      ...response,
      bySku: [
        { ...base, productId: 'p1', vendorCode: 'SKU-A', revenue: 50000 },
        { ...base, productId: 'p2', vendorCode: 'SKU-B', revenue: 100000 },
      ],
    });
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    const firstSku = () =>
      element.querySelector('.dashboard-table .link-button')?.textContent?.trim();
    const button = Array.from(element.querySelectorAll<HTMLButtonElement>('.sort-button')).find(
      (candidate) => candidate.textContent?.trim().startsWith('Выручка'),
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

  it('shows errors with retry and an empty state', async () => {
    const fixture = await renderDashboardPage(FinancePage);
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
    expectRequest().flush(createEmptyFinanceResponse());
    fixture.detectChanges();
    await fixture.whenStable();

    expect(element.textContent).toContain('Финансовых операций за период нет');
    expect(context.createChart).not.toHaveBeenCalled();
    expect(element.querySelector('.dashboard-table')).toBeNull();
    expect(element.querySelector<HTMLButtonElement>('.dashboard-actions button')?.disabled).toBe(
      true,
    );
  });
});
