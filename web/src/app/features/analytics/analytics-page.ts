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
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { EMPTY, catchError, map, of, switchMap } from 'rxjs';
import type { MarketplaceValue, SummaryResponse } from '../../core/api/api.models';
import { ReportsApi } from '../../core/api/reports-api.service';
import { SummaryApi } from '../../core/api/summary-api.service';
import { problemTitle } from '../../core/http/problem-details';
import { BarChart } from '../../shared/chart/bar-chart';
import type { LineChartDatasetInput } from '../../shared/chart/chart-factory';
import { LineChart } from '../../shared/chart/line-chart';
import { CountPipe } from '../../shared/format/count.pipe';
import { MskDatePipe } from '../../shared/format/msk-date.pipe';
import { MoneyPipe } from '../../shared/format/money.pipe';
import { PercentPipe, SignedPercentPipe } from '../../shared/format/percent.pipe';
import { percentChange } from '../../shared/format/percent-change';
import { isPeriodRangeValid, periodForPreset, type PeriodRange } from '../../shared/format/period';
import { DetailDrawer } from '../../shared/layout/detail-drawer';
import { PeriodSelector } from '../../shared/period-selector/period-selector';
import { SaveViewButton } from '../../shared/saved-views/save-view-button';
import { ScrollHintDirective } from '../../shared/scroll-hint/scroll-hint.directive';
import {
  ANALYTICS_CHART_TYPES,
  ANALYTICS_GROUPS,
  ANALYTICS_METRICS,
  availableChartTypes,
  buildBreakdown,
  buildComparison,
  chartDefinition,
  defaultChartType,
  groupDefinition,
  isTimeGrouping,
  metricDefinition,
  metricValue,
  parseAnalyticsQuery,
  previousPeriod,
  toAnalyticsQuery,
  type AnalyticsBreakdownRow,
  type AnalyticsChartType,
  type AnalyticsComparisonRow,
  type AnalyticsGroupBy,
  type AnalyticsMetricKey,
  type AnalyticsQueryState,
  type AnalyticsSeriesPoint,
} from './analytics-model';

const SERIES_COLORS = ['#2563eb', '#047857'] as const;
const COMPARE_COLOR = '#64748b';

