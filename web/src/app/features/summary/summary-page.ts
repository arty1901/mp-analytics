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
import { ActivatedRoute, type ParamMap, Router, RouterLink } from '@angular/router';
import { EMPTY, catchError, map, of, switchMap } from 'rxjs';
import type { DailyMetrics, MarketplaceValue, SummaryResponse } from '../../core/api/api.models';
import { ReportsApi } from '../../core/api/reports-api.service';
import { SummaryApi } from '../../core/api/summary-api.service';
import { problemTitle } from '../../core/http/problem-details';
import { AskAiButton } from '../../shared/ask-ai-button/ask-ai-button';
import { BarChart } from '../../shared/chart/bar-chart';
import type { LineChartDatasetInput } from '../../shared/chart/chart-factory';
import { LineChart } from '../../shared/chart/line-chart';
import { Sparkline } from '../../shared/chart/sparkline';
import { CountPipe } from '../../shared/format/count.pipe';
import { MskDatePipe, MskDateTimePipe } from '../../shared/format/msk-date.pipe';
import { MoneyPipe } from '../../shared/format/money.pipe';
import { PercentPipe, SignedPercentPipe } from '../../shared/format/percent.pipe';
import { isPeriodRangeValid, periodForPreset, type PeriodRange } from '../../shared/format/period';
import { PeriodSelector } from '../../shared/period-selector/period-selector';
import { SaveViewButton } from '../../shared/saved-views/save-view-button';
import { ScrollHintDirective } from '../../shared/scroll-hint/scroll-hint.directive';
import { createTablePager, ShowMore } from '../../shared/show-more/show-more';
import {
  buildKpiCards,
  detectImportantChanges,
  type ImportantChange,
  type KpiCardModel,
} from './overview-insights';

const SERIES_COLORS = {
  gmvOrdered: '#2563eb',
  gmvBought: '#047857',
  grossProfit: '#b45309',
};

