import { Location } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  computed,
  effect,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatButtonToggleModule, type MatButtonToggleChange } from '@angular/material/button-toggle';
import { MatCardModule } from '@angular/material/card';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { ActivatedRoute, Router } from '@angular/router';
import type {
  AdCampaignOption,
  AdsResponse,
  MarketplaceValue,
  ReportJobResponse,
  ReportStatus,
  ReportType,
  StocksResponse,
} from '../../core/api/api.models';
import { DashboardsApi } from '../../core/api/dashboards-api.service';
import { ReportsApi } from '../../core/api/reports-api.service';
import { problemTitle } from '../../core/http/problem-details';
import { TelegramService } from '../../core/telegram/telegram.service';
import { AskAiButton } from '../../shared/ask-ai-button/ask-ai-button';
import { MskDatePipe, MskDateTimePipe } from '../../shared/format/msk-date.pipe';
import {
  periodForPreset,
  periodValidationError,
  type PeriodPreset,
  type PeriodRange,
} from '../../shared/format/period';
import { DetailDrawer } from '../../shared/layout/detail-drawer';
import { PeriodSelector } from '../../shared/period-selector/period-selector';
import { uniqueOptions } from '../dashboards/dashboard-helpers';

const POLL_INTERVAL_MS = 1500;

const STATUS_LABELS: Record<ReportStatus, string> = {
  queued: 'В очереди',
  running: 'Формируется',
  succeeded: 'Готов',
  failed: 'Ошибка',
  expired: 'Истёк',
};

const STATUS_OPTIONS: readonly { value: ReportStatus; label: string }[] = [
  { value: 'queued', label: 'В очереди' },
  { value: 'running', label: 'Формируется' },
  { value: 'succeeded', label: 'Готов' },
  { value: 'failed', label: 'Ошибка' },
  { value: 'expired', label: 'Истёк' },
];

const TYPE_OPTIONS: readonly { value: ReportType; label: string }[] = [
  { value: 'summary', label: 'Сводка' },
  { value: 'assortment', label: 'Ассортимент' },
  { value: 'stocks', label: 'Стоки и OOS' },
  { value: 'ads', label: 'Реклама' },
  { value: 'funnel', label: 'Воронка продаж' },
  { value: 'reviews', label: 'Отзывы и вопросы' },
  { value: 'search', label: 'Поиск и позиции' },
  { value: 'finance', label: 'Финансы' },
  { value: 'supplies', label: 'Поставки' },
  { value: 'prices', label: 'Цены и конкуренты' },
];

const TYPE_LABELS: Record<string, string> = {
  summary: 'Сводка',
  assortment: 'Ассортимент',
  stocks: 'Стоки и OOS',
  ads: 'Реклама',
  funnel: 'Воронка продаж',
  reviews: 'Отзывы и вопросы',
  search: 'Поиск и позиции',
  finance: 'Финансы',
  supplies: 'Поставки',
  prices: 'Цены и конкуренты',
};

const REPORT_TYPE_VALUES = new Set<string>(TYPE_OPTIONS.map((option) => option.value));

interface FilterOptions {
  categories: string[];
  skus: string[];
  warehouses: string[];
  campaigns: AdCampaignOption[];
}

const EMPTY_FILTER_OPTIONS: FilterOptions = {
  categories: [],
  skus: [],
  warehouses: [],
  campaigns: [],
};

type FilterKind = 'ads' | 'stocks';

