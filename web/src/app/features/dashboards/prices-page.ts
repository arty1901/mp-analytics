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
import type { MarketplaceValue, PricesResponse } from '../../core/api/api.models';
import { DashboardsApi } from '../../core/api/dashboards-api.service';
import { ReportsApi } from '../../core/api/reports-api.service';
import { problemTitle } from '../../core/http/problem-details';
import { AskAiButton } from '../../shared/ask-ai-button/ask-ai-button';
import type { LineChartDatasetInput } from '../../shared/chart/chart-factory';
import { LineChart } from '../../shared/chart/line-chart';
import { DashboardFilters } from '../../shared/dashboard-filters/dashboard-filters';
import { CountPipe } from '../../shared/format/count.pipe';
import { MskDatePipe } from '../../shared/format/msk-date.pipe';
import { MoneyPipe } from '../../shared/format/money.pipe';
import { PercentPipe } from '../../shared/format/percent.pipe';
import { isPeriodRangeValid, periodForPreset, type PeriodRange } from '../../shared/format/period';
import { ScrollHintDirective } from '../../shared/scroll-hint/scroll-hint.directive';
import { createTablePager, ShowMore } from '../../shared/show-more/show-more';
import { marketplaceLabel, reportMarketplace, shortDate, uniqueOptions } from './dashboard-helpers';

@Component({
  selector: 'app-prices-page',
  imports: [
    AskAiButton,
    CountPipe,
    DashboardFilters,
    LineChart,
    MatButtonModule,
    MatCardModule,
    MatProgressSpinnerModule,
    MskDatePipe,
    MoneyPipe,
    PercentPipe,
    RouterLink,
    ScrollHintDirective,
    ShowMore,
  ],
  templateUrl: './prices-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PricesPage {
  private readonly api = inject(DashboardsApi);
  private readonly reportsApi = inject(ReportsApi);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly period = signal<PeriodRange>(periodForPreset(30));
  protected readonly periodValid = computed(() => isPeriodRangeValid(this.period()));
  protected readonly marketplace = signal<'' | MarketplaceValue>('');
  protected readonly category = signal('');
  protected readonly sku = signal('');
  protected readonly data = signal<PricesResponse | null>(null);
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly exporting = signal(false);
  protected readonly exportError = signal<string | null>(null);

  private readonly reloadTick = signal(0);

  protected readonly marketplaceLabel = marketplaceLabel;
  protected readonly productPager = createTablePager();
  protected readonly visibleProducts = computed(() =>
    this.productPager.slice(this.data()?.products ?? []),
  );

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

    return current.totals.productsCount === 0 && current.products.length === 0;
  });
  protected readonly competitorNote = computed<string | null>(() => {
    const current = this.data();
    if (!current || current.competitorDataAvailable) {
      return null;
    }

    if (current.marketplace === 'wb') {
      return 'Для WB данные конкурентов недоступны — показаны только собственные цены.';
    }

    return 'Данных конкурентов за период нет — показаны только собственные цены.';
  });
  protected readonly chartLabels = computed(() =>
    (this.data()?.series ?? []).map((point) => shortDate(point.date)),
  );
  protected readonly chartDatasets = computed<LineChartDatasetInput[]>(() => {
    const current = this.data();
    const series = current?.series ?? [];
    if (!current || series.length === 0) {
      return [];
    }

    const datasets: LineChartDatasetInput[] = [
      {
        label: 'Средняя своя цена',
        data: series.map((point) => point.averageOwnPrice),
        color: '#2563eb',
      },
    ];
    if (current.competitorDataAvailable) {
      datasets.push({
        label: 'Средняя цена конкурентов',
        data: series.map((point) => point.averageCompetitorPrice),
        color: '#d97706',
      });
    }

    return datasets;
  });

  constructor() {
    toObservable(this.requestState)
      .pipe(
        switchMap(({ period, marketplace, category, sku }) => {
          this.data.set(null);
          this.error.set(null);
          this.exportError.set(null);
          this.productPager.reset();
          if (!isPeriodRangeValid(period)) {
            this.loading.set(false);
            return EMPTY;
          }

          this.loading.set(true);
          return this.api
            .getPrices({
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

  protected statusLabel(status: string): string {
    switch (status) {
      case 'cheaper':
        return 'Дешевле';
      case 'equal':
        return 'На уровне';
      case 'more_expensive':
        return 'Дороже';
      case 'no_data':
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

  protected exportReport(): void {
    const current = this.data();
    if (this.exporting() || !current || !this.periodValid()) {
      return;
    }

    this.exporting.set(true);
    this.exportError.set(null);
    this.reportsApi
      .create({
        type: 'prices',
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
