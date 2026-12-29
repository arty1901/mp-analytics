import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import type { CostHistory, CostImport, CostSku, SetCostRequest } from '../../core/api/api.models';
import { CostsApi } from '../../core/api/costs-api.service';
import { problemTitle } from '../../core/http/problem-details';
import { CountPipe } from '../../shared/format/count.pipe';
import { MskDatePipe, MskDateTimePipe } from '../../shared/format/msk-date.pipe';
import { MoneyPipe } from '../../shared/format/money.pipe';
import { moscowToday } from '../../shared/format/period';
import { ScrollHintDirective } from '../../shared/scroll-hint/scroll-hint.directive';

const MAX_FILE_BYTES = 2 * 1024 * 1024;
const IMPORTS_LIMIT = 20;
const TEMPLATE_FILE_NAME = 'cost-import-template.xlsx';

type CostFormField = 'sku' | 'cost' | 'packaging' | 'other' | 'effectiveFrom' | 'note';

@Component({
  selector: 'app-costs-page',
  imports: [
    CountPipe,
    MatButtonModule,
    MatCardModule,
    MatProgressSpinnerModule,
    MskDatePipe,
    MskDateTimePipe,
    MoneyPipe,
    ScrollHintDirective,
  ],
  templateUrl: './costs-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CostsPage {
  private readonly api = inject(CostsApi);
  private readonly destroyRef = inject(DestroyRef);
  private historyRequestId = 0;
  private readonly costFormCard = viewChild('costFormCard', { read: ElementRef });
  private readonly costSkuInput = viewChild<ElementRef<HTMLInputElement>>('costSkuInput');
  private readonly costValueInput = viewChild<ElementRef<HTMLInputElement>>('costValueInput');

  protected readonly costs = signal<CostHistory[]>([]);
  protected readonly costsLoading = signal(false);
  protected readonly costsError = signal<string | null>(null);
  protected readonly imports = signal<CostImport[]>([]);
  protected readonly importsLoading = signal(false);
  protected readonly importsError = signal<string | null>(null);
  protected readonly selectedHistory = signal<CostSku | null>(null);
  protected readonly historySku = signal<string | null>(null);
  protected readonly historyLoading = signal(false);
  protected readonly historyError = signal<string | null>(null);

  protected readonly selectedFile = signal<File | null>(null);
  protected readonly importing = signal(false);
  protected readonly importResult = signal<CostImport | null>(null);
  protected readonly importNotice = signal<string | null>(null);
  protected readonly importError = signal<string | null>(null);
  protected readonly templateBusy = signal(false);

  protected readonly formSku = signal('');
  protected readonly formCost = signal('');
  protected readonly formPackaging = signal('0');
  protected readonly formOther = signal('0');
  protected readonly formEffectiveFrom = signal(moscowToday());
  protected readonly formNote = signal('');
  protected readonly formBusy = signal(false);
  protected readonly formNotice = signal<string | null>(null);
  protected readonly formError = signal<string | null>(null);
  protected readonly formFieldErrors = signal<Partial<Record<CostFormField, string>>>({});

  protected readonly costsCount = computed(() => this.costs().length);

  constructor() {
    this.loadCurrent();
    this.loadImports();
  }

  protected loadCurrent(): void {
    this.costsLoading.set(true);
    this.costsError.set(null);
    this.api
      .getCurrent()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (costs) => {
          this.costs.set(costs);
          this.costsLoading.set(false);
        },
        error: (failure: unknown) => {
          this.costsLoading.set(false);
          this.costsError.set(problemTitle(failure));
        },
      });
  }

  protected loadImports(): void {
    this.importsLoading.set(true);
    this.importsError.set(null);
    this.api
      .listImports(IMPORTS_LIMIT)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (imports) => {
          this.imports.set(imports);
          this.importsLoading.set(false);
        },
        error: (failure: unknown) => {
          this.importsLoading.set(false);
          this.importsError.set(problemTitle(failure));
        },
      });
  }

  protected onFileSelected(event: Event): void {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0] ?? null;
    this.importError.set(null);
    this.importNotice.set(null);
    this.importResult.set(null);
    if (!file) {
      this.selectedFile.set(null);
      return;
    }

    if (file.size > MAX_FILE_BYTES) {
      this.selectedFile.set(null);
      input.value = '';
      this.importError.set('Файл больше 2 МБ');
      return;
    }

    this.selectedFile.set(file);
  }

  protected importSelectedFile(input: HTMLInputElement): void {
    const file = this.selectedFile();
    if (!file || this.importing()) {
      return;
    }

    this.importing.set(true);
    this.importError.set(null);
    this.importNotice.set(null);
    this.importResult.set(null);
    void readFileBase64(file)
      .then((contentBase64) => {
        this.api
          .importCosts(file.name, contentBase64)
          .pipe(takeUntilDestroyed(this.destroyRef))
          .subscribe({
            next: (result) => {
              this.importing.set(false);
              this.importResult.set(result);
              this.importNotice.set(
                `Импорт завершён: добавлено ${result.createdCount}, обновлено ${result.updatedCount}, ошибок ${result.failedCount}.`,
              );
              this.selectedFile.set(null);
              input.value = '';
              this.loadCurrent();
              this.loadImports();
            },
            error: (failure: unknown) => {
              this.importing.set(false);
              this.importError.set(problemTitle(failure));
            },
          });
      })
      .catch(() => {
        this.importing.set(false);
        this.importError.set('Не удалось прочитать файл');
      });
  }

  protected downloadTemplate(): void {
    if (this.templateBusy()) {
      return;
    }

    this.templateBusy.set(true);
    this.importError.set(null);
    this.api
      .downloadTemplate()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (blob) => {
          this.templateBusy.set(false);
          if (typeof URL.createObjectURL !== 'function') {
            return;
          }

          const url = URL.createObjectURL(blob);
          const link = document.createElement('a');
          link.href = url;
          link.download = TEMPLATE_FILE_NAME;
          document.body.appendChild(link);
          link.click();
          link.remove();
          setTimeout(() => URL.revokeObjectURL(url), 0);
        },
        error: (failure: unknown) => {
          this.templateBusy.set(false);
          this.importError.set(problemTitle(failure));
        },
      });
  }

  protected onSkuInput(event: Event): void {
    this.formSku.set((event.target as HTMLInputElement).value);
    this.clearFieldError('sku');
  }

  protected onCostInput(event: Event): void {
    this.formCost.set((event.target as HTMLInputElement).value);
    this.clearFieldError('cost');
  }

  protected onPackagingInput(event: Event): void {
    this.formPackaging.set((event.target as HTMLInputElement).value);
    this.clearFieldError('packaging');
  }

  protected onOtherInput(event: Event): void {
    this.formOther.set((event.target as HTMLInputElement).value);
    this.clearFieldError('other');
  }

  protected onEffectiveFromInput(event: Event): void {
    this.formEffectiveFrom.set((event.target as HTMLInputElement).value);
    this.clearFieldError('effectiveFrom');
  }

  protected onNoteInput(event: Event): void {
    this.formNote.set((event.target as HTMLInputElement).value);
    this.clearFieldError('note');
  }

  protected editCost(cost: CostHistory): void {
    this.formSku.set(cost.sku);
    this.formCost.set(String(cost.cost));
    this.formPackaging.set(String(cost.packagingCost));
    this.formOther.set(String(cost.otherCosts));
    this.formEffectiveFrom.set(cost.effectiveFrom);
    this.formNote.set(cost.note ?? '');
    this.formNotice.set(null);
    this.formError.set(null);
    this.formFieldErrors.set({});
    this.costFormCard()?.nativeElement.scrollIntoView?.({ block: 'start' });
    this.costSkuInput()?.nativeElement.focus();
  }

  protected clearForm(): void {
    this.formSku.set('');
    this.formCost.set('');
    this.formPackaging.set('0');
    this.formOther.set('0');
    this.formEffectiveFrom.set(moscowToday());
    this.formNote.set('');
    this.formNotice.set(null);
    this.formError.set(null);
    this.formFieldErrors.set({});
  }

  protected saveCost(): void {
    if (this.formBusy()) {
      return;
    }

    const errors: Partial<Record<CostFormField, string>> = {};
    const sku = this.formSku().trim();
    if (!sku) {
      errors.sku = 'Укажите SKU';
    }

    const amountError =
      'Суммы не могут быть отрицательными. Укажите не более двух знаков после запятой.';
    const cost = parseAmount(this.formCost(), false);
    const packagingCost = parseAmount(this.formPackaging(), true);
    const otherCosts = parseAmount(this.formOther(), true);
    if (cost === null) {
      errors.cost = amountError;
    }

    if (packagingCost === null) {
      errors.packaging = amountError;
    }

    if (otherCosts === null) {
      errors.other = amountError;
    }

    const effectiveFrom = this.formEffectiveFrom().trim();
    if (effectiveFrom && !isValidIsoDate(effectiveFrom)) {
      errors.effectiveFrom = 'Укажите корректную дату начала действия';
    }

    if (Object.keys(errors).length > 0) {
      this.formFieldErrors.set(errors);
      this.formError.set(null);
      this.formNotice.set(null);
      if (errors.sku) {
        this.costSkuInput()?.nativeElement.focus();
      } else if (errors.cost) {
        this.costValueInput()?.nativeElement.focus();
      }

      return;
    }

    const note = this.formNote().trim();
    const request: SetCostRequest = {
      cost: cost as number,
      packagingCost: packagingCost as number,
      otherCosts: otherCosts as number,
      effectiveFrom: effectiveFrom || null,
      note: note || null,
    };
    this.formBusy.set(true);
    this.formNotice.set(null);
    this.formError.set(null);
    this.formFieldErrors.set({});
    this.api
      .setCost(sku, request)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.formBusy.set(false);
          this.formNotice.set('Себестоимость сохранена');
          this.loadCurrent();
          if (this.historySku() === sku) {
            this.loadSkuHistory(sku);
          }
        },
        error: (failure: unknown) => {
          this.formBusy.set(false);
          this.formError.set(problemTitle(failure));
        },
      });
  }

  protected loadSkuHistory(sku: string): void {
    const requestId = ++this.historyRequestId;
    this.historySku.set(sku);
    this.selectedHistory.set(null);
    this.historyError.set(null);
    this.historyLoading.set(true);
    this.api
      .getSku(sku)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (history) => {
          if (requestId !== this.historyRequestId) {
            return;
          }

          this.historyLoading.set(false);
          this.selectedHistory.set(history);
        },
        error: (failure: unknown) => {
          if (requestId !== this.historyRequestId) {
            return;
          }

          this.historyLoading.set(false);
          this.historyError.set(problemTitle(failure));
        },
      });
  }

  protected closeHistory(): void {
    this.historyRequestId++;
    this.historySku.set(null);
    this.selectedHistory.set(null);
    this.historyError.set(null);
    this.historyLoading.set(false);
  }

  private clearFieldError(field: CostFormField): void {
    const errors = this.formFieldErrors();
    if (errors[field] !== undefined) {
      const next = { ...errors };
      delete next[field];
      this.formFieldErrors.set(next);
    }
  }

  protected shortId(value: string | null): string {
    return value ? value.slice(0, 8) : '—';
  }
}

function parseAmount(raw: string, allowEmpty: boolean): number | null {
  const trimmed = raw.trim();
  if (!trimmed) {
    return allowEmpty ? 0 : null;
  }

  const normalized = trimmed.replace(',', '.');
  if (!/^\d+(\.\d{1,2})?$/.test(normalized)) {
    return null;
  }

  const value = Number(normalized);
  return Number.isFinite(value) ? value : null;
}

function isValidIsoDate(value: string): boolean {
  if (!/^\d{4}-\d{2}-\d{2}$/.test(value)) {
    return false;
  }

  const date = new Date(`${value}T00:00:00.000Z`);
  return !Number.isNaN(date.getTime()) && date.toISOString().slice(0, 10) === value;
}

function readFileBase64(file: File): Promise<string> {
  return new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onerror = () => reject(reader.error ?? new Error('FileReader error'));
    reader.onload = () => {
      const result = typeof reader.result === 'string' ? reader.result : '';
      const comma = result.indexOf(',');
      resolve(comma >= 0 ? result.slice(comma + 1) : result);
    };
    reader.readAsDataURL(file);
  });
}
