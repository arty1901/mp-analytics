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
import type { MarketplaceValue, ReviewsResponse } from '../../core/api/api.models';
import { DashboardsApi } from '../../core/api/dashboards-api.service';
import { ReportsApi } from '../../core/api/reports-api.service';
import { problemTitle } from '../../core/http/problem-details';
import { AskAiButton } from '../../shared/ask-ai-button/ask-ai-button';
import type { LineChartDatasetInput } from '../../shared/chart/chart-factory';
import { LineChart } from '../../shared/chart/line-chart';
import { DashboardFilters } from '../../shared/dashboard-filters/dashboard-filters';
import { CountPipe } from '../../shared/format/count.pipe';
import { DecimalPipe } from '../../shared/format/decimal.pipe';
import { MskDatePipe, MskDateTimePipe } from '../../shared/format/msk-date.pipe';
import { PercentPipe } from '../../shared/format/percent.pipe';
import { isPeriodRangeValid, periodForPreset, type PeriodRange } from '../../shared/format/period';
import { ScrollHintDirective } from '../../shared/scroll-hint/scroll-hint.directive';
import { createTablePager, ShowMore } from '../../shared/show-more/show-more';
import { marketplaceLabel, reportMarketplace, shortDate, uniqueOptions } from './dashboard-helpers';

@Component({
  selector: 'app-reviews-page',
  imports: [
    AskAiButton,
    CountPipe,
    DashboardFilters,
    DecimalPipe,
    LineChart,
    MatButtonModule,
    MatCardModule,
    MatProgressSpinnerModule,
    MskDatePipe,
    MskDateTimePipe,
    PercentPipe,
    RouterLink,
    ScrollHintDirective,
    ShowMore,
  ],
  templateUrl: './reviews-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ReviewsPage {
  private readonly api = inject(DashboardsApi);
  private readonly reportsApi = inject(ReportsApi);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly period = signal<PeriodRange>(periodForPreset(30));
  protected readonly periodValid = computed(() => isPeriodRangeValid(this.period()));
  protected readonly marketplace = signal<'' | MarketplaceValue>('');
  protected readonly category = signal('');
  protected readonly sku = signal('');
  protected readonly data = signal<ReviewsResponse | null>(null);
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly exporting = signal(false);
  protected readonly exportError = signal<string | null>(null);

  private readonly reloadTick = signal(0);

  protected readonly marketplaceLabel = marketplaceLabel;
  protected readonly themePager = createTablePager();
  protected readonly samplePager = createTablePager();
  protected readonly skuPager = createTablePager();
  protected readonly visibleThemes = computed(() =>
    this.themePager.slice(this.data()?.themes ?? []),
  );
  protected readonly visibleSamples = computed(() =>
    this.samplePager.slice(this.data()?.recentSamples ?? []),
  );
  protected readonly visibleBySku = computed(() => this.skuPager.slice(this.data()?.bySku ?? []));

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
      current.current.reviewCount === 0 &&
      current.current.questionCount === 0 &&
      current.recentSamples.length === 0 &&
      current.bySku.length === 0
    );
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
        label: 'Отзывы',
        data: series.map((point) => point.reviewCount),
        color: '#2563eb',
        format: 'count',
      },
      {
        label: 'Негативные',
        data: series.map((point) => point.negativeCount),
        color: '#dc2626',
        format: 'count',
        axis: 'right',
      },
      {
        label: 'Вопросы',
        data: series.map((point) => point.questionCount),
        color: '#d97706',
        format: 'count',
        axis: 'right',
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
          this.themePager.reset();
          this.samplePager.reset();
          this.skuPager.reset();
          if (!isPeriodRangeValid(period)) {
            this.loading.set(false);
            return EMPTY;
          }

          this.loading.set(true);
          return this.api
            .getReviews({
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

  protected kindLabel(kind: string): string {
    if (kind === 'positive') {
      return 'Позитивная';
    }

    if (kind === 'negative') {
      return 'Негативная';
    }

    return kind;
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
        type: 'reviews',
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
