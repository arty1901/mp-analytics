import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatButtonToggleModule, type MatButtonToggleChange } from '@angular/material/button-toggle';
import { MatCardModule } from '@angular/material/card';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import type {
  MarketplaceValue,
  ReportJobResponse,
  ReportStatus,
  ReportType,
} from '../../core/api/api.models';
import { ReportsApi } from '../../core/api/reports-api.service';
import { problemTitle } from '../../core/http/problem-details';
import { TelegramService } from '../../core/telegram/telegram.service';
import { AskAiButton } from '../../shared/ask-ai-button/ask-ai-button';
import { MskDatePipe, MskDateTimePipe } from '../../shared/format/msk-date.pipe';
import {
  periodForPreset,
  periodValidationError,
  type PeriodRange,
} from '../../shared/format/period';
import { PeriodSelector } from '../../shared/period-selector/period-selector';

const POLL_INTERVAL_MS = 1500;

const STATUS_LABELS: Record<ReportStatus, string> = {
  queued: 'В очереди',
  running: 'Формируется',
  succeeded: 'Готов',
  failed: 'Ошибка',
  expired: 'Истёк',
};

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

@Component({
  selector: 'app-reports-page',
  imports: [
    AskAiButton,
    MatButtonModule,
    MatButtonToggleModule,
    MatCardModule,
    MatProgressSpinnerModule,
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
  private readonly telegram = inject(TelegramService);
  private readonly destroyRef = inject(DestroyRef);
  private pollTimer: ReturnType<typeof setTimeout> | null = null;
  private requestId = 0;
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
  protected readonly reports = signal<ReportJobResponse[]>([]);
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly creating = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected readonly downloading = signal<string | null>(null);
  protected readonly downloadError = signal<string | null>(null);
  protected readonly manualDownload = signal<{ url: string; fileName: string } | null>(null);

  constructor() {
    this.load();
    this.destroyRef.onDestroy(() => {
      this.destroyed = true;
      this.clearPollTimer();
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

  protected onMarketplaceChange(event: MatButtonToggleChange): void {
    this.marketplace.set(event.value as '' | MarketplaceValue);
  }

  protected onTypeChange(event: Event): void {
    this.reportType.set((event.target as HTMLSelectElement).value as ReportType);
    this.formError.set(null);
  }

  protected onCategoryInput(event: Event): void {
    this.category.set((event.target as HTMLInputElement).value);
  }

  protected onSkuInput(event: Event): void {
    this.sku.set((event.target as HTMLInputElement).value);
  }

  protected onWarehouseInput(event: Event): void {
    this.warehouse.set((event.target as HTMLInputElement).value);
  }

  protected onCampaignInput(event: Event): void {
    this.campaign.set((event.target as HTMLInputElement).value);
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

function isHttpUrl(value: string): boolean {
  try {
    const parsed = new URL(value);
    return parsed.protocol === 'http:' || parsed.protocol === 'https:';
  } catch {
    return false;
  }
}
