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
import { Router, RouterLink } from '@angular/router';
import { EMPTY, catchError, map, of, switchMap } from 'rxjs';
import type { DailyMetrics, MarketplaceValue, SummaryResponse } from '../../core/api/api.models';
import { ReportsApi } from '../../core/api/reports-api.service';
import { SummaryApi } from '../../core/api/summary-api.service';
import { problemTitle } from '../../core/http/problem-details';
import { AskAiButton } from '../../shared/ask-ai-button/ask-ai-button';
import type { LineChartDatasetInput } from '../../shared/chart/chart-factory';
import { LineChart } from '../../shared/chart/line-chart';
import { CountPipe } from '../../shared/format/count.pipe';
import { MskDatePipe } from '../../shared/format/msk-date.pipe';
import { MoneyPipe } from '../../shared/format/money.pipe';
import { PercentPipe, SignedPercentPipe } from '../../shared/format/percent.pipe';
import { percentChange } from '../../shared/format/percent-change';
import { isPeriodRangeValid, periodForPreset, type PeriodRange } from '../../shared/format/period';
import { PeriodSelector } from '../../shared/period-selector/period-selector';
import { ScrollHintDirective } from '../../shared/scroll-hint/scroll-hint.directive';
import { createTablePager, ShowMore } from '../../shared/show-more/show-more';

const SERIES_COLORS = {
  gmvOrdered: '#2563eb',
  gmvBought: '#047857',
  grossProfit: '#b45309',
};

@Component({
  selector: 'app-summary-page',
  imports: [
    AskAiButton,
    CountPipe,
    LineChart,
    MatButtonModule,
    MatButtonToggleModule,
    MatCardModule,
    MatProgressSpinnerModule,
    MskDatePipe,
    MoneyPipe,
    PercentPipe,
    PeriodSelector,
    RouterLink,
    ScrollHintDirective,
    ShowMore,
    SignedPercentPipe,
  ],
  templateUrl: './summary-page.html',
  styleUrl: './summary-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SummaryPage {
  private readonly summaryApi = inject(SummaryApi);
  private readonly reportsApi = inject(ReportsApi);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly period = signal<PeriodRange>(periodForPreset(30));
  protected readonly periodValid = computed(() => isPeriodRangeValid(this.period()));
  protected readonly marketplace = signal<'' | MarketplaceValue>('');
  protected readonly summary = signal<SummaryResponse | null>(null);
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly exporting = signal(false);
  protected readonly exportError = signal<string | null>(null);

  private readonly reloadTick = signal(0);
  private readonly requestState = computed(() => ({
    period: this.period(),
    marketplace: this.marketplace(),
    tick: this.reloadTick(),
  }));

  protected readonly gmvBoughtChange = computed(() => {
    const data = this.summary();
    return data ? percentChange(data.current.gmvBought, data.previous.gmvBought) : null;
  });
  protected readonly grossProfitChange = computed(() => {
    const data = this.summary();
    return data ? percentChange(data.current.grossProfit, data.previous.grossProfit) : null;
  });
  protected readonly chartLabels = computed(() =>
    (this.summary()?.series ?? []).map((point) => shortDate(point.date)),
  );
  protected readonly chartDatasets = computed<LineChartDatasetInput[]>(() => {
    const series = this.summary()?.series ?? [];
    if (series.length === 0) {
      return [];
    }

    return [
      {
        label: 'GMV заказанный',
        data: series.map((point: DailyMetrics) => point.gmvOrdered),
        color: SERIES_COLORS.gmvOrdered,
      },
      {
        label: 'GMV выкупленный',
        data: series.map((point: DailyMetrics) => point.gmvBought),
        color: SERIES_COLORS.gmvBought,
      },
      {
        label: 'Валовая прибыль',
        data: series.map((point: DailyMetrics) => point.grossProfit),
        color: SERIES_COLORS.grossProfit,
      },
    ];
  });
  protected readonly skuPager = createTablePager();
  protected readonly allSkus = computed(() => this.summary()?.bySku ?? []);
  protected readonly topSkus = computed(() => this.skuPager.slice(this.allSkus()));
  protected readonly isEmpty = computed(() => {
    const data = this.summary();
    if (!data) {
      return false;
    }

    const current = data.current;
    const zeroTotals =
      current.gmvOrdered === 0 &&
      current.gmvBought === 0 &&
      current.orders === 0 &&
      current.buyouts === 0 &&
      current.cogs === 0;
    const noTables = data.bySku.length === 0 && data.byCategory.length === 0;
    const zeroSeries = data.series.every(
      (point) =>
        point.gmvOrdered === 0 &&
        point.gmvBought === 0 &&
        point.orders === 0 &&
        point.buyouts === 0 &&
        point.cogs === 0 &&
        point.grossProfit === 0,
    );
    return zeroTotals && noTables && zeroSeries;
  });

  constructor() {
    toObservable(this.requestState)
      .pipe(
        switchMap(({ period, marketplace }) => {
          this.error.set(null);
          if (!isPeriodRangeValid(period)) {
            this.loading.set(false);
            return EMPTY;
          }

          this.summary.set(null);
          this.loading.set(true);
          return this.summaryApi
            .getSummary({
              from: period.from,
              to: period.to,
              marketplace: marketplace || undefined,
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
          this.skuPager.reset();
          this.summary.set(result);
          this.error.set(null);
          this.exportError.set(null);
        } else {
          this.summary.set(null);
          this.error.set(error);
        }
      });
  }

  protected onPeriodChange(period: PeriodRange): void {
    this.period.set(period);
    if (isPeriodRangeValid(period)) {
      this.summary.set(null);
      this.error.set(null);
      this.exportError.set(null);
    }
  }

  protected onMarketplaceChange(event: MatButtonToggleChange): void {
    this.marketplace.set(event.value as '' | MarketplaceValue);
    this.summary.set(null);
    this.error.set(null);
    this.exportError.set(null);
  }

  protected reload(): void {
    this.reloadTick.update((value) => value + 1);
  }

  protected exportReport(): void {
    const data = this.summary();
    if (this.exporting() || !data || !isPeriodRangeValid(data)) {
      return;
    }

    const marketplace =
      data.marketplace === 'wb' || data.marketplace === 'ozon' ? data.marketplace : null;
    this.exporting.set(true);
    this.exportError.set(null);
    this.reportsApi
      .create({
        type: 'summary',
        marketplace,
        dateFrom: data.from,
        dateTo: data.to,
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

  protected marketplaceLabel(marketplace: string): string {
    if (marketplace === 'wb') {
      return 'WB';
    }

    if (marketplace === 'ozon') {
      return 'Ozon';
    }

    return marketplace;
  }
}

function shortDate(date: string): string {
  return `${date.slice(8, 10)}.${date.slice(5, 7)}`;
}
