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
import type { AdCampaignOption, AdsResponse, MarketplaceValue } from '../../core/api/api.models';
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
import { PercentPipe, SignedPercentPipe } from '../../shared/format/percent.pipe';
import { percentChange } from '../../shared/format/percent-change';
import { isPeriodRangeValid, periodForPreset, type PeriodRange } from '../../shared/format/period';
import { PeriodSelector } from '../../shared/period-selector/period-selector';
import { ScrollHintDirective } from '../../shared/scroll-hint/scroll-hint.directive';
import { createTablePager, ShowMore } from '../../shared/show-more/show-more';
import { marketplaceLabel, reportMarketplace, shortDate, uniqueOptions } from './dashboard-helpers';

type FilterChipKey = 'marketplace' | 'category' | 'sku' | 'campaign';

interface FilterChip {
  key: FilterChipKey;
  label: string;
}

@Component({
  selector: 'app-ads-page',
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
    RouterLink,
    ScrollHintDirective,
    ShowMore,
    SignedPercentPipe,
  ],
  templateUrl: './ads-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AdsPage {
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
  protected readonly campaign = signal('');
  protected readonly data = signal<AdsResponse | null>(null);
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly exporting = signal(false);
  protected readonly exportError = signal<string | null>(null);

  private readonly reloadTick = signal(0);

  protected readonly marketplaceLabel = marketplaceLabel;
  protected readonly campaignPager = createTablePager();
  protected readonly skuPager = createTablePager();
  protected readonly visibleCampaigns = computed(() =>
    this.campaignPager.slice(this.data()?.byCampaign ?? []),
  );
  protected readonly visibleSkus = computed(() => this.skuPager.slice(this.data()?.bySku ?? []));

  private readonly requestState = computed(() => ({
    period: this.period(),
    marketplace: this.marketplace(),
    category: this.category(),
    sku: this.sku(),
    campaign: this.campaign(),
    tick: this.reloadTick(),
  }));

  protected readonly categories = computed(() =>
    uniqueOptions(this.data()?.categories ?? [], this.category()),
  );
  protected readonly campaignOptions = computed<AdCampaignOption[]>(() => {
    const options = [...(this.data()?.campaigns ?? [])];
    const current = this.campaign();
    if (current && !options.some((option) => option.campaignId === current)) {
      options.unshift({
        marketplace: this.marketplace() || 'wb',
        campaignId: current,
        campaignName: null,
      });
    }

    return options;
  });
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

    if (this.campaign()) {
      chips.push({ key: 'campaign', label: `Кампания: ${this.campaignName(this.campaign())}` });
    }

    return chips;
  });
  protected readonly spendChange = computed(() => {
    const current = this.data();
    return current ? percentChange(current.current.spend, current.previous.spend) : null;
  });
  protected readonly revenueChange = computed(() => {
    const current = this.data();
    return current
      ? percentChange(current.current.attributedRevenue, current.previous.attributedRevenue)
      : null;
  });
  protected readonly ordersChange = computed(() => {
    const current = this.data();
    return current ? percentChange(current.current.orders, current.previous.orders) : null;
  });
  protected readonly isEmpty = computed(() => {
    const current = this.data();
    if (!current) {
      return false;
    }

    return (
      current.current.impressions === 0 &&
      current.current.clicks === 0 &&
      current.current.spend === 0 &&
      current.current.attributedRevenue === 0 &&
      current.current.orders === 0 &&
      current.byCampaign.length === 0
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
        label: 'Расходы',
        data: series.map((point) => point.spend),
        color: '#2563eb',
      },
      {
        label: 'Атрибутированная выручка',
        data: series.map((point) => point.attributedRevenue),
        color: '#047857',
      },
    ];
  });

  constructor() {
    toObservable(this.requestState)
      .pipe(
        switchMap(({ period, marketplace, category, sku, campaign }) => {
          this.data.set(null);
          this.error.set(null);
          this.exportError.set(null);
          this.campaignPager.reset();
          this.skuPager.reset();
          if (!isPeriodRangeValid(period)) {
            this.loading.set(false);
            return EMPTY;
          }

          this.loading.set(true);
          return this.api
            .getAds({
              from: period.from,
              to: period.to,
              marketplace: marketplace || undefined,
              category: category || undefined,
              sku: sku || undefined,
              campaign: campaign || undefined,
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

  protected onCampaignChange(event: Event): void {
    this.campaign.set((event.target as HTMLSelectElement).value);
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
    } else if (key === 'sku') {
      this.sku.set('');
      this.skuDraft.set('');
    } else {
      this.campaign.set('');
    }

    this.clearDisplayedData();
  }

  protected resetFilters(): void {
    this.marketplace.set('');
    this.category.set('');
    this.sku.set('');
    this.skuDraft.set('');
    this.campaign.set('');
    this.clearDisplayedData();
  }

  protected drillCampaign(campaignId: string): void {
    if (!campaignId) {
      return;
    }

    this.campaign.set(campaignId);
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

  protected campaignName(campaignId: string): string {
    const option = this.data()?.campaigns.find((item) => item.campaignId === campaignId);
    return option?.campaignName ?? campaignId;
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
        type: 'ads',
        marketplace: reportMarketplace(current.marketplace),
        dateFrom: current.from,
        dateTo: current.to,
        category: current.category,
        sku: current.sku,
        campaign: current.campaign,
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