@Component({
  selector: 'app-analytics-page',
  imports: [
    BarChart,
    CountPipe,
    DetailDrawer,
    LineChart,
    MatButtonModule,
    MatCardModule,
    MatProgressSpinnerModule,
    MoneyPipe,
    MskDatePipe,
    PercentPipe,
    PeriodSelector,
    RouterLink,
    SaveViewButton,
    ScrollHintDirective,
    SignedPercentPipe,
  ],
  templateUrl: './analytics-page.html',
  styleUrl: './analytics-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AnalyticsPage {
  private readonly summaryApi = inject(SummaryApi);
  private readonly reportsApi = inject(ReportsApi);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly destroyRef = inject(DestroyRef);
  private readonly initialQuery = parseAnalyticsQuery(this.route.snapshot.queryParamMap);

  protected readonly period = signal<PeriodRange>(this.initialQuery.period);
  protected readonly periodValid = computed(() => isPeriodRangeValid(this.period()));
  protected readonly marketplace = signal<'' | MarketplaceValue>(this.initialQuery.marketplace);
  protected readonly metric = signal<AnalyticsMetricKey>(this.initialQuery.metric);
  protected readonly secondaryMetric = signal<'' | AnalyticsMetricKey>(
    this.initialQuery.secondaryMetric,
  );
  protected readonly groupBy = signal<AnalyticsGroupBy>(this.initialQuery.groupBy);
  protected readonly chartType = signal<AnalyticsChartType>(this.initialQuery.chartType);
  protected readonly compare = signal<boolean>(this.initialQuery.compare);

  protected readonly summary = signal<SummaryResponse | null>(null);
  protected readonly previousSummary = signal<SummaryResponse | null>(null);
  protected readonly loading = signal(false);
  protected readonly previousLoading = signal(false);
  protected readonly previousError = signal<string | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly exporting = signal(false);
  protected readonly exportError = signal<string | null>(null);
  protected readonly configOpen = signal(false);
  protected readonly breakdownSort = signal<'desc' | 'asc'>('desc');
  protected readonly selectedRow = signal<AnalyticsBreakdownRow | null>(null);
  protected readonly drawerOpen = signal(false);

  protected readonly metrics = ANALYTICS_METRICS;
  protected readonly groups = ANALYTICS_GROUPS;
  protected readonly chartTypes = ANALYTICS_CHART_TYPES;

  private readonly reloadTick = signal(0);
  private readonly requestState = computed(() => ({
    period: this.period(),
    marketplace: this.marketplace(),
    tick: this.reloadTick(),
  }));
  private readonly previousRequestState = computed(() => ({
    period: this.period(),
    marketplace: this.marketplace(),
    compare: this.compare(),
    tick: this.reloadTick(),
  }));
  private readonly currentState = computed<AnalyticsQueryState>(() => ({
    period: this.period(),
    marketplace: this.marketplace(),
    metric: this.metric(),
    secondaryMetric: this.secondaryMetric(),
    groupBy: this.groupBy(),
    chartType: this.chartType(),
    compare: this.compare(),
  }));

  protected readonly metricOption = computed(() => metricDefinition(this.metric()));
  protected readonly metricFormat = computed(() => this.metricOption().format);
  protected readonly secondaryMetricOption = computed(() => {
    const key = this.secondaryMetric();
    return key ? metricDefinition(key) : null;
  });
  protected readonly groupLabel = computed(() => groupDefinition(this.groupBy()).label);
  protected readonly availableChartTypes = computed(() => availableChartTypes(this.groupBy()));
  protected readonly isBarChart = computed(() =>
    (['bar', 'horizontalBar', 'stackedBar'] as const).includes(
      this.chartType() as 'bar' | 'horizontalBar' | 'stackedBar',
    ),
  );
  protected readonly isHorizontal = computed(() => this.chartType() === 'horizontalBar');
  protected readonly isStacked = computed(() => this.chartType() === 'stackedBar');

  protected readonly primaryValue = computed<number | null>(() => {
    const data = this.summary();
    return data ? metricValue(data.current, this.metric()) : null;
  });
  protected readonly previousValue = computed<number | null>(() => {
    const data = this.summary();
    return data ? metricValue(data.previous, this.metric()) : null;
  });
  protected readonly deltaPercent = computed(() => {
    const current = this.primaryValue();
    const previous = this.previousValue();
    return current !== null && previous !== null ? percentChange(current, previous) : null;
  });
  protected readonly deltaAbs = computed(() => {
    const current = this.primaryValue();
    const previous = this.previousValue();
    return current !== null && previous !== null ? current - previous : null;
  });

  protected readonly breakdown = computed<AnalyticsBreakdownRow[]>(() => {
    const data = this.summary();
    if (!data) {
      return [];
    }
    return buildBreakdown(data, this.metric(), this.groupBy());
  });
  protected readonly sortedBreakdown = computed<AnalyticsBreakdownRow[]>(() => {
    const rows = [...this.breakdown()];
    const direction = this.breakdownSort();
    return rows.sort((left, right) => {
      if (left.value === null && right.value === null) {
        return 0;
      }
      if (left.value === null) {
        return 1;
      }
      if (right.value === null) {
        return -1;
      }
      if (left.value === right.value) {
        return 0;
      }
      return direction === 'desc' ? right.value - left.value : left.value - right.value;
    });
  });
  protected readonly comparisonRows = computed<AnalyticsComparisonRow[]>(() => {
    if (!this.compare()) {
      return [];
    }
    const previous = this.previousSummary();
    if (!previous || this.breakdown().length === 0) {
      return [];
    }
    const previousPoints: AnalyticsSeriesPoint[] = buildBreakdown(
      previous,
      this.metric(),
      this.groupBy(),
    );
    return buildComparison(
      this.breakdown(),
      previousPoints,
      isTimeGrouping(this.groupBy()) ? 'index' : 'key',
    );
  });
  private readonly comparisonByKey = computed(
    () => new Map(this.comparisonRows().map((row) => [row.key, row])),
  );

  protected readonly chartLabels = computed(() => this.breakdown().map((point) => point.label));
  protected readonly chartDatasets = computed<LineChartDatasetInput[]>(() => {
    const data = this.summary();
    const points = this.breakdown();
    const option = this.metricOption();
    if (!data || points.length === 0) {
      return [];
    }

    const datasets: LineChartDatasetInput[] = [
      {
        label: option.shortLabel,
        data: points.map((point) => point.value),
        color: SERIES_COLORS[0],
        format: option.format,
        fill: this.chartType() === 'area',
      },
    ];
    const secondary = this.secondaryMetric();
    if (secondary) {
      const secondaryOption = metricDefinition(secondary);
      const secondaryValues = new Map(
        buildBreakdown(data, secondary, this.groupBy()).map((point) => [point.key, point.value]),
      );
      datasets.push({
        label: secondaryOption.shortLabel,
        data: points.map((point) => secondaryValues.get(point.key) ?? null),
        color: SERIES_COLORS[1],
        format: secondaryOption.format,
      });
    }
    const comparisons = this.comparisonRows();
    if (comparisons.some((row) => row.previous !== null)) {
      datasets.push({
        label: `Прошлый период: ${option.shortLabel}`,
        data: comparisons.map((row) => row.previous),
        color: COMPARE_COLOR,
        format: option.format,
        borderDash: [4, 4],
        fill: false,
      });
    }
    return datasets;
  });
  protected readonly chartAriaLabel = computed(
    () => `График: ${this.metricOption().shortLabel} — ${this.groupLabel()}`,
  );

  protected readonly noResults = computed(() => {
    const data = this.summary();
    if (!data) {
      return false;
    }
    if (this.breakdown().length === 0) {
      return true;
    }
    const current = data.current;
    return (
      current.gmvOrdered === 0 &&
      current.gmvBought === 0 &&
      current.orders === 0 &&
      current.buyouts === 0 &&
      this.breakdown().every((row) => row.value === null || row.value === 0)
    );
  });
  protected readonly cogsPartial = computed(() => {
    const current = this.summary()?.current;
    return Boolean(current && (!current.cogsComplete || current.unitsWithoutCost > 0));
  });
  protected readonly unavailableMetrics = computed(() => this.summary()?.notAvailable ?? []);

  protected readonly savedViewParams = computed(() => toAnalyticsQuery(this.currentState()));
  protected readonly activeMetricIds = computed(() => {
    const ids = [this.metric() as string];
    const secondary = this.secondaryMetric();
    if (secondary) {
      ids.push(secondary);
    }
    return ids;
  });

  protected readonly drawerSubtitle = computed(
    () => `${this.metricOption().shortLabel} · ${this.groupLabel()}`,
  );
  protected readonly selectedComparison = computed<AnalyticsComparisonRow | null>(() => {
    const selected = this.selectedRow();
    return selected ? (this.comparisonByKey().get(selected.key) ?? null) : null;
  });
  protected readonly selectedSharePercent = computed<number | null>(() => {
    const selected = this.selectedRow();
    if (!selected || selected.value === null || this.metricFormat() === 'percent') {
      return null;
    }
    const total = this.breakdown().reduce((sum, row) => sum + (row.value ?? 0), 0);
    return total > 0 ? (selected.value / total) * 100 : null;
  });
  protected readonly explorerLinkParams = computed<Record<string, string>>(() => {
    const params: Record<string, string> = {
      dataset: 'sku',
      from: this.period().from,
      to: this.period().to,
      metric: this.metric(),
    };
    const marketplace = this.marketplace();
    if (marketplace) {
      params['marketplace'] = marketplace;
    }
    const selected = this.selectedRow();
    if (selected) {
      params['search'] = selected.label;
    }
    return params;
  });

  constructor() {
    this.route.queryParamMap.pipe(takeUntilDestroyed(this.destroyRef)).subscribe((params) => {
      const query = parseAnalyticsQuery(params);
      this.period.set(query.period);
      this.marketplace.set(query.marketplace);
      this.metric.set(query.metric);
      this.secondaryMetric.set(query.secondaryMetric);
      this.groupBy.set(query.groupBy);
      this.chartType.set(query.chartType);
      this.compare.set(query.compare);
      this.breakdownSort.set('desc');
      this.closeDrawer();
    });

    toObservable(this.requestState)
      .pipe(
        switchMap(({ period, marketplace }) => {
          this.error.set(null);
          this.exportError.set(null);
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
          this.summary.set(result);
          this.error.set(null);
          this.exportError.set(null);
        } else {
          this.summary.set(null);
          this.error.set(error);
        }
      });

    toObservable(this.previousRequestState)
      .pipe(
        switchMap(({ period, marketplace, compare }) => {
          this.previousError.set(null);
          if (!compare || !isPeriodRangeValid(period)) {
            this.previousLoading.set(false);
            this.previousSummary.set(null);
            return EMPTY;
          }
          const range = previousPeriod(period);
          this.previousSummary.set(null);
          this.previousLoading.set(true);
          return this.summaryApi
            .getSummary({
              from: range.from,
              to: range.to,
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
        this.previousLoading.set(false);
        if (result) {
          this.previousSummary.set(result);
          this.previousError.set(null);
        } else {
          this.previousSummary.set(null);
          this.previousError.set(error);
        }
      });
  }

  protected onPeriodChange(period: PeriodRange): void {
    this.period.set(period);
  }

  protected onMarketplaceChange(event: Event): void {
    const value = (event.target as HTMLSelectElement).value;
    this.marketplace.set(value === 'wb' || value === 'ozon' ? value : '');
  }

  protected onMetricChange(event: Event): void {
    const value = (event.target as HTMLSelectElement).value as AnalyticsMetricKey;
    if (!this.metrics.some((option) => option.key === value)) {
      return;
    }
    this.metric.set(value);
    if (this.secondaryMetric() === value) {
      this.secondaryMetric.set('');
    }
    this.breakdownSort.set('desc');
  }

  protected onSecondaryChange(event: Event): void {
    const value = (event.target as HTMLSelectElement).value as AnalyticsMetricKey | '';
    if (value === '') {
      this.secondaryMetric.set('');
      return;
    }
    if (!this.metrics.some((option) => option.key === value) || value === this.metric()) {
      return;
    }
    this.secondaryMetric.set(value);
  }

  protected onGroupByChange(event: Event): void {
    const value = (event.target as HTMLSelectElement).value as AnalyticsGroupBy;
    if (!this.groups.some((option) => option.key === value)) {
      return;
    }
    this.groupBy.set(value);
    this.breakdownSort.set('desc');
    if (!availableChartTypes(value).includes(this.chartType())) {
      this.chartType.set(defaultChartType(value));
    }
  }

  protected onChartTypeChange(event: Event): void {
    const value = (event.target as HTMLSelectElement).value as AnalyticsChartType;
    if (!this.availableChartTypes().includes(value)) {
      return;
    }
    this.chartType.set(value);
  }

  protected onCompareChange(event: Event): void {
    this.compare.set((event.target as HTMLInputElement).checked);
  }

  protected toggleConfig(): void {
    this.configOpen.update((open) => !open);
  }

  protected closeConfig(): void {
    this.configOpen.set(false);
  }

  protected toggleBreakdownSort(): void {
    this.breakdownSort.update((direction) => (direction === 'desc' ? 'asc' : 'desc'));
  }

  protected sortIndicator(): string {
    return this.breakdownSort() === 'desc' ? '↓' : '↑';
  }

  protected openDetail(row: AnalyticsBreakdownRow): void {
    this.selectedRow.set(row);
    this.drawerOpen.set(true);
  }

  protected closeDrawer(): void {
    this.drawerOpen.set(false);
  }

  protected comparisonFor(row: AnalyticsBreakdownRow): AnalyticsComparisonRow | null {
    return this.comparisonByKey().get(row.key) ?? null;
  }

  protected chartLabel(chartType: AnalyticsChartType): string {
    return chartDefinition(chartType).label;
  }

  protected groupColumnLabel(): string {
    switch (this.groupBy()) {
      case 'day':
      case 'week':
      case 'month':
        return 'Период';
      case 'category':
        return 'Категория';
      case 'marketplace':
        return 'Маркетплейс';
      case 'sku':
        return 'SKU';
    }
  }

  protected resetFilters(): void {
    this.period.set(periodForPreset(30));
    this.marketplace.set('');
  }

  protected reload(): void {
    this.reloadTick.update((value) => value + 1);
  }

  protected exportReport(): void {
    const data = this.summary();
    if (this.exporting() || !data || !this.periodValid()) {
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
}
