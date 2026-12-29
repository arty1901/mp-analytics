import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatButtonToggleModule, type MatButtonToggleChange } from '@angular/material/button-toggle';
import { MatCardModule } from '@angular/material/card';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { Router } from '@angular/router';
import { EMPTY, catchError, map, of, switchMap } from 'rxjs';
import type {
  AssortmentResponse,
  AssortmentSku,
  MarketplaceValue,
} from '../../core/api/api.models';
import { DashboardsApi } from '../../core/api/dashboards-api.service';
import { ReportsApi } from '../../core/api/reports-api.service';
import { problemTitle } from '../../core/http/problem-details';
import { AskAiButton } from '../../shared/ask-ai-button/ask-ai-button';
import type { LineChartDatasetInput } from '../../shared/chart/chart-factory';
import { LineChart } from '../../shared/chart/line-chart';
import { CountPipe } from '../../shared/format/count.pipe';
import { DecimalPipe } from '../../shared/format/decimal.pipe';
import { MskDatePipe } from '../../shared/format/msk-date.pipe';
import { MoneyPipe } from '../../shared/format/money.pipe';
import { PercentPipe } from '../../shared/format/percent.pipe';
import { isPeriodRangeValid, periodForPreset, type PeriodRange } from '../../shared/format/period';
import { PeriodSelector } from '../../shared/period-selector/period-selector';
import {
  ariaSortFor,
  nextTableSort,
  sortIndicatorFor,
  sortTableRows,
  type SortDirection,
  type SortValue,
  type TableSortState,
} from '../../shared/format/table-sort';
import { ScrollHintDirective } from '../../shared/scroll-hint/scroll-hint.directive';
import { createTablePager, ShowMore } from '../../shared/show-more/show-more';
import { marketplaceLabel, reportMarketplace, shortDate, uniqueOptions } from './dashboard-helpers';

type FilterChipKey = 'marketplace' | 'category' | 'sku';
type AssortmentSortKey =
  | 'marketplace'
  | 'vendorCode'
  | 'title'
  | 'category'
  | 'gmvBought'
  | 'grossProfit'
  | 'grossMarginPercent'
  | 'abcRevenue'
  | 'abcProfit'
  | 'xyz'
  | 'coefficientOfVariationPercent'
  | 'latestStock'
  | 'flags';

interface FilterChip {
  key: FilterChipKey;
  label: string;
}

