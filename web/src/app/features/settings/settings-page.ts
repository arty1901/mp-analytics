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
import { RouterLink } from '@angular/router';
import type {
  AlertEvent,
  AlertRule,
  AlertType,
  MarketplaceValue,
  OzonCredentialsStatus,
  SaveAlertRuleRequest,
  SyncRunType,
  SyncStatusResponse,
  WbTokenStatus,
} from '../../core/api/api.models';
import { AlertsApi } from '../../core/api/alerts-api.service';
import { SettingsApi } from '../../core/api/settings-api.service';
import { TokenStore } from '../../core/auth/token-store';
import { problemTitle } from '../../core/http/problem-details';
import { MskDateTimePipe } from '../../shared/format/msk-date.pipe';
import { ALERT_TYPE_OPTIONS, alertTypeMeta, formatAlertThreshold } from './alert-options';

const SYNC_POLL_INTERVAL_MS = 1500;
const ALERT_EVENTS_LIMIT = 20;

interface SyncState {
  status: SyncStatusResponse | null;
  loading: boolean;
  error: string | null;
  starting: SyncRunType | null;
}

@Component({
  selector: 'app-settings-page',
  imports: [MatButtonModule, MatCardModule, MskDateTimePipe, RouterLink],
  templateUrl: './settings-page.html',
  styleUrl: './settings-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SettingsPage {
  private readonly api = inject(SettingsApi);
  private readonly alertsApi = inject(AlertsApi);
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

  protected readonly alertRules = signal<AlertRule[]>([]);
  protected readonly alertEvents = signal<AlertEvent[]>([]);
  protected readonly alertsLoading = signal(false);
  protected readonly alertsError = signal<string | null>(null);
  protected readonly eventsLoading = signal(false);
  protected readonly eventsError = signal<string | null>(null);
  protected readonly alertsBusy = signal<string | null>(null);
  protected readonly alertsActionError = signal<string | null>(null);
  protected readonly alertsNotice = signal<string | null>(null);
  protected readonly alertCheckSummary = signal<string | null>(null);
  protected readonly deletingRuleId = signal<string | null>(null);

  protected readonly alertTypeOptions = ALERT_TYPE_OPTIONS;
  protected readonly alertFormType = signal<AlertType>('oos');
  protected readonly alertFormName = signal('');
  protected readonly alertFormMarketplace = signal<'' | MarketplaceValue>('');
  protected readonly alertFormThreshold = signal('1');
  protected readonly alertFormWindowDays = signal('7');
  protected readonly alertFormCooldownMinutes = signal('60');
  protected readonly alertFormChatId = signal('');
  protected readonly alertEditingId = signal<string | null>(null);
  protected readonly alertFormError = signal<string | null>(null);
  protected readonly alertFormNotice = signal<string | null>(null);
  protected readonly alertTypeMeta = computed(() => alertTypeMeta(this.alertFormType()));

  constructor() {
    this.loadWbStatus();
    this.loadOzonStatus();
    this.loadSync('wb');
    this.loadSync('ozon');
    this.loadAlerts();
    this.loadAlertEvents();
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

  protected loadAlerts(): void {
    this.alertsLoading.set(true);
    this.alertsError.set(null);
    this.alertsApi
      .listRules()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (rules) => {
          this.alertRules.set(rules);
          this.alertsLoading.set(false);
        },
        error: (failure: unknown) => {
          this.alertsLoading.set(false);
          this.alertsError.set(problemTitle(failure));
        },
      });
  }

  protected loadAlertEvents(): void {
    this.eventsLoading.set(true);
    this.eventsError.set(null);
    this.alertsApi
      .listEvents(ALERT_EVENTS_LIMIT)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (events) => {
          this.alertEvents.set(events);
          this.eventsLoading.set(false);
        },
        error: (failure: unknown) => {
          this.eventsLoading.set(false);
          this.eventsError.set(problemTitle(failure));
        },
      });
  }

  protected reloadAlertsSection(): void {
    this.loadAlerts();
    this.loadAlertEvents();
  }

  protected onAlertTypeChange(event: Event): void {
    const value = (event.target as HTMLSelectElement).value as AlertType;
    this.alertFormType.set(value);
    this.alertFormThreshold.set(String(alertTypeMeta(value).defaultThreshold));
    this.alertFormError.set(null);
  }

  protected onAlertNameInput(event: Event): void {
    this.alertFormName.set((event.target as HTMLInputElement).value);
  }

  protected onAlertMarketplaceChange(event: Event): void {
    const value = (event.target as HTMLSelectElement).value;
    this.alertFormMarketplace.set(value === 'wb' || value === 'ozon' ? value : '');
  }

  protected onAlertThresholdInput(event: Event): void {
    this.alertFormThreshold.set((event.target as HTMLInputElement).value);
  }

  protected onAlertWindowInput(event: Event): void {
    this.alertFormWindowDays.set((event.target as HTMLInputElement).value);
  }

  protected onAlertCooldownInput(event: Event): void {
    this.alertFormCooldownMinutes.set((event.target as HTMLInputElement).value);
  }

  protected onAlertChatIdInput(event: Event): void {
    this.alertFormChatId.set((event.target as HTMLInputElement).value);
  }

  protected editAlertRule(rule: AlertRule): void {
    this.alertFormType.set(rule.type);
    this.alertFormName.set(rule.name);
    this.alertFormMarketplace.set(
      rule.marketplace === 'wb' || rule.marketplace === 'ozon' ? rule.marketplace : '',
    );
    this.alertFormThreshold.set(String(rule.threshold));
    this.alertFormWindowDays.set(String(rule.windowDays));
    this.alertFormCooldownMinutes.set(String(rule.cooldownMinutes));
    this.alertFormChatId.set(rule.chatId ? String(rule.chatId) : '');
    this.alertEditingId.set(rule.id);
    this.alertFormError.set(null);
    this.alertFormNotice.set(null);
    this.alertsActionError.set(null);
  }

  protected cancelAlertEdit(): void {
    this.alertFormError.set(null);
    this.alertFormNotice.set(null);
    this.resetAlertForm();
  }

  protected saveAlertRule(): void {
    if (this.alertsBusy()) {
      return;
    }

    const name = this.alertFormName().trim();
    if (name.length > 128) {
      this.alertFormError.set('Слишком длинное название правила');
      return;
    }

    const threshold = parseThreshold(this.alertFormThreshold());
    if (threshold === null) {
      this.alertFormError.set('Укажите корректный порог (не более 2 знаков после запятой)');
      return;
    }

    const windowDays = parseInteger(this.alertFormWindowDays());
    if (windowDays === null || windowDays < 1 || windowDays > 90) {
      this.alertFormError.set('Окно должно быть от 1 до 90 дней');
      return;
    }

    const cooldownMinutes = parseInteger(this.alertFormCooldownMinutes());
    if (cooldownMinutes === null || cooldownMinutes < 0 || cooldownMinutes > 43200) {
      this.alertFormError.set('Кулдаун должен быть от 0 до 43200 минут');
      return;
    }

    const chatIdRaw = this.alertFormChatId().trim();
    let chatId: number | null = null;
    if (chatIdRaw) {
      const parsedChatId = parseInteger(chatIdRaw);
      if (parsedChatId === null || parsedChatId <= 0) {
        this.alertFormError.set('Некорректный chat_id получателя');
        return;
      }

      chatId = parsedChatId;
    }

    const editingId = this.alertEditingId();
    const existing = editingId
      ? this.alertRules().find((rule) => rule.id === editingId)
      : undefined;
    const request: SaveAlertRuleRequest = {
      type: this.alertFormType(),
      name: name || null,
      marketplace: this.alertFormMarketplace() || null,
      isEnabled: existing?.isEnabled ?? true,
      threshold,
      windowDays,
      cooldownMinutes,
      chatId,
    };
    this.alertsBusy.set('save-rule');
    this.alertFormError.set(null);
    this.alertFormNotice.set(null);
    this.alertsActionError.set(null);
    const call = editingId
      ? this.alertsApi.updateRule(editingId, request)
      : this.alertsApi.createRule(request);
    call.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: () => {
        this.alertsBusy.set(null);
        this.alertFormNotice.set(editingId ? 'Правило обновлено' : 'Правило создано');
        this.resetAlertForm();
        this.loadAlerts();
      },
      error: (failure: unknown) => {
        this.alertsBusy.set(null);
        this.alertFormError.set(problemTitle(failure));
      },
    });
  }

  protected toggleAlertRule(rule: AlertRule): void {
    if (this.alertsBusy()) {
      return;
    }

    const key = `toggle:${rule.id}`;
    this.alertsBusy.set(key);
    this.alertsActionError.set(null);
    this.alertsNotice.set(null);
    this.alertsApi
      .updateRule(rule.id, {
        type: rule.type,
        name: rule.name,
        marketplace:
          rule.marketplace === 'wb' || rule.marketplace === 'ozon' ? rule.marketplace : null,
        isEnabled: !rule.isEnabled,
        threshold: rule.threshold,
        windowDays: rule.windowDays,
        cooldownMinutes: rule.cooldownMinutes,
        chatId: rule.chatId,
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (updated) => {
          this.alertsBusy.set(null);
          this.alertRules.update((rules) =>
            rules.map((item) => (item.id === updated.id ? updated : item)),
          );
        },
        error: (failure: unknown) => {
          this.alertsBusy.set(null);
          this.alertsActionError.set(problemTitle(failure));
        },
      });
  }

  protected requestDeleteAlertRule(ruleId: string): void {
    this.deletingRuleId.set(ruleId);
  }

  protected cancelDeleteAlertRule(): void {
    this.deletingRuleId.set(null);
  }

  protected deleteAlertRule(rule: AlertRule): void {
    if (this.alertsBusy()) {
      return;
    }

    this.alertsBusy.set(`delete:${rule.id}`);
    this.alertsActionError.set(null);
    this.alertsNotice.set(null);
    this.alertsApi
      .deleteRule(rule.id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.alertsBusy.set(null);
          this.deletingRuleId.set(null);
          this.alertRules.update((rules) => rules.filter((item) => item.id !== rule.id));
          this.alertsNotice.set('Правило удалено');
          if (this.alertEditingId() === rule.id) {
            this.resetAlertForm();
          }

          this.loadAlertEvents();
        },
        error: (failure: unknown) => {
          this.alertsBusy.set(null);
          this.alertsActionError.set(problemTitle(failure));
        },
      });
  }

  protected runAlertCheck(): void {
    if (this.alertsBusy()) {
      return;
    }

    this.alertsBusy.set('check');
    this.alertsActionError.set(null);
    this.alertsNotice.set(null);
    this.alertCheckSummary.set(null);
    this.alertsApi
      .check()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (result) => {
          this.alertsBusy.set(null);
          this.alertCheckSummary.set(
            `Проверка завершена: правил ${result.rulesChecked}, сработало ${result.triggered}, доставлено ${result.delivered}, пропущено ${result.skipped}, ошибок ${result.errors}.`,
          );
          this.loadAlerts();
          this.loadAlertEvents();
        },
        error: (failure: unknown) => {
          this.alertsBusy.set(null);
          this.alertsActionError.set(problemTitle(failure));
        },
      });
  }

  protected alertThresholdText(rule: AlertRule): string {
    const meta = alertTypeMeta(rule.type);
    return `${meta.thresholdLabel} ${formatAlertThreshold(rule.threshold)} ${meta.unit}`;
  }

  protected alertMarketplaceLabel(marketplace: string | null): string {
    if (marketplace === 'wb') {
      return 'WB';
    }

    if (marketplace === 'ozon') {
      return 'Ozon';
    }

    return 'Все МП';
  }

  protected eventSeverityLabel(severity: string): string {
    return severity === 'critical' ? 'Критично' : 'Внимание';
  }

  private resetAlertForm(): void {
    this.alertFormType.set('oos');
    this.alertFormName.set('');
    this.alertFormMarketplace.set('');
    this.alertFormThreshold.set('1');
    this.alertFormWindowDays.set('7');
    this.alertFormCooldownMinutes.set('60');
    this.alertFormChatId.set('');
    this.alertEditingId.set(null);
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

function parseThreshold(raw: string): number | null {
  const trimmed = raw.trim().replace(',', '.');
  if (!/^-?\d+(\.\d{1,2})?$/.test(trimmed)) {
    return null;
  }

  const value = Number(trimmed);
  return Number.isFinite(value) ? value : null;
}

function parseInteger(raw: string): number | null {
  const trimmed = raw.trim();
  if (!/^\d+$/.test(trimmed)) {
    return null;
  }

  const value = Number(trimmed);
  return Number.isSafeInteger(value) ? value : null;
}
