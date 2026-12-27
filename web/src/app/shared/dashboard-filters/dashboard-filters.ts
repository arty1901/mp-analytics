import {
  ChangeDetectionStrategy,
  Component,
  computed,
  input,
  linkedSignal,
  output,
} from '@angular/core';
import { MatButtonToggleModule, type MatButtonToggleChange } from '@angular/material/button-toggle';
import type { MarketplaceValue } from '../../core/api/api.models';
import type { PeriodRange } from '../format/period';
import { PeriodSelector } from '../period-selector/period-selector';

export type DashboardFilterKey = 'marketplace' | 'category' | 'sku' | 'warehouse';

interface FilterChip {
  key: DashboardFilterKey;
  label: string;
}

@Component({
  selector: 'app-dashboard-filters',
  imports: [MatButtonToggleModule, PeriodSelector],
  templateUrl: './dashboard-filters.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DashboardFilters {
  readonly period = input.required<PeriodRange>();
  readonly marketplace = input<'' | MarketplaceValue>('');
  readonly showMarketplace = input(true);
  readonly category = input('');
  readonly categoryOptions = input<string[]>([]);
  readonly showCategory = input(false);
  readonly sku = input('');
  readonly showSku = input(false);
  readonly warehouse = input('');
  readonly warehouseOptions = input<string[]>([]);
  readonly showWarehouse = input(false);

  readonly periodChange = output<PeriodRange>();
  readonly marketplaceChange = output<'' | MarketplaceValue>();
  readonly categoryChange = output<string>();
  readonly skuChange = output<string>();
  readonly warehouseChange = output<string>();

  protected readonly skuDraft = linkedSignal(() => this.sku());

  protected readonly filterChips = computed<FilterChip[]>(() => {
    const chips: FilterChip[] = [];
    if (this.showMarketplace() && this.marketplace()) {
      chips.push({
        key: 'marketplace',
        label: `Маркетплейс: ${marketplaceText(this.marketplace())}`,
      });
    }

    if (this.showCategory() && this.category()) {
      chips.push({ key: 'category', label: `Категория: ${this.category()}` });
    }

    if (this.showSku() && this.sku()) {
      chips.push({ key: 'sku', label: `SKU: ${this.sku()}` });
    }

    if (this.showWarehouse() && this.warehouse()) {
      chips.push({ key: 'warehouse', label: `Склад: ${this.warehouse()}` });
    }

    return chips;
  });

  protected onPeriodChange(period: PeriodRange): void {
    this.periodChange.emit(period);
  }

  protected onMarketplaceChange(event: MatButtonToggleChange): void {
    this.marketplaceChange.emit(event.value as '' | MarketplaceValue);
  }

  protected onCategoryChange(event: Event): void {
    this.categoryChange.emit((event.target as HTMLSelectElement).value);
  }

  protected onWarehouseChange(event: Event): void {
    this.warehouseChange.emit((event.target as HTMLSelectElement).value);
  }

  protected onSkuInput(event: Event): void {
    this.skuDraft.set((event.target as HTMLInputElement).value);
  }

  protected onSkuKeydown(event: KeyboardEvent): void {
    if (event.key === 'Enter') {
      event.preventDefault();
      this.applySku();
    }
  }

  protected applySku(): void {
    const value = this.skuDraft().trim();
    this.skuDraft.set(value);
    if (value !== this.sku()) {
      this.skuChange.emit(value);
    }
  }

  protected clearFilter(key: DashboardFilterKey): void {
    switch (key) {
      case 'marketplace':
        this.marketplaceChange.emit('');
        break;
      case 'category':
        this.categoryChange.emit('');
        break;
      case 'sku':
        this.skuDraft.set('');
        this.skuChange.emit('');
        break;
      case 'warehouse':
        this.warehouseChange.emit('');
        break;
    }
  }

  protected resetFilters(): void {
    this.skuDraft.set('');
    if (this.marketplace()) {
      this.marketplaceChange.emit('');
    }

    if (this.category()) {
      this.categoryChange.emit('');
    }

    if (this.sku()) {
      this.skuChange.emit('');
    }

    if (this.warehouse()) {
      this.warehouseChange.emit('');
    }
  }
}

function marketplaceText(value: string): string {
  if (value === 'wb') {
    return 'WB';
  }

  if (value === 'ozon') {
    return 'Ozon';
  }

  return value;
}
