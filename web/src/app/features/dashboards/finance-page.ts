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
import { MatCardModule } from '@angular/material/card';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { Router, RouterLink } from '@angular/router';
import { EMPTY, catchError, map, of, switchMap } from 'rxjs';
import type { FinanceResponse, FinanceSku, MarketplaceValue } from '../../core/api/api.models';
import { DashboardsApi } from '../../core/api/dashboards-api.service';
import { ReportsApi } from '../../core/api/reports-api.service';
import { problemTitle } from '../../core/http/problem-details';
import { AskAiButton } from '../../shared/ask-ai-button/ask-ai-button';
import type { LineChartDatasetInput } from '../../shared/chart/chart-factory';
import { LineChart } from '../../shared/chart/line-chart';
import { DashboardFilters } from '../../shared/dashboard-filters/dashboard-filters';
import { CountPipe } from '../../shared/format/count.pipe';
import { MskDatePipe, MskDateTimePipe } from '../../shared/format/msk-date.pipe';
import { MoneyPipe } from '../../shared/format/money.pipe';
import { PercentPipe } from '../../shared/format/percent.pipe';
import { isPeriodRangeValid, periodForPreset, type PeriodRange } from '../../shared/format/period';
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

type FinanceSortKey =
  | 'marketplace'
  | 'vendorCode'
  | 'title'
  | 'revenue'
  | 'commission'
  | 'logistics'
  | 'storage'
  | 'acquiring'
  | 'penalties'
  | 'deductions'
  | 'otherDeductions'
  | 'totalDeductions'
  | 'netRevenue'
  | 'cogs'
  | 'ads'
  | 'contributionMargin'
  | 'contributionMarginPercent'
  | 'unitsBought'
  | 'unitsWithoutCost'
  | 'contributionPerUnit';

@Component({
  selector: 'app-finance-page',
  imports: [
    AskAiButton,
    CountPipe,
    DashboardFilters,
    LineChart,
    MatButtonModule,
    MatCardModule,
    MatProgressSpinnerModule,
    MskDatePipe,
    MskDateTimePipe,
    MoneyPipe,
    PercentPipe,
    RouterLink,
    ScrollHintDirective,
    ShowMore,
  ],
  templateUrl: './finance-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class FinancePage {
  private readonly api = inject(DashboardsApi);
  private readonly reportsApi = inject(ReportsApi);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly period = signal<PeriodRange>(periodForPreset(30));
  protected readonly periodValid = computed(() => isPeriodRangeValid(this.period()));
  protected readonly marketplace = signal<'' | MarketplaceValue>('');
  protected readonly category = signal('');
  protected readonly sku = signal('');
  protected readonly data = signal<FinanceResponse | null>(null);
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly exporting = signal(false);
  protected readonly exportError = signal<string | null>(null);

  private readonly reloadTick = signal(0);

  protected readonly marketplaceLabel = marketplaceLabel;
  protected readonly sort = signal<TableSortState<FinanceSortKey> | null>(null);
  private readonly sortAccessors: Record<FinanceSortKey, (row: FinanceSku) => SortValue> = {
    marketplace: (row) => marketplaceLabel(row.marketplace),
    vendorCode: (row) => row.vendorCode,
    title: (row) => row.title,
    revenue: (row) => row.revenue,
    commission: (row) => row.commission,
    logistics: (row) => row.logistics,
    storage: (row) => row.storage,
    acquiring: (row) => row.acquiring,
    penalties: (row) => row.penalties,
    deductions: (row) => row.deductions,
    otherDeductions: (row) => row.otherDeductions,
    totalDeductions: (row) => row.totalDeductions,
    netRevenue: (row) => row.netRevenue,
    cogs: (row) => row.cogs,
    ads: (row) => row.ads,
    contributionMargin: (row) => row.contributionMargin,
    contributionMarginPercent: (row) => row.contributionMarginPercent,
    unitsBought: (row) => row.unitsBought,
    unitsWithoutCost: (row) => row.unitsWithoutCost,
    contributionPerUnit: (row) => row.contributionPerUnit,
  };
  protected readonly sortedBySku = computed(() =>
    sortTableRows(this.data()?.bySku ?? [], this.sort(), (row, key) =>
      this.sortAccessors[key](row),
    ),
  );
  protected readonly bySkuPager = createTablePager();
  protected readonly operationsPager = createTablePager();
  protected readonly visibleBySku = computed(() => this.bySkuPager.slice(this.sortedBySku()));
  protected readonly visibleOperations = computed(() =>
    this.operationsPager.slice(this.data()?.operations ?? []),
  );
  protected readonly ariaSort = (key: FinanceSortKey) => ariaSortFor(this.sort(), key);
  protected readonly sortIndicator = (key: FinanceSortKey) => sortIndicatorFor(this.sort(), key);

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
  protected readonly isEmpty = computed(() => {
    const current = this.data();
    if (!current) {
      return false;
    }

    return (
      current.current.operationsCount === 0 &&
      current.current.revenue === 0 &&
      current.current.cogs === 0 &&
      current.bySku.length === 0 &&
      current.operations.length === 0
    );
  });
  protected readonly hasActiveFilters = computed(() =>
    Boolean(this.marketplace() || this.category() || this.sku()),
  );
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
        label: 'Выручка',
        data: series.map((point) => point.revenue),
        color: '#2563eb',
      },
      {
        label: 'Чистая выручка',
        data: series.map((point) => point.netRevenue),
        color: '#047857',
      },
      {
        label: 'Маржинальная прибыль',
        data: series.map((point) => point.contributionMargin),
        color: '#7c3aed',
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
          this.operationsPager.reset();
          if (!isPeriodRangeValid(period)) {
            this.loading.set(false);
            return EMPTY;
          }

          this.loading.set(true);
          return this.api
            .getFinance({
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

  protected sortBy(key: FinanceSortKey, initialDirection: SortDirection = 'desc'): void {
    this.sort.set(nextTableSort(this.sort(), key, initialDirection));
  }

  protected reconciliationLabel(status: string): string {
    switch (status) {
      case 'matched':
        return 'Сходится';
      case 'mismatch':
        return 'Расхождение';
      case 'unavailable':
        return 'Нет данных';
      default:
        return status;
    }
  }

  protected drillSku(vendorCode: string | null): void {
    if (vendorCode) {
      this.sku.set(vendorCode);
    }
  }

  protected reload(): void {
    this.reloadTick.update((value) => value + 1);
  }

  protected resetFilters(): void {
    this.marketplace.set('');
    this.category.set('');
    this.sku.set('');
  }

  protected exportReport(): void {
    const current = this.data();
    if (this.exporting() || !current || !this.periodValid() || this.isEmpty()) {
      return;
    }

    this.exporting.set(true);
    this.exportError.set(null);
    this.reportsApi
      .create({
        type: 'finance',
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
}
