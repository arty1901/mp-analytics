import { HttpErrorResponse } from '@angular/common/http';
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
import { MatCardModule } from '@angular/material/card';
import type {
  MarketplaceValue,
  OzonCredentialsStatus,
  SyncRunType,
  SyncStatusResponse,
  WbTokenStatus,
} from '../../core/api/api.models';
import { SettingsApi } from '../../core/api/settings-api.service';
import { TokenStore } from '../../core/auth/token-store';
import { problemTitle } from '../../core/http/problem-details';
import { MskDateTimePipe } from '../../shared/format/msk-date.pipe';

const SYNC_POLL_INTERVAL_MS = 1500;

interface SyncState {
  status: SyncStatusResponse | null;
  loading: boolean;
  error: string | null;
  starting: SyncRunType | null;
}

@Component({
  selector: 'app-settings-page',
  imports: [MatButtonModule, MatCardModule, MskDateTimePipe],
  templateUrl: './settings-page.html',
  styleUrl: './settings-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SettingsPage {
  private readonly api = inject(SettingsApi);
  private readonly tokens = inject(TokenStore);
  private readonly destroyRef = inject(DestroyRef);
  private readonly pollTimers: Partial<Record<MarketplaceValue, ReturnType<typeof setTimeout>>> =
    {};
  private readonly syncRequestIds: Record<MarketplaceValue, number> = { wb: 0, ozon: 0 };
  private wbRequestId = 0;
  private ozonRequestId = 0;
  private destroyed = false;

  protected readonly username = computed(() => this.tokens.user()?.username ?? '');

  protected readonly wbStatus = signal<WbTokenStatus | null>(null);
  protected readonly wbLoading = signal(false);
  protected readonly wbBusy = signal(false);
  protected readonly wbConfirmDelete = signal(false);
  protected readonly wbError = signal<string | null>(null);
  protected readonly wbNotice = signal<string | null>(null);

  protected readonly ozonStatus = signal<OzonCredentialsStatus | null>(null);
  protected readonly ozonLoading = signal(false);
  protected readonly ozonBusy = signal(false);
  protected readonly ozonConfirmDelete = signal(false);
  protected readonly ozonError = signal<string | null>(null);
  protected readonly ozonNotice = signal<string | null>(null);

  protected readonly sync = signal<Record<MarketplaceValue, SyncState>>({
    wb: { status: null, loading: false, error: null, starting: null },
    ozon: { status: null, loading: false, error: null, starting: null },
  });
  protected readonly syncCards = computed(() => {
    const state = this.sync();
    return [
      { marketplace: 'wb' as const, label: 'Wildberries', state: state.wb },
      { marketplace: 'ozon' as const, label: 'Ozon', state: state.ozon },
    ];
  });

  constructor() {
    this.loadWbStatus();
    this.loadOzonStatus();
    this.loadSync('wb');
    this.loadSync('ozon');
    this.destroyRef.onDestroy(() => {
      this.destroyed = true;
      this.clearAllPollTimers();
    });
  }

  protected loadWbStatus(): void {
    const requestId = ++this.wbRequestId;
    this.wbLoading.set(true);
    this.wbError.set(null);
    this.api
      .getWbTokenStatus()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (status) => {
          if (requestId !== this.wbRequestId) {
            return;
          }

          this.wbStatus.set(status);
          this.wbLoading.set(false);
        },
        error: (failure: unknown) => {
          if (requestId !== this.wbRequestId) {
            return;
          }

          this.wbLoading.set(false);
          this.wbError.set(problemTitle(failure));
        },
      });
  }

  protected loadOzonStatus(): void {
    const requestId = ++this.ozonRequestId;
    this.ozonLoading.set(true);
    this.ozonError.set(null);
    this.api
      .getOzonStatus()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (status) => {
          if (requestId !== this.ozonRequestId) {
            return;
          }

          this.ozonStatus.set(status);
          this.ozonLoading.set(false);
        },
        error: (failure: unknown) => {
          if (requestId !== this.ozonRequestId) {
            return;
          }

          this.ozonLoading.set(false);
          this.ozonError.set(problemTitle(failure));
        },
      });
  }

  protected saveWbToken(input: HTMLInputElement): void {
    if (this.wbBusy()) {
      return;
    }

    const token = input.value.trim();
    this.wbNotice.set(null);
    this.wbError.set(null);
    this.wbConfirmDelete.set(false);
    if (!token) {
      this.wbError.set('Введите токен Wildberries');
      return;
    }

    this.wbBusy.set(true);
    this.api
      .saveWbToken(token)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (status) => {
          this.wbBusy.set(false);
          this.wbStatus.set(status);
          input.value = '';
          this.wbNotice.set('Токен сохранён');
          this.loadSync('wb');
        },
        error: (failure: unknown) => {
          this.wbBusy.set(false);
          this.wbError.set(problemTitle(failure));
        },
      });
  }

  protected confirmWbDelete(): void {
    this.wbConfirmDelete.set(true);
  }

  protected cancelWbDelete(): void {
    this.wbConfirmDelete.set(false);
  }

  protected deleteWbToken(): void {
    if (this.wbBusy()) {
      return;
    }

    this.wbBusy.set(true);
    this.wbNotice.set(null);
    this.wbError.set(null);
    this.api
      .deleteWbToken()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.wbBusy.set(false);
          this.wbConfirmDelete.set(false);
          this.wbStatus.set({ configured: false, isActive: false, updatedAt: null });
          this.wbNotice.set('Токен удалён');
          this.loadSync('wb');
        },
        error: (failure: unknown) => {
          this.wbBusy.set(false);
          this.wbError.set(problemTitle(failure));
        },
      });
  }

  protected saveOzonCredentials(
    clientIdInput: HTMLInputElement,
    apiKeyInput: HTMLInputElement,
    performanceInput: HTMLInputElement,
  ): void {
    if (this.ozonBusy()) {
      return;
    }

    const clientId = clientIdInput.value.trim();
    const apiKey = apiKeyInput.value.trim();
    const performanceApiKey = performanceInput.value.trim() || null;
    this.ozonNotice.set(null);
    this.ozonError.set(null);
    this.ozonConfirmDelete.set(false);
    if (!clientId || !apiKey) {
      this.ozonError.set('Укажите Client-Id и Api-Key');
      return;
    }

    this.ozonBusy.set(true);
    this.api
      .saveOzonCredentials({ clientId, apiKey, performanceApiKey })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (status) => {
          this.ozonBusy.set(false);
          this.ozonStatus.set(status);
          clientIdInput.value = '';
          apiKeyInput.value = '';
          performanceInput.value = '';
          this.ozonNotice.set('Ключи Ozon сохранены');
          this.loadSync('ozon');
        },
        error: (failure: unknown) => {
          this.ozonBusy.set(false);
          this.ozonError.set(problemTitle(failure));
        },
      });
  }

  protected confirmOzonDelete(): void {
    this.ozonConfirmDelete.set(true);
  }

  protected cancelOzonDelete(): void {
    this.ozonConfirmDelete.set(false);
  }

  protected deleteOzonCredentials(): void {
    if (this.ozonBusy()) {
      return;
    }

    this.ozonBusy.set(true);
    this.ozonNotice.set(null);
    this.ozonError.set(null);
    this.api
      .deleteOzonCredentials()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.ozonBusy.set(false);
          this.ozonConfirmDelete.set(false);
          this.ozonStatus.set({
            configured: false,
            isActive: false,
            hasPerformanceKey: false,
            updatedAt: null,
          });
          this.ozonNotice.set('Ключи Ozon удалены');
          this.loadSync('ozon');
        },
        error: (failure: unknown) => {
          this.ozonBusy.set(false);
          this.ozonError.set(problemTitle(failure));
        },
      });
  }

  protected loadSync(marketplace: MarketplaceValue, preserveError = false): void {
    const requestId = ++this.syncRequestIds[marketplace];
    this.clearPollTimer(marketplace);
    const currentError = this.sync()[marketplace].error;
    this.patchSync(marketplace, {
      loading: true,
      error: preserveError ? currentError : null,
    });
    this.api
      .getSyncStatus(marketplace)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (status) => {
          if (requestId !== this.syncRequestIds[marketplace]) {
            return;
          }

          const patch: Partial<SyncState> = { status, loading: false };
          if (!preserveError) {
            patch.error = null;
          }

          this.patchSync(marketplace, patch);
          this.schedulePollIfNeeded(marketplace, status);
        },
        error: (failure: unknown) => {
          if (requestId !== this.syncRequestIds[marketplace]) {
            return;
          }

          this.patchSync(marketplace, { loading: false, error: problemTitle(failure) });
        },
      });
  }

  protected startSync(marketplace: MarketplaceValue, type: SyncRunType): void {
    const state = this.sync()[marketplace];
    if (state.starting !== null || !this.canStartSync(state)) {
      return;
    }

    this.patchSync(marketplace, { starting: type, error: null });
    this.api
      .startSync(type, marketplace)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.patchSync(marketplace, { starting: null });
          this.loadSync(marketplace);
        },
        error: (failure: unknown) => {
          const title = problemTitle(failure);
          this.patchSync(marketplace, { starting: null, error: title });
          if (failure instanceof HttpErrorResponse && failure.status === 409) {
            this.loadSync(marketplace, true);
          }
        },
      });
  }

  protected canStartSync(state: SyncState): boolean {
    const account = state.status?.account;
    return (
      state.starting === null &&
      !state.loading &&
      account !== null &&
      account !== undefined &&
      account.isActive &&
      account.hasCredentials &&
      state.status?.activeRun === null
    );
  }

  protected connectStatus(configured: boolean, isActive: boolean): string {
    if (!configured) {
      return 'Не настроен';
    }

    return isActive ? 'Подключён' : 'Настроен, но неактивен';
  }

  protected runTypeLabel(type: SyncRunType): string {
    return type === 'full' ? 'полная' : 'заказы и остатки';
  }

  protected runStatusLabel(status: 'running' | 'succeeded' | 'failed'): string {
    if (status === 'running') {
      return 'выполняется';
    }

    return status === 'succeeded' ? 'успешно' : 'ошибка';
  }

  private patchSync(marketplace: MarketplaceValue, patch: Partial<SyncState>): void {
    this.sync.update((state) => ({
      ...state,
      [marketplace]: { ...state[marketplace], ...patch },
    }));
  }

  private schedulePollIfNeeded(marketplace: MarketplaceValue, status: SyncStatusResponse): void {
    if (this.destroyed || !status.activeRun || this.pollTimers[marketplace]) {
      return;
    }

    this.pollTimers[marketplace] = setTimeout(() => {
      delete this.pollTimers[marketplace];
      this.loadSync(marketplace);
    }, SYNC_POLL_INTERVAL_MS);
  }

  private clearPollTimer(marketplace: MarketplaceValue): void {
    const timer = this.pollTimers[marketplace];
    if (timer !== undefined) {
      clearTimeout(timer);
      delete this.pollTimers[marketplace];
    }
  }

  private clearAllPollTimers(): void {
    this.clearPollTimer('wb');
    this.clearPollTimer('ozon');
  }
}