@Component({
  selector: 'app-assortment-page',
  imports: [
    AskAiButton,
    CountPipe,
    DecimalPipe,
    LineChart,
    MatButtonModule,
    MatButtonToggleModule,
    MatCardModule,
    MatProgressSpinnerModule,
    MskDatePipe,
    MoneyPipe,
    PercentPipe,
    PeriodSelector,
    ScrollHintDirective,
    ShowMore,
  ],
  templateUrl: './assortment-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AssortmentPage {
  private readonly api = inject(DashboardsApi);
  private readonly reportsApi = inject(ReportsApi);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly period = signal<PeriodRange>(periodForPreset(30));
  protected readonly periodValid = computed(() => isPeriodRangeValid(this.period()));
  protected readonly marketplace = signal<'' | MarketplaceValue>('');
  protected readonly category = signal('');
  protected readonly sku = signal('');
  protected readonly skuDraft = signal('');
  protected readonly data = signal<AssortmentResponse | null>(null);
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly exporting = signal(false);
  protected readonly exportError = signal<string | null>(null);

  private readonly reloadTick = signal(0);

  protected readonly marketplaceLabel = marketplaceLabel;
  protected readonly sort = signal<TableSortState<AssortmentSortKey> | null>(null);
  private readonly sortAccessors: Record<AssortmentSortKey, (row: AssortmentSku) => SortValue> = {
    marketplace: (row) => marketplaceLabel(row.marketplace),
    vendorCode: (row) => row.vendorCode,
    title: (row) => row.title,
    category: (row) => row.category,
    gmvBought: (row) => row.gmvBought,
    grossProfit: (row) => row.grossProfit,
    grossMarginPercent: (row) => row.grossMarginPercent,
    abcRevenue: (row) => row.abcRevenue,
    abcProfit: (row) => row.abcProfit,
    xyz: (row) => row.xyz,
    coefficientOfVariationPercent: (row) => row.coefficientOfVariationPercent,
    latestStock: (row) => row.latestStock,
    flags: (row) => (row.isNew ? 2 : 0) + (row.deadStock ? 1 : 0),
  };
  protected readonly sortedBySku = computed(() =>
    sortTableRows(this.data()?.bySku ?? [], this.sort(), (row, key) =>
      this.sortAccessors[key](row),
    ),
  );
  protected readonly bySkuPager = createTablePager();
  protected readonly visibleBySku = computed(() => this.bySkuPager.slice(this.sortedBySku()));
  protected readonly ariaSort = (key: AssortmentSortKey) => ariaSortFor(this.sort(), key);
  protected readonly sortIndicator = (key: AssortmentSortKey) => sortIndicatorFor(this.sort(), key);
  private readonly requestState = computed(() => ({
    period: this.period(),
    marketplace: this.marketplace(),
    category: this.category(),
    sku: this.sku(),
    tick: this.reloadTick(),
  }));

  protected readonly categories = computed(() =>
    uniqueOptions(this.data()?.categories ?? [], this.category()),
  );
  protected readonly filterChips = computed<FilterChip[]>(() => {
    const chips: FilterChip[] = [];
    if (this.marketplace()) {
      chips.push({
        key: 'marketplace',
        label: `Маркетплейс: ${marketplaceLabel(this.marketplace())}`,
      });
    }

    if (this.category()) {
      chips.push({ key: 'category', label: `Категория: ${this.category()}` });
    }

    if (this.sku()) {
      chips.push({ key: 'sku', label: `SKU: ${this.sku()}` });
    }

    return chips;
  });
  protected readonly chartLabels = computed(() =>
    (this.data()?.series ?? []).map((point) => shortDate(point.date)),
  );
  protected readonly chartDatasets = computed<LineChartDatasetInput[]>(() => {
    const series = this.data()?.series ?? [];
    if (series.length === 0) {
      return [];
    }

    return [
      {
        label: 'GMV выкупленный',
        data: series.map((point) => point.gmvBought),
        color: '#047857',
      },
      {
        label: 'Валовая прибыль',
        data: series.map((point) => point.grossProfit),
        color: '#b45309',
      },
    ];
  });

  constructor() {
    toObservable(this.requestState)
      .pipe(
        switchMap(({ period, marketplace, category, sku }) => {
          this.data.set(null);
          this.error.set(null);
          this.exportError.set(null);
          this.bySkuPager.reset();
          if (!isPeriodRangeValid(period)) {
            this.loading.set(false);
            return EMPTY;
          }

          this.loading.set(true);
          return this.api
            .getAssortment({
              from: period.from,
              to: period.to,
              marketplace: marketplace || undefined,
              category: category || undefined,
              sku: sku || undefined,
            })
            .pipe(
              map((result) => ({ result, error: null as string | null })),
              catchError((failure: unknown) => of({ result: null, error: problemTitle(failure) })),
            );
        }),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe(({ result, error }) => {
        this.loading.set(false);
        if (result) {
          this.data.set(result);
          this.error.set(null);
          this.exportError.set(null);
        } else {
          this.data.set(null);
          this.error.set(error);
        }
      });
  }

  protected sortBy(key: AssortmentSortKey, initialDirection: SortDirection = 'desc'): void {
    this.sort.set(nextTableSort(this.sort(), key, initialDirection));
  }

  protected onPeriodChange(period: PeriodRange): void {
    this.period.set(period);
    this.clearDisplayedData();
  }

  protected onMarketplaceChange(event: MatButtonToggleChange): void {
    this.marketplace.set(event.value as '' | MarketplaceValue);
    this.clearDisplayedData();
  }

  protected onCategoryChange(event: Event): void {
    this.category.set((event.target as HTMLSelectElement).value);
    this.clearDisplayedData();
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
      this.sku.set(value);
      this.clearDisplayedData();
    }
  }

  protected clearFilter(key: FilterChipKey): void {
    if (key === 'marketplace') {
      this.marketplace.set('');
    } else if (key === 'category') {
      this.category.set('');
    } else {
      this.sku.set('');
      this.skuDraft.set('');
    }

    this.clearDisplayedData();
  }

  protected resetFilters(): void {
    this.marketplace.set('');
    this.category.set('');
    this.sku.set('');
    this.skuDraft.set('');
    this.clearDisplayedData();
  }

  protected drillSku(vendorCode: string | null): void {
    if (!vendorCode) {
      return;
    }

    this.skuDraft.set(vendorCode);
    this.sku.set(vendorCode);
    this.clearDisplayedData();
  }

  protected reload(): void {
    this.reloadTick.update((value) => value + 1);
  }

  protected exportReport(): void {
    const current = this.data();
    if (this.exporting() || !current || !this.periodValid()) {
      return;
    }

    this.exporting.set(true);
    this.exportError.set(null);
    this.reportsApi
      .create({
        type: 'assortment',
        marketplace: reportMarketplace(current.marketplace),
        dateFrom: current.from,
        dateTo: current.to,
        category: current.category,
        sku: current.sku,
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.exporting.set(false);
          void this.router.navigate(['/reports']);
        },
        error: (failure: unknown) => {
          this.exporting.set(false);
          this.exportError.set(problemTitle(failure));
        },
      });
  }

  private clearDisplayedData(): void {
    this.data.set(null);
    this.error.set(null);
    this.exportError.set(null);
  }
}