@Component({
  selector: 'app-reports-page',
  imports: [
    AskAiButton,
    MatButtonModule,
    MatButtonToggleModule,
    MatCardModule,
    MatProgressSpinnerModule,
    DetailDrawer,
    MskDatePipe,
    MskDateTimePipe,
    PeriodSelector,
  ],
  templateUrl: './reports-page.html',
  styleUrl: './reports-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ReportsPage {
  private readonly api = inject(ReportsApi);
  private readonly dashboardsApi = inject(DashboardsApi);
  private readonly telegram = inject(TelegramService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly location = inject(Location);
  private readonly destroyRef = inject(DestroyRef);
  private pollTimer: ReturnType<typeof setTimeout> | null = null;
  private requestId = 0;
  private optionsRequestId = 0;
  private optionsKey: string | null = null;
  private destroyed = false;

  protected readonly period = signal<PeriodRange>(periodForPreset(30));
  protected readonly periodError = computed(() => periodValidationError(this.period()));
  protected readonly marketplace = signal<'' | MarketplaceValue>('');
  protected readonly reportType = signal<ReportType>('summary');
  protected readonly category = signal('');
  protected readonly sku = signal('');
  protected readonly warehouse = signal('');
  protected readonly campaign = signal('');
  protected readonly typeOptions = TYPE_OPTIONS;
  protected readonly statusOptions = STATUS_OPTIONS;
  protected readonly reports = signal<ReportJobResponse[]>([]);
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly creating = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected readonly downloading = signal<string | null>(null);
  protected readonly downloadError = signal<string | null>(null);
  protected readonly manualDownload = signal<{ url: string; fileName: string } | null>(null);
  protected readonly filterOptions = signal<FilterOptions>(EMPTY_FILTER_OPTIONS);
  protected readonly optionsError = signal<string | null>(null);
  protected readonly historySearch = signal('');
  protected readonly historyStatus = signal<'' | ReportStatus>('');
  protected readonly historyType = signal<'' | ReportType>('');
  protected readonly selectedReport = signal<ReportJobResponse | null>(null);
  protected readonly detailsOpen = signal(false);
  private readonly reportForm = viewChild<ElementRef<HTMLElement>>('reportForm');

  protected readonly filteredReports = computed<ReportJobResponse[]>(() => {
    const search = this.historySearch().trim().toLowerCase();
    const status = this.historyStatus();
    const type = this.historyType();
    return this.reports().filter((report) => {
      if (status && report.status !== status) {
        return false;
      }
      if (type && report.type !== type) {
        return false;
      }
      if (!search) {
        return true;
      }
      const haystack = [
        this.typeLabel(report.type),
        report.type,
        this.statusLabel(report.status),
        report.status,
        report.requestedBy ?? '',
        report.fileName ?? '',
        report.periodFrom,
        report.periodTo,
        report.marketplace ?? '',
        report.category ?? '',
        report.sku ?? '',
        report.warehouse ?? '',
        report.campaign ?? '',
      ]
        .join(' ')
        .toLowerCase();
      return haystack.includes(search);
    });
  });
  protected readonly hasActiveHistoryFilters = computed(
    () =>
      this.historySearch().trim() !== '' ||
      this.historyStatus() !== '' ||
      this.historyType() !== '',
  );
  protected readonly selectedDetailsTitle = computed(() => {
    const report = this.selectedReport();
    return report
      ? `${this.typeLabel(report.type)} · ${report.fileName ?? report.id}`
      : 'Детали отчёта';
  });
  protected readonly selectedDetailsSubtitle = computed(() => {
    const report = this.selectedReport();
    return report ? `Отчёт ${report.id}` : '';
  });
  protected readonly categoryOptions = computed(() =>
    uniqueOptions(this.filterOptions().categories, this.category()),
  );
  protected readonly skuOptions = computed(() =>
    uniqueOptions(this.filterOptions().skus, this.sku()),
  );
  protected readonly warehouseOptions = computed(() =>
    uniqueOptions(this.filterOptions().warehouses, this.warehouse()),
  );
  protected readonly campaignOptions = computed<AdCampaignOption[]>(() => {
    const options = [...this.filterOptions().campaigns];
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
  protected readonly askCategory = computed(() => {
    const type = this.reportType();
    return type === 'summary' || type === 'supplies' ? null : this.category().trim() || null;
  });
  protected readonly askSku = computed(() => {
    const type = this.reportType();
    return type === 'summary' || type === 'supplies' ? null : this.sku().trim() || null;
  });
  protected readonly askWarehouse = computed(() => {
    const type = this.reportType();
    return type === 'stocks' || type === 'supplies' ? this.warehouse().trim() || null : null;
  });
  protected readonly askCampaign = computed(() => {
    const type = this.reportType();
    return type === 'ads' ? this.campaign().trim() || null : null;
  });

  constructor() {
    this.hydrateFromQuery();
    this.load();
    if (this.reportType() !== 'summary') {
      this.ensureFilterOptions();
    }

    this.destroyRef.onDestroy(() => {
      this.destroyed = true;
      this.clearPollTimer();
    });

    let basePath = this.router.url.split('?')[0] || '/reports';
    if (basePath === '/') {
      basePath = '/reports';
    }

    effect(() => {
      const query = this.buildQueryString();
      if (!query) {
        return;
      }

      this.location.replaceState(basePath, query);
    });
  }

  protected load(): void {
    const requestId = ++this.requestId;
    this.clearPollTimer();
    this.loading.set(true);
    this.error.set(null);
    this.api
      .list()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (reports) => {
          if (requestId !== this.requestId) {
            return;
          }

          this.reports.set(reports);
          this.loading.set(false);
          this.schedulePollIfNeeded();
        },
        error: (failure: unknown) => {
          if (requestId !== this.requestId) {
            return;
          }

          this.loading.set(false);
          this.error.set(problemTitle(failure));
        },
      });
  }

  protected onPeriodChange(period: PeriodRange): void {
    this.period.set(period);
    this.ensureFilterOptions();
  }

  protected onMarketplaceChange(event: MatButtonToggleChange): void {
    this.marketplace.set(event.value as '' | MarketplaceValue);
    this.ensureFilterOptions();
  }

  protected onTypeChange(event: Event): void {
    this.reportType.set((event.target as HTMLSelectElement).value as ReportType);
    this.formError.set(null);
    this.ensureFilterOptions();
  }

  protected onCategoryChange(event: Event): void {
    this.category.set((event.target as HTMLSelectElement).value);
  }

  protected onSkuInput(event: Event): void {
    this.sku.set((event.target as HTMLInputElement).value);
  }

  protected onWarehouseChange(event: Event): void {
    this.warehouse.set((event.target as HTMLSelectElement).value);
  }

  protected onCampaignChange(event: Event): void {
    this.campaign.set((event.target as HTMLSelectElement).value);
  }

  protected onHistorySearchInput(event: Event): void {
    this.historySearch.set((event.target as HTMLInputElement).value);
  }

  protected onHistoryStatusChange(event: Event): void {
    const value = (event.target as HTMLSelectElement).value as '' | ReportStatus;
    this.historyStatus.set(STATUS_OPTIONS.some((option) => option.value === value) ? value : '');
  }

  protected onHistoryTypeChange(event: Event): void {
    const value = (event.target as HTMLSelectElement).value as '' | ReportType;
    this.historyType.set(REPORT_TYPE_VALUES.has(value) ? value : '');
  }

  protected resetHistoryFilters(): void {
    this.historySearch.set('');
    this.historyStatus.set('');
    this.historyType.set('');
  }

  protected duplicateReport(report: ReportJobResponse): void {
    if (REPORT_TYPE_VALUES.has(report.type)) {
      this.reportType.set(report.type as ReportType);
    }
    this.period.set({ from: report.periodFrom, to: report.periodTo, preset: null });
    this.marketplace.set(
      report.marketplace === 'wb' || report.marketplace === 'ozon' ? report.marketplace : '',
    );
    this.category.set(report.category ?? '');
    this.sku.set(report.sku ?? '');
    this.warehouse.set(report.warehouse ?? '');
    this.campaign.set(report.campaign ?? '');
    this.formError.set(null);
    this.ensureFilterOptions();
    queueMicrotask(() => {
      const form = this.reportForm()?.nativeElement;
      if (!form) {
        return;
      }
      form.scrollIntoView?.({ behavior: 'smooth', block: 'start' });
      const target =
        form.querySelector<HTMLElement>('.report-type-select') ??
        form.querySelector<HTMLElement>('select, input, button');
      target?.focus();
    });
  }

  protected openDetails(report: ReportJobResponse): void {
    this.selectedReport.set(report);
    this.detailsOpen.set(true);
  }

  protected closeDetails(): void {
    this.detailsOpen.set(false);
  }

  protected retryFilterOptions(): void {
    this.optionsKey = null;
    this.ensureFilterOptions();
  }

  protected createReport(): void {
    if (this.creating()) {
      return;
    }

    const period = this.period();
    const periodError = this.periodError();
    if (periodError) {
      this.formError.set(periodError);
      return;
    }

    const request = {
      type: this.reportType(),
      marketplace: this.marketplace() || null,
      dateFrom: period.from,
      dateTo: period.to,
    } as {
      type: ReportType;
      marketplace: MarketplaceValue | null;
      dateFrom: string;
      dateTo: string;
      category?: string;
      sku?: string;
      warehouse?: string;
      campaign?: string;
    };
    if (this.reportType() !== 'summary') {
      if (this.reportType() !== 'supplies') {
        const category = this.category().trim();
        const sku = this.sku().trim();
        if (category) {
          request.category = category;
        }

        if (sku) {
          request.sku = sku;
        }
      }

      if (this.reportType() === 'stocks' || this.reportType() === 'supplies') {
        const warehouse = this.warehouse().trim();
        if (warehouse) {
          request.warehouse = warehouse;
        }
      }

      if (this.reportType() === 'ads') {
        const campaign = this.campaign().trim();
        if (campaign) {
          request.campaign = campaign;
        }
      }
    }

    this.creating.set(true);
    this.formError.set(null);
    this.api
      .create(request)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.creating.set(false);
          this.load();
        },
        error: (failure: unknown) => {
          this.creating.set(false);
          this.formError.set(problemTitle(failure));
        },
      });
  }

  protected typeLabel(type: string): string {
    return TYPE_LABELS[type] ?? type;
  }

  protected reportFilters(report: ReportJobResponse): string | null {
    const parts: string[] = [];
    if (report.category) {
      parts.push(`Категория: ${report.category}`);
    }

    if (report.sku) {
      parts.push(`SKU: ${report.sku}`);
    }

    if (report.warehouse) {
      parts.push(`Склад: ${report.warehouse}`);
    }

    if (report.campaign) {
      parts.push(`Кампания: ${report.campaign}`);
    }

    return parts.length > 0 ? parts.join(' · ') : null;
  }

  protected downloadReport(report: ReportJobResponse): void {
    if (this.downloading() !== null) {
      return;
    }

    this.downloading.set(report.id);
    this.downloadError.set(null);
    this.manualDownload.set(null);
    this.api
      .get(report.id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (detail) => {
          this.downloading.set(null);
          if (!detail.downloadUrl) {
            this.downloadError.set('Файл отчёта недоступен');
            return;
          }

          if (!isHttpUrl(detail.downloadUrl)) {
            this.downloadError.set('Некорректная ссылка на файл');
            return;
          }

          if (this.telegram.openExternalLink(detail.downloadUrl)) {
            return;
          }

          const opened = window.open(detail.downloadUrl, '_blank', 'noopener,noreferrer');
          if (!opened) {
            this.manualDownload.set({
              url: detail.downloadUrl,
              fileName: detail.fileName ?? report.fileName ?? 'отчёт',
            });
            this.downloadError.set('Браузер заблокировал открытие файла. Откройте ссылку вручную.');
          }
        },
        error: (failure: unknown) => {
          this.downloading.set(null);
          this.downloadError.set(problemTitle(failure));
        },
      });
  }

  protected statusLabel(status: ReportStatus): string {
    return STATUS_LABELS[status] ?? status;
  }

  protected marketplaceLabel(marketplace: string | null): string {
    if (marketplace === 'wb') {
      return 'WB';
    }

    if (marketplace === 'ozon') {
      return 'Ozon';
    }

    return 'Все';
  }

  protected formatSize(bytes: number | null): string {
    if (bytes === null || !Number.isFinite(bytes)) {
      return '—';
    }

    if (bytes < 1024) {
      return `${bytes} Б`;
    }

    if (bytes < 1024 * 1024) {
      return `${(bytes / 1024).toFixed(1).replace('.', ',')} КБ`;
    }

    return `${(bytes / (1024 * 1024)).toFixed(1).replace('.', ',')} МБ`;
  }

  private hydrateFromQuery(): void {
    const params = this.route.snapshot.queryParamMap;
    const from = params.get('from')?.trim() ?? '';
    const to = params.get('to')?.trim() ?? '';
    if (from && to && periodValidationError({ from, to }) === null) {
      const presetRaw = params.get('preset');
      const preset =
        presetRaw === '7' || presetRaw === '30' || presetRaw === '90'
          ? (Number(presetRaw) as PeriodPreset)
          : null;
      this.period.set({ from, to, preset });
    }

    const marketplace = params.get('marketplace');
    if (marketplace === 'wb' || marketplace === 'ozon') {
      this.marketplace.set(marketplace);
    }

    const type = params.get('type');
    if (type && REPORT_TYPE_VALUES.has(type)) {
      this.reportType.set(type as ReportType);
    }

    this.category.set(params.get('category')?.trim() ?? '');
    this.sku.set(params.get('sku')?.trim() ?? '');
    this.warehouse.set(params.get('warehouse')?.trim() ?? '');
    this.campaign.set(params.get('campaign')?.trim() ?? '');
  }

  private buildQueryString(): string {
    const period = this.period();
    const params = new URLSearchParams();
    params.set('from', period.from);
    params.set('to', period.to);
    if (period.preset !== null) {
      params.set('preset', String(period.preset));
    }

    params.set('type', this.reportType());
    const marketplace = this.marketplace();
    if (marketplace) {
      params.set('marketplace', marketplace);
    }

    const category = this.category().trim();
    if (category) {
      params.set('category', category);
    }

    const sku = this.sku().trim();
    if (sku) {
      params.set('sku', sku);
    }

    const warehouse = this.warehouse().trim();
    if (warehouse) {
      params.set('warehouse', warehouse);
    }

    const campaign = this.campaign().trim();
    if (campaign) {
      params.set('campaign', campaign);
    }

    return params.toString();
  }

  private ensureFilterOptions(): void {
    const kind = this.filterKindFor(this.reportType());
    if (!kind) {
      return;
    }

    const period = this.period();
    if (periodValidationError(period) !== null) {
      return;
    }

    const key = `${kind}|${period.from}|${period.to}|${this.marketplace()}`;
    if (key === this.optionsKey) {
      return;
    }

    this.optionsKey = key;
    this.optionsError.set(null);
    const requestId = ++this.optionsRequestId;
    const query = {
      from: period.from,
      to: period.to,
      marketplace: this.marketplace() || undefined,
    };
    const onError = () => {
      if (requestId !== this.optionsRequestId) {
        return;
      }

      this.optionsKey = null;
      this.optionsError.set('Не удалось загрузить подсказки для фильтров.');
    };
    if (kind === 'ads') {
      this.dashboardsApi
        .getAds(query)
        .pipe(takeUntilDestroyed(this.destroyRef))
        .subscribe({
          next: (ads: AdsResponse) => {
            if (requestId !== this.optionsRequestId) {
              return;
            }

            this.filterOptions.set({
              categories: ads.categories,
              skus: uniqueSorted(ads.bySku.map((row) => row.vendorCode)),
              warehouses: [],
              campaigns: ads.campaigns,
            });
          },
          error: onError,
        });
    } else {
      this.dashboardsApi
        .getStocks(query)
        .pipe(takeUntilDestroyed(this.destroyRef))
        .subscribe({
          next: (stocks: StocksResponse) => {
            if (requestId !== this.optionsRequestId) {
              return;
            }

            this.filterOptions.set({
              categories: stocks.categories,
              skus: uniqueSorted(stocks.bySku.map((row) => row.vendorCode)),
              warehouses: stocks.warehouses,
              campaigns: [],
            });
          },
          error: onError,
        });
    }
  }

  private filterKindFor(type: ReportType): FilterKind | null {
    if (type === 'summary') {
      return null;
    }

    return type === 'ads' ? 'ads' : 'stocks';
  }

  private schedulePollIfNeeded(): void {
    if (this.destroyed || this.pollTimer !== null) {
      return;
    }

    const hasActive = this.reports().some(
      (report) => report.status === 'queued' || report.status === 'running',
    );
    if (!hasActive) {
      return;
    }

    this.pollTimer = setTimeout(() => {
      this.pollTimer = null;
      this.load();
    }, POLL_INTERVAL_MS);
  }

  private clearPollTimer(): void {
    if (this.pollTimer !== null) {
      clearTimeout(this.pollTimer);
      this.pollTimer = null;
    }
  }
}

function uniqueSorted(values: (string | null)[]): string[] {
  return Array.from(
    new Set(values.filter((value): value is string => value !== null && value.trim() !== '')),
  ).sort((left, right) => left.localeCompare(right, 'ru', { numeric: true, sensitivity: 'base' }));
}

function isHttpUrl(value: string): boolean {
  try {
    const parsed = new URL(value);
    return parsed.protocol === 'http:' || parsed.protocol === 'https:';
  } catch {
    return false;
  }
}