@Component({
  selector: 'app-summary-page',
  imports: [
    AskAiButton,
    BarChart,
    CountPipe,
    LineChart,
    MatButtonModule,
    MatButtonToggleModule,
    MatCardModule,
    MatProgressSpinnerModule,
    MskDatePipe,
    MskDateTimePipe,
    MoneyPipe,
    PercentPipe,
    PeriodSelector,
    RouterLink,
    SaveViewButton,
    ScrollHintDirective,
    ShowMore,
    SignedPercentPipe,
    Sparkline,
  ],
  templateUrl: './summary-page.html',
  styleUrl: './summary-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SummaryPage {
  private readonly summaryApi = inject(SummaryApi);
  private readonly reportsApi = inject(ReportsApi);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly destroyRef = inject(DestroyRef);
  private readonly initialQuery = parseOverviewQuery(this.route.snapshot.queryParamMap);

  protected readonly period = signal<PeriodRange>(this.initialQuery.period ?? periodForPreset(30));
  protected readonly periodValid = computed(() => isPeriodRangeValid(this.period()));
  protected readonly marketplace = signal<'' | MarketplaceValue>(
    this.initialQuery.marketplace ?? '',
  );
  protected readonly summary = signal<SummaryResponse | null>(null);
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly exporting = signal(false);
  protected readonly exportError = signal<string | null>(null);
  protected readonly summaryLoadedAt = signal<string | null>(null);
  protected readonly skeletonCards = [1, 2, 3, 4, 5, 6];

  private readonly reloadTick = signal(0);
  private readonly requestState = computed(() => ({
    period: this.period(),
    marketplace: this.marketplace(),
    tick: this.reloadTick(),
  }));

  protected readonly kpiCards = computed<KpiCardModel[]>(() => {
    const data = this.summary();
    return data ? buildKpiCards(data) : [];
  });
  protected readonly importantChanges = computed<ImportantChange[]>(() => {
    const data = this.summary();
    return data ? detectImportantChanges(data) : [];
  });
  protected readonly savedViewParams = computed<Record<string, string>>(() => {
    const params: Record<string, string> = {
      from: this.period().from,
      to: this.period().to,
    };
    const marketplace = this.marketplace();
    if (marketplace) {
      params['marketplace'] = marketplace;
    }
    return params;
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
  private readonly categoryRows = computed(() =>
    [...(this.summary()?.byCategory ?? [])]
      .sort((left, right) => right.metrics.gmvBought - left.metrics.gmvBought)
      .slice(0, 8),
  );
  protected readonly categoryChartLabels = computed(() =>
    this.categoryRows().map((row) => row.category),
  );
  protected readonly categoryChartDatasets = computed<LineChartDatasetInput[]>(() =>
    this.categoryRows().length === 0
      ? []
      : [
          {
            label: 'GMV выкупленный',
            data: this.categoryRows().map((row) => row.metrics.gmvBought),
            color: SERIES_COLORS.gmvBought,
          },
          {
            label: 'Валовая прибыль',
            data: this.categoryRows().map((row) => row.metrics.grossProfit),
            color: SERIES_COLORS.grossProfit,
          },
        ],
  );
  protected readonly marketplaceCards = computed(() => {
    const rows = this.summary()?.byMarketplace ?? [];
    const total = rows.reduce((sum, row) => sum + row.metrics.gmvBought, 0);
    return rows.map((row) => ({
      marketplace: row.marketplace,
      metrics: row.metrics,
      sharePercent: total > 0 ? (row.metrics.gmvBought / total) * 100 : null,
    }));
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
    this.route.queryParamMap.pipe(takeUntilDestroyed(this.destroyRef)).subscribe((params) => {
      const query = parseOverviewQuery(params);
      this.period.set(query.period ?? periodForPreset(30));
      this.marketplace.set(query.marketplace ?? '');
      this.exportError.set(null);
    });

    toObservable(this.requestState)
      .pipe(
        switchMap(({ period, marketplace }) => {
          this.error.set(null);
          if (!isPeriodRangeValid(period)) {
            this.loading.set(false);
            return EMPTY;
          }

          this.summary.set(null);
          this.summaryLoadedAt.set(null);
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
          this.summaryLoadedAt.set(new Date().toISOString());
          this.error.set(null);
          this.exportError.set(null);
        } else {
          this.summary.set(null);
          this.summaryLoadedAt.set(null);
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
    this.setMarketplace(event.value as '' | MarketplaceValue);
  }

  protected clearMarketplace(): void {
    this.setMarketplace('');
  }

  protected resetPeriod(): void {
    const next = periodForPreset(30);
    if (this.period().from === next.from && this.period().to === next.to) {
      return;
    }
    this.onPeriodChange(next);
  }

  protected resetFilters(): void {
    this.resetPeriod();
    this.clearMarketplace();
  }

  protected sparklineTone(card: KpiCardModel): 'accent' | 'positive' | 'negative' {
    if (card.tone === 'positive') {
      return 'positive';
    }
    if (card.tone === 'negative') {
      return 'negative';
    }
    return 'accent';
  }

  protected severityLabel(severity: ImportantChange['severity']): string {
    switch (severity) {
      case 'critical':
        return 'Критично';
      case 'warning':
        return 'Предупреждение';
      default:
        return 'Инфо';
    }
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

  private setMarketplace(value: '' | MarketplaceValue): void {
    if (this.marketplace() === value) {
      return;
    }
    this.marketplace.set(value);
    this.summary.set(null);
    this.error.set(null);
    this.exportError.set(null);
  }
}

function parseOverviewQuery(params: ParamMap): {
  period: PeriodRange | null;
  marketplace: '' | MarketplaceValue | null;
} {
  const from = params.get('from')?.trim() ?? '';
  const to = params.get('to')?.trim() ?? '';
  let period: PeriodRange | null = null;
  if (from && to && isPeriodRangeValid({ from, to })) {
    const preset =
      ([7, 30, 90] as const).find((candidate) => {
        const range = periodForPreset(candidate);
        return range.from === from && range.to === to;
      }) ?? null;
    period = { from, to, preset };
  }
  const marketplaceParam = params.get('marketplace');
  const marketplace =
    marketplaceParam === 'wb' || marketplaceParam === 'ozon' ? marketplaceParam : null;
  return { period, marketplace };
}

function shortDate(date: string): string {
  return `${date.slice(8, 10)}.${date.slice(5, 7)}`;
}
