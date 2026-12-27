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
import { catchError, filter, map, of, switchMap, tap } from 'rxjs';
import type { DailyMetrics, MarketplaceValue, SummaryResponse } from '../../core/api/api.models';
import { ReportsApi } from '../../core/api/reports-api.service';
import { SummaryApi } from '../../core/api/summary-api.service';
import { problemTitle } from '../../core/http/problem-details';
import type { LineChartDatasetInput } from '../../shared/chart/chart-factory';
import { LineChart } from '../../shared/chart/line-chart';
import { MskDatePipe } from '../../shared/format/msk-date.pipe';
import { MoneyPipe } from '../../shared/format/money.pipe';
import { PercentPipe, SignedPercentPipe } from '../../shared/format/percent.pipe';
import { percentChange } from '../../shared/format/percent-change';
import { isPeriodRangeValid, periodForPreset, type PeriodRange } from '../../shared/format/period';
import { PeriodSelector } from '../../shared/period-selector/period-selector';

const SERIES_COLORS = {
  gmvOrdered: '#2f7cf6',
  gmvBought: '#1b9e77',
  grossProfit: '#e58e26',
};

const TOP_SKU_LIMIT = 20;

@Component({
  selector: 'app-summary-page',
  imports: [
    LineChart,
    MatButtonModule,
    MatButtonToggleModule,
    MatCardModule,
    MatProgressSpinnerModule,
    MskDatePipe,
    MoneyPipe,
    PercentPipe,
    PeriodSelector,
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
  protected readonly topSkus = computed(() =>
    (this.summary()?.bySku ?? []).slice(0, TOP_SKU_LIMIT),
  );

  constructor() {
    toObservable(this.requestState)
      .pipe(
        filter(({ period }) => isPeriodRangeValid(period)),
        tap(() => {
          this.loading.set(true);
          this.error.set(null);
        }),
        switchMap(({ period, marketplace }) =>
          this.summaryApi
            .getSummary({
              from: period.from,
              to: period.to,
              marketplace: marketplace || undefined,
            })
            .pipe(
              map((result) => ({ result, failed: false as const })),
              catchError((failure: unknown) => {
                this.loading.set(false);
                this.error.set(problemTitle(failure));
                return of({ result: null, failed: true as const });
              }),
            ),
        ),
        takeUntilDestroyed(),
      )
      .subscribe(({ result }) => {
        if (result) {
          this.summary.set(result);
          this.loading.set(false);
        }
      });
  }

  protected onMarketplaceChange(event: MatButtonToggleChange): void {
    this.marketplace.set(event.value as '' | MarketplaceValue);
  }

  protected reload(): void {
    this.reloadTick.update((value) => value + 1);
  }

  protected exportReport(): void {
    const period = this.period();
    if (this.exporting() || !isPeriodRangeValid(period)) {
      return;
    }

    this.exporting.set(true);
    this.exportError.set(null);
    this.reportsApi
      .create({
        type: 'summary',
        marketplace: this.marketplace() || null,
        dateFrom: period.from,
        dateTo: period.to,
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
