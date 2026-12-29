import { TestBed } from '@angular/core/testing';
import type { MarketplaceValue } from '../../core/api/api.models';
import type { PeriodRange } from '../format/period';
import { DashboardFilters } from './dashboard-filters';

const PERIOD: PeriodRange = { from: '2026-11-29', to: '2026-12-28', preset: 30 };

describe('DashboardFilters', () => {
  it('renders configured filters and emits marketplace, category and warehouse changes', () => {
    TestBed.configureTestingModule({ imports: [DashboardFilters] });
    const fixture = TestBed.createComponent(DashboardFilters);
    fixture.componentRef.setInput('period', PERIOD);
    fixture.componentRef.setInput('category', 'Футболки');
    fixture.componentRef.setInput('categoryOptions', ['Футболки', 'Худи']);
    fixture.componentRef.setInput('warehouse', 'FBO');
    fixture.componentRef.setInput('warehouseOptions', ['FBO', 'FBS']);
    fixture.componentRef.setInput('showCategory', true);
    fixture.componentRef.setInput('showWarehouse', true);
    const marketplaceChanges: ('' | MarketplaceValue)[] = [];
    const categoryChanges: string[] = [];
    const warehouseChanges: string[] = [];
    fixture.componentInstance.marketplaceChange.subscribe((value) =>
      marketplaceChanges.push(value),
    );
    fixture.componentInstance.categoryChange.subscribe((value) => categoryChanges.push(value));
    fixture.componentInstance.warehouseChange.subscribe((value) => warehouseChanges.push(value));
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;

    expect(element.querySelector('[aria-label="Маркетплейс"]')).not.toBeNull();
    const selects = element.querySelectorAll<HTMLSelectElement>('.filter-field select');
    expect(selects).toHaveLength(2);
    expect(element.querySelector('.filter-field input')).toBeNull();

    selects[0]!.value = 'Худи';
    selects[0]!.dispatchEvent(new Event('change'));
    selects[1]!.value = 'FBS';
    selects[1]!.dispatchEvent(new Event('change'));
    const toggles = element.querySelectorAll<HTMLButtonElement>('.marketplace-filter button');
    toggles[2]!.click();
    fixture.detectChanges();

    expect(categoryChanges).toEqual(['Худи']);
    expect(warehouseChanges).toEqual(['FBS']);
    expect(marketplaceChanges).toEqual(['ozon']);
  });

  it('applies the SKU draft on change and Enter and clears it from chips', () => {
    TestBed.configureTestingModule({ imports: [DashboardFilters] });
    const fixture = TestBed.createComponent(DashboardFilters);
    fixture.componentRef.setInput('period', PERIOD);
    fixture.componentRef.setInput('showSku', true);
    const skuChanges: string[] = [];
    fixture.componentInstance.skuChange.subscribe((value) => skuChanges.push(value));
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const input = element.querySelector<HTMLInputElement>('.filter-field input')!;

    expect(element.querySelector('#dashboard-sku-hint')?.textContent).toContain('Enter');
    expect(input.getAttribute('aria-describedby')).toBe('dashboard-sku-hint');

    input.value = '  TSH-BASIC-01  ';
    input.dispatchEvent(new Event('input'));
    input.dispatchEvent(new Event('change'));
    fixture.componentRef.setInput('sku', 'TSH-BASIC-01');
    fixture.detectChanges();

    expect(skuChanges).toEqual(['TSH-BASIC-01']);
    expect(element.querySelector('.filter-chip')?.textContent).toContain('SKU: TSH-BASIC-01');

    input.value = 'HD-ZIP-02';
    input.dispatchEvent(new Event('input'));
    input.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter' }));
    expect(skuChanges).toEqual(['TSH-BASIC-01', 'HD-ZIP-02']);

    fixture.componentRef.setInput('sku', 'HD-ZIP-02');
    fixture.detectChanges();
    (element.querySelector('.filter-chip') as HTMLButtonElement).click();
    expect(skuChanges.at(-1)).toBe('');
  });

  it('resets active filters and respects hidden filter inputs', () => {
    TestBed.configureTestingModule({ imports: [DashboardFilters] });
    const fixture = TestBed.createComponent(DashboardFilters);
    fixture.componentRef.setInput('period', PERIOD);
    fixture.componentRef.setInput('marketplace', 'wb');
    fixture.componentRef.setInput('category', 'Футболки');
    fixture.componentRef.setInput('sku', 'TSH-BASIC-01');
    fixture.componentRef.setInput('showCategory', true);
    fixture.componentRef.setInput('showSku', true);
    const emitted: string[] = [];
    fixture.componentInstance.marketplaceChange.subscribe((value) => emitted.push(`mp:${value}`));
    fixture.componentInstance.categoryChange.subscribe((value) => emitted.push(`cat:${value}`));
    fixture.componentInstance.skuChange.subscribe((value) => emitted.push(`sku:${value}`));
    const periodChanges: PeriodRange[] = [];
    fixture.componentInstance.periodChange.subscribe((value) => periodChanges.push(value));
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;

    expect(element.querySelectorAll('.filter-chip')).toHaveLength(3);
    expect(element.querySelector('.filter-field input')).not.toBeNull();
    (element.querySelector('.filter-reset') as HTMLButtonElement).click();

    expect(emitted).toEqual(['mp:', 'cat:', 'sku:']);

    const inputs = element.querySelectorAll<HTMLInputElement>('input[type="date"]');
    inputs[0]!.value = '2026-12-01';
    inputs[0]!.dispatchEvent(new Event('change'));
    expect(periodChanges).toHaveLength(1);
    expect(periodChanges[0]?.from).toBe('2026-12-01');
    expect(periodChanges[0]?.preset).toBeNull();
  });
});
