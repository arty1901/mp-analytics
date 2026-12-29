import { vi } from 'vitest';
import {
  configureDashboardTest,
  expectDashboardTableAccessibility,
  readAskAiUrl,
  renderDashboardPage,
  type DashboardTestContext,
} from '../../../testing/dashboard-test-helpers';
import {
  createEmptySuppliesResponse,
  createSuppliesResponse,
} from '../../../testing/dashboard-fixtures';
import { SuppliesPage } from './supplies-page';

describe('SuppliesPage', () => {
  let context: DashboardTestContext;

  beforeEach(() => {
    context = configureDashboardTest(SuppliesPage);
  });

  afterEach(() => {
    vi.useRealTimers();
    vi.restoreAllMocks();
    context.http.verify();
  });

  function expectRequest() {
    return context.http.expectOne((request) => request.url === '/api/v1/dashboard/supplies');
  }

  it('loads supplies KPIs, statuses, warehouses, list and exports', async () => {
    const fixture = await renderDashboardPage(SuppliesPage);
    expectRequest().flush(createSuppliesResponse());
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    const text = element.textContent ?? '';
    const askUrl = readAskAiUrl(element, 'dashboards/supplies');

    expect(askUrl.searchParams.get('from')).toBe('2026-11-29');
    expect(text).toContain('93,33\u00A0%');
    expect(text).toContain('66,67\u00A0%');
    expect(text).toContain('2,50');
    expect(text).toContain('Коледино');
    expect(text).toContain('SUP-1');
    expect(text).toContain('Принята');
    expect(text).toContain('Да');
    expect(context.createChart).toHaveBeenCalledTimes(1);
    expect(context.createChart.mock.calls[0]?.[1]?.datasets.map((item) => item.label)).toEqual([
      'План, ед.',
      'Принято, ед.',
      'Отклонено, ед.',
    ]);
    expectDashboardTableAccessibility(element, 3);
    expect(element.querySelector('.filter-field input')).toBeNull();

    (element.querySelector('.dashboard-actions button') as HTMLButtonElement).click();
    await fixture.whenStable();
    const reportRequest = context.http.expectOne('/api/v1/reports');
    expect(reportRequest.request.body).toEqual({
      type: 'supplies',
      marketplace: null,
      dateFrom: '2026-11-29',
      dateTo: '2026-12-28',
      warehouse: null,
    });
    reportRequest.flush({ id: 'report-1', status: 'queued' });
    await fixture.whenStable();
    expect(context.navigateSpy).toHaveBeenCalledWith(['/reports']);
  });

  it('filters by marketplace and warehouse and resets filters', async () => {
    const fixture = await renderDashboardPage(SuppliesPage);
    expectRequest().flush(createSuppliesResponse());
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    const select = element.querySelector<HTMLSelectElement>('.filter-field select')!;
    select.value = 'Коледино';
    select.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    await fixture.whenStable();
    const warehouseRequest = expectRequest();
    expect(warehouseRequest.request.params.get('warehouse')).toBe('Коледино');
    warehouseRequest.flush(createSuppliesResponse({ warehouse: 'Коледино' }));
    fixture.detectChanges();
    await fixture.whenStable();

    const toggles = element.querySelectorAll<HTMLButtonElement>('.marketplace-filter button');
    toggles[1]!.click();
    fixture.detectChanges();
    await fixture.whenStable();
    const marketplaceRequest = expectRequest();
    expect(marketplaceRequest.request.params.get('marketplace')).toBe('wb');
    expect(marketplaceRequest.request.params.get('warehouse')).toBe('Коледино');
    marketplaceRequest.flush(createSuppliesResponse({ marketplace: 'wb', warehouse: 'Коледино' }));
    fixture.detectChanges();
    await fixture.whenStable();
    expect(
      Array.from(element.querySelectorAll('.filter-chip')).map((chip) => chip.textContent?.trim()),
    ).toEqual(['Маркетплейс: WB ×', 'Склад: Коледино ×']);

    (element.querySelector('.filter-reset') as HTMLButtonElement).click();
    fixture.detectChanges();
    await fixture.whenStable();
    const resetRequest = expectRequest();
    expect(resetRequest.request.params.has('marketplace')).toBe(false);
    expect(resetRequest.request.params.has('warehouse')).toBe(false);
    resetRequest.flush(createSuppliesResponse());
  });

  it('shows an empty state without chart or tables', async () => {
    const fixture = await renderDashboardPage(SuppliesPage);
    expectRequest().flush(createEmptySuppliesResponse());
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    expect(element.textContent).toContain('Данных поставок за период нет');
    expect(element.textContent).not.toContain('синка');
    expect(context.createChart).not.toHaveBeenCalled();
    expect(element.querySelector('.dashboard-table')).toBeNull();
  });
});
