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
import type { MarketplaceValue, SuppliesResponse } from '../../core/api/api.models';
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
  selector: 'app-supplies-page',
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
  templateUrl: './supplies-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SuppliesPage {
  private readonly api = inject(DashboardsApi);
  private readonly reportsApi = inject(ReportsApi);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly period = signal<PeriodRange>(periodForPreset(30));
  protected readonly periodValid = computed(() => isPeriodRangeValid(this.period()));
  protected readonly marketplace = signal<'' | MarketplaceValue>('');
  protected readonly warehouse = signal('');
  protected readonly data = signal<SuppliesResponse | null>(null);
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly exporting = signal(false);
  protected readonly exportError = signal<string | null>(null);

  private readonly reloadTick = signal(0);

  protected readonly marketplaceLabel = marketplaceLabel;
  protected readonly supplyPager = createTablePager();
  protected readonly visibleSupplies = computed(() =>
    this.supplyPager.slice(this.data()?.supplies ?? []),
  );

  private readonly requestState = computed(() => ({
    period: this.period(),
    marketplace: this.marketplace(),
    warehouse: this.warehouse(),
    tick: this.reloadTick(),
  }));

  protected readonly warehouses = computed(() =>
    uniqueOptions(this.data()?.warehouses ?? [], this.warehouse()),
  );
  protected readonly isEmpty = computed(() => {
    const current = this.data();
    if (!current) {
      return false;
    }

    return current.current.supplyCount === 0 && current.supplies.length === 0;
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
        label: 'План, ед.',
        data: series.map((point) => point.plannedUnits),
        color: '#2563eb',
        format: 'count',
      },
      {
        label: 'Принято, ед.',
        data: series.map((point) => point.acceptedUnits),
        color: '#047857',
        format: 'count',
      },
      {
        label: 'Отклонено, ед.',
        data: series.map((point) => point.rejectedUnits),
        color: '#dc2626',
        format: 'count',
      },
    ];
  });

  constructor() {
    toObservable(this.requestState)
      .pipe(
        switchMap(({ period, marketplace, warehouse }) => {
          this.data.set(null);
          this.error.set(null);
          this.exportError.set(null);
          this.supplyPager.reset();
          if (!isPeriodRangeValid(period)) {
            this.loading.set(false);
            return EMPTY;
          }

          this.loading.set(true);
          return this.api
            .getSupplies({
              from: period.from,
              to: period.to,
              marketplace: marketplace || undefined,
              warehouse: warehouse || undefined,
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

  protected onTimeLabel(value: boolean | null): string {
    if (value === null) {
      return '—';
    }

    return value ? 'Да' : 'Нет';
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
        type: 'supplies',
        marketplace: reportMarketplace(current.marketplace),
        dateFrom: current.from,
        dateTo: current.to,
        warehouse: current.warehouse,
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
