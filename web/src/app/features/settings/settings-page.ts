import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  Injector,
  afterNextRender,
  computed,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { ActivatedRoute, RouterLink } from '@angular/router';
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
import {
  PreferencesService,
  type DateFormatPreference,
  type DensityPreference,
  type NumberFormatPreference,
  type ThemePreference,
} from '../../core/preferences/preferences.service';
import { CountPipe } from '../../shared/format/count.pipe';
import { MoneyPipe } from '../../shared/format/money.pipe';
import { MskDatePipe, MskDateTimePipe } from '../../shared/format/msk-date.pipe';
import { ALERT_TYPE_OPTIONS, alertTypeMeta, formatAlertThreshold } from './alert-options';

const SYNC_POLL_INTERVAL_MS = 1500;
const ALERT_EVENTS_LIMIT = 20;

export type SettingsSectionId =
  'appearance' | 'formats' | 'workspace' | 'connections' | 'sync' | 'alerts';

interface SettingsNavItem {
  id: SettingsSectionId;
  label: string;
}

const SETTINGS_NAV_ITEMS: readonly SettingsNavItem[] = [
  { id: 'appearance', label: 'Внешний вид' },
  { id: 'formats', label: 'Форматы данных' },
  { id: 'workspace', label: 'Рабочее пространство' },
  { id: 'connections', label: 'Подключения' },
  { id: 'sync', label: 'Синхронизация' },
  { id: 'alerts', label: 'Алерты' },
];

const THEME_VALUES: readonly ThemePreference[] = ['system', 'light', 'dark'];
const DENSITY_VALUES: readonly DensityPreference[] = ['standard', 'compact'];
const NUMBER_FORMAT_VALUES: readonly NumberFormatPreference[] = ['ru', 'en'];
const DATE_FORMAT_VALUES: readonly DateFormatPreference[] = ['dd.MM.yyyy', 'yyyy-MM-dd'];

function isSettingsSectionId(value: string | null): value is SettingsSectionId {
  return SETTINGS_NAV_ITEMS.some((item) => item.id === value);
}

type AlertFormField = 'name' | 'threshold' | 'windowDays' | 'cooldownMinutes' | 'chatId';
type FocusTarget =
  | 'wbConfirm'
  | 'wbDelete'
  | 'wbToken'
  | 'ozonConfirm'
  | 'ozonDelete'
  | 'ozonClient'
  | 'alertType'
  | 'alertSubmit'
  | 'alertsCard';

const FOCUS_SELECTORS: Record<FocusTarget, string> = {
  wbConfirm: '#wb-confirm-delete',
  wbDelete: '#wb-delete-token',
  wbToken: '#wb-token-input',
  ozonConfirm: '#ozon-confirm-delete',
  ozonDelete: '#ozon-delete-keys',
  ozonClient: '#ozon-client-id',
  alertType: '#alert-type',
  alertSubmit: '#alert-submit-button',
  alertsCard: '#alerts-card',
};

export function formatSyncDuration(ms: number | null): string {
  if (ms === null || !Number.isFinite(ms) || ms < 0) {
    return '—';
  }

  if (ms < 60_000) {
    const seconds = ms / 1000;
    return `${seconds.toFixed(1).replace('.', ',').replace(/,0$/, '')} с`;
  }

  const totalSeconds = Math.round(ms / 1000);
  const minutes = Math.floor(totalSeconds / 60);
  const seconds = totalSeconds % 60;
  return seconds === 0 ? `${minutes} мин` : `${minutes} мин ${seconds} с`;
}

interface SyncState {
  status: SyncStatusResponse | null;
  loading: boolean;
  error: string | null;
  starting: SyncRunType | null;
}

@Component({
  selector: 'app-settings-page',
  imports: [
    CountPipe,
    MatButtonModule,
    MatCardModule,
    MoneyPipe,
    MskDatePipe,
    MskDateTimePipe,
    RouterLink,
  ],
  templateUrl: './settings-page.html',
  styleUrl: './settings-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SettingsPage {
  private readonly api = inject(SettingsApi);
  private readonly alertsApi = inject(AlertsApi);
  private readonly tokens = inject(TokenStore);
  private readonly preferences = inject(PreferencesService);
  private readonly route = inject(ActivatedRoute);
  private readonly destroyRef = inject(DestroyRef);
  private readonly injector = inject(Injector);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly pollTimers: Partial<Record<MarketplaceValue, ReturnType<typeof setTimeout>>> =
    {};
  private readonly syncRequestIds: Record<MarketplaceValue, number> = { wb: 0, ozon: 0 };
  private wbLoadId = 0;
  private wbMutationId = 0;
  private ozonLoadId = 0;
  private ozonMutationId = 0;
  private alertsRequestId = 0;
  private eventsRequestId = 0;
  private destroyed = false;

  protected readonly username = computed(() => this.tokens.user()?.username ?? '');
  protected readonly navItems = SETTINGS_NAV_ITEMS;
  protected readonly activeSection = signal<SettingsSectionId>('appearance');
  protected readonly theme = this.preferences.theme;
  protected readonly density = this.preferences.density;
  protected readonly sidebarCollapsed = this.preferences.sidebarCollapsed;
  protected readonly numberFormat = this.preferences.numberFormat;
  protected readonly dateFormat = this.preferences.dateFormat;
  protected readonly wbConnectionStatus = computed(() =>
    this.connectStatus(this.wbStatus()?.configured ?? false, this.wbStatus()?.isActive ?? false),
  );
  protected readonly ozonConnectionStatus = computed(() =>
    this.connectStatus(
      this.ozonStatus()?.configured ?? false,
      this.ozonStatus()?.isActive ?? false,
    ),
  );

  protected readonly wbStatus = signal<WbTokenStatus | null>(null);
  protected readonly wbLoading = signal(false);
  protected readonly wbBusy = signal(false);
  protected readonly wbConfirmDelete = signal(false);
  protected readonly wbError = signal<string | null>(null);
  protected readonly wbInputError = signal<string | null>(null);
  protected readonly wbNotice = signal<string | null>(null);

  protected readonly ozonStatus = signal<OzonCredentialsStatus | null>(null);
  protected readonly ozonLoading = signal(false);
  protected readonly ozonBusy = signal(false);
  protected readonly ozonConfirmDelete = signal(false);
  protected readonly ozonError = signal<string | null>(null);
  protected readonly ozonInputError = signal<string | null>(null);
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
  protected readonly alertFieldErrors = signal<Partial<Record<AlertFormField, string>>>({});
  protected readonly alertFormNotice = signal<string | null>(null);
  protected readonly alertTypeMeta = computed(() => alertTypeMeta(this.alertFormType()));

  constructor() {
    const initialSection = this.route.snapshot.queryParamMap.get('section');
    this.activeSection.set(isSettingsSectionId(initialSection) ? initialSection : 'appearance');
    this.route.queryParamMap.pipe(takeUntilDestroyed(this.destroyRef)).subscribe((params) => {
      const section = params.get('section');
      this.activeSection.set(isSettingsSectionId(section) ? section : 'appearance');
    });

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

  protected onSectionNavigate(section: SettingsSectionId): void {
    this.activeSection.set(section);
    const target = this.host.nativeElement.querySelector<HTMLElement>(`#settings-${section}`);
    if (target && typeof target.scrollIntoView === 'function') {
      queueMicrotask(() => target.scrollIntoView({ block: 'start' }));
    }
  }

  protected onThemeChange(event: Event): void {
    const value = (event.target as HTMLSelectElement).value as ThemePreference;
    if (THEME_VALUES.includes(value)) {
      this.preferences.update({ theme: value });
    }
  }

  protected onDensityChange(event: Event): void {
    const value = (event.target as HTMLSelectElement).value as DensityPreference;
    if (DENSITY_VALUES.includes(value)) {
      this.preferences.update({ density: value });
    }
  }

  protected onSidebarCollapsedChange(event: Event): void {
    this.preferences.update({ sidebarCollapsed: (event.target as HTMLInputElement).checked });
  }

  protected onNumberFormatChange(event: Event): void {
    const value = (event.target as HTMLSelectElement).value as NumberFormatPreference;
    if (NUMBER_FORMAT_VALUES.includes(value)) {
      this.preferences.update({ numberFormat: value });
    }
  }

  protected onDateFormatChange(event: Event): void {
    const value = (event.target as HTMLSelectElement).value as DateFormatPreference;
    if (DATE_FORMAT_VALUES.includes(value)) {
      this.preferences.update({ dateFormat: value });
    }
  }

  protected loadWbStatus(): void {
    const requestId = ++this.wbLoadId;
    this.wbLoading.set(true);
    this.wbError.set(null);
    this.api
      .getWbTokenStatus()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (status) => {
          if (requestId !== this.wbLoadId || this.wbBusy()) {
            return;
          }

          this.wbStatus.set(status);
          this.wbLoading.set(false);
        },
        error: (failure: unknown) => {
          if (requestId !== this.wbLoadId || this.wbBusy()) {
            return;
          }

          this.wbLoading.set(false);
          this.wbError.set(problemTitle(failure));
        },
      });
  }

  protected loadOzonStatus(): void {
    const requestId = ++this.ozonLoadId;
    this.ozonLoading.set(true);
    this.ozonError.set(null);
    this.api
      .getOzonStatus()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (status) => {
          if (requestId !== this.ozonLoadId || this.ozonBusy()) {
            return;
          }

          this.ozonStatus.set(status);
          this.ozonLoading.set(false);
        },
        error: (failure: unknown) => {
          if (requestId !== this.ozonLoadId || this.ozonBusy()) {
            return;
          }

          this.ozonLoading.set(false);
          this.ozonError.set(problemTitle(failure));
        },
      });
  }

  protected submitWbToken(event: Event): void {
    event.preventDefault();
    const form = event.target as HTMLFormElement;
    const input = form.elements.namedItem('wbToken') as HTMLInputElement;
    this.saveWbToken(input);
  }

  protected saveWbToken(input: HTMLInputElement): void {
    if (this.wbBusy()) {
      return;
    }

    const token = input.value.trim();
    this.wbNotice.set(null);
    this.wbError.set(null);
    this.wbInputError.set(null);
    this.wbConfirmDelete.set(false);
    if (!token) {
      this.wbInputError.set('Введите токен Wildberries');
      return;
    }

    this.wbBusy.set(true);
    this.wbLoadId++;
    const mutationId = ++this.wbMutationId;
    this.api
      .saveWbToken(token)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (status) => {
          if (mutationId !== this.wbMutationId) {
            return;
          }

          this.wbBusy.set(false);
          this.wbStatus.set(status);
          input.value = '';
          this.wbNotice.set('Токен сохранён');
          this.loadSync('wb');
        },
        error: (failure: unknown) => {
          if (mutationId !== this.wbMutationId) {
            return;
          }

          this.wbBusy.set(false);
          this.wbError.set(problemTitle(failure));
        },
      });
  }

  protected confirmWbDelete(): void {
    this.wbConfirmDelete.set(true);
    this.focusAfterRender('wbConfirm');
  }

  protected cancelWbDelete(): void {
    this.wbConfirmDelete.set(false);
    this.focusAfterRender('wbDelete');
  }

  protected deleteWbToken(): void {
    if (this.wbBusy()) {
      return;
    }

    this.wbBusy.set(true);
    this.wbNotice.set(null);
    this.wbError.set(null);
    this.wbLoadId++;
    const mutationId = ++this.wbMutationId;
    this.api
      .deleteWbToken()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          if (mutationId !== this.wbMutationId) {
            return;
          }

          this.wbBusy.set(false);
          this.wbConfirmDelete.set(false);
          this.wbStatus.set({ configured: false, isActive: false, updatedAt: null });
          this.wbNotice.set('Токен удалён');
          this.loadSync('wb');
          this.focusAfterRender('wbToken');
        },
        error: (failure: unknown) => {
          if (mutationId !== this.wbMutationId) {
            return;
          }

          this.wbBusy.set(false);
          this.wbError.set(problemTitle(failure));
        },
      });
  }

  protected submitOzonCredentials(event: Event): void {
    event.preventDefault();
    const form = event.target as HTMLFormElement;
    const clientId = form.elements.namedItem('ozonClientId') as HTMLInputElement;
    const apiKey = form.elements.namedItem('ozonApiKey') as HTMLInputElement;
    const performance = form.elements.namedItem('ozonPerformanceKey') as HTMLInputElement;
    this.saveOzonCredentials(clientId, apiKey, performance);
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
    this.ozonInputError.set(null);
    this.ozonConfirmDelete.set(false);
    if (!clientId || !apiKey) {
      this.ozonInputError.set('Укажите Client-Id и Api-Key');
      return;
    }

    this.ozonBusy.set(true);
    this.ozonLoadId++;
    const mutationId = ++this.ozonMutationId;
    this.api
      .saveOzonCredentials({ clientId, apiKey, performanceApiKey })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (status) => {
          if (mutationId !== this.ozonMutationId) {
            return;
          }

          this.ozonBusy.set(false);
          this.ozonStatus.set(status);
          clientIdInput.value = '';
          apiKeyInput.value = '';
          performanceInput.value = '';
          this.ozonNotice.set('Ключи Ozon сохранены');
          this.loadSync('ozon');
        },
        error: (failure: unknown) => {
          if (mutationId !== this.ozonMutationId) {
            return;
          }

          this.ozonBusy.set(false);
          this.ozonError.set(problemTitle(failure));
        },
      });
  }

  protected confirmOzonDelete(): void {
    this.ozonConfirmDelete.set(true);
    this.focusAfterRender('ozonConfirm');
  }

  protected cancelOzonDelete(): void {
    this.ozonConfirmDelete.set(false);
    this.focusAfterRender('ozonDelete');
  }

  protected deleteOzonCredentials(): void {
    if (this.ozonBusy()) {
      return;
    }

    this.ozonBusy.set(true);
    this.ozonNotice.set(null);
    this.ozonError.set(null);
    this.ozonLoadId++;
    const mutationId = ++this.ozonMutationId;
    this.api
      .deleteOzonCredentials()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          if (mutationId !== this.ozonMutationId) {
            return;
          }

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
          this.focusAfterRender('ozonClient');
        },
        error: (failure: unknown) => {
          if (mutationId !== this.ozonMutationId) {
            return;
          }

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

  protected triggerLabel(trigger: 'manual' | 'scheduled'): string {
    return trigger === 'manual' ? 'вручную' : 'по расписанию';
  }

  protected durationLabel(ms: number | null): string {
    return formatSyncDuration(ms);
  }

  protected loadAlerts(): void {
    const requestId = ++this.alertsRequestId;
    this.alertsLoading.set(true);
    this.alertsError.set(null);
    this.alertsApi
      .listRules()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (rules) => {
          if (requestId !== this.alertsRequestId) {
            return;
          }

          this.alertRules.set(rules);
          this.alertsLoading.set(false);
        },
        error: (failure: unknown) => {
          if (requestId !== this.alertsRequestId) {
            return;
          }

          this.alertsLoading.set(false);
          this.alertsError.set(problemTitle(failure));
        },
      });
  }

  protected loadAlertEvents(): void {
    const requestId = ++this.eventsRequestId;
    this.eventsLoading.set(true);
    this.eventsError.set(null);
    this.alertsApi
      .listEvents(ALERT_EVENTS_LIMIT)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (events) => {
          if (requestId !== this.eventsRequestId) {
            return;
          }

          this.alertEvents.set(events);
          this.eventsLoading.set(false);
        },
        error: (failure: unknown) => {
          if (requestId !== this.eventsRequestId) {
            return;
          }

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
    this.clearAlertFieldError('threshold');
  }

  protected onAlertNameInput(event: Event): void {
    this.alertFormName.set((event.target as HTMLInputElement).value);
    this.clearAlertFieldError('name');
  }

  protected onAlertMarketplaceChange(event: Event): void {
    const value = (event.target as HTMLSelectElement).value;
    this.alertFormMarketplace.set(value === 'wb' || value === 'ozon' ? value : '');
  }

  protected onAlertThresholdInput(event: Event): void {
    this.alertFormThreshold.set((event.target as HTMLInputElement).value);
    this.clearAlertFieldError('threshold');
  }

  protected onAlertWindowInput(event: Event): void {
    this.alertFormWindowDays.set((event.target as HTMLInputElement).value);
    this.clearAlertFieldError('windowDays');
  }

  protected onAlertCooldownInput(event: Event): void {
    this.alertFormCooldownMinutes.set((event.target as HTMLInputElement).value);
    this.clearAlertFieldError('cooldownMinutes');
  }

  protected onAlertChatIdInput(event: Event): void {
    this.alertFormChatId.set((event.target as HTMLInputElement).value);
    this.clearAlertFieldError('chatId');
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
    this.alertFieldErrors.set({});
    this.alertFormNotice.set(null);
    this.alertsActionError.set(null);
    this.focusAfterRender('alertType');
  }

  protected cancelAlertEdit(): void {
    this.alertFormError.set(null);
    this.alertFieldErrors.set({});
    this.alertFormNotice.set(null);
    this.resetAlertForm();
    this.focusAfterRender('alertSubmit');
  }

  protected saveAlertRule(): void {
    if (this.alertsBusy()) {
      return;
    }

    const errors: Partial<Record<AlertFormField, string>> = {};
    const name = this.alertFormName().trim();
    if (name.length > 128) {
      errors.name = 'Слишком длинное название правила';
    }

    const threshold = parseThreshold(this.alertFormThreshold());
    if (threshold === null) {
      errors.threshold = 'Укажите корректный порог (не более 2 знаков после запятой)';
    }

    const windowDays = parseInteger(this.alertFormWindowDays());
    if (windowDays === null || windowDays < 1 || windowDays > 90) {
      errors.windowDays = 'Период наблюдения должен быть от 1 до 90 дней';
    }

    const cooldownMinutes = parseInteger(this.alertFormCooldownMinutes());
    if (cooldownMinutes === null || cooldownMinutes < 0 || cooldownMinutes > 43200) {
      errors.cooldownMinutes = 'Интервал между повторами должен быть от 0 до 43200 минут';
    }

    const chatIdRaw = this.alertFormChatId().trim();
    let chatId: number | null = null;
    if (chatIdRaw) {
      const parsedChatId = parseInteger(chatIdRaw);
      if (parsedChatId === null || parsedChatId <= 0) {
        errors.chatId = 'Некорректный ID чата получателя';
      } else {
        chatId = parsedChatId;
      }
    }

    if (Object.keys(errors).length > 0) {
      this.alertFieldErrors.set(errors);
      this.alertFormError.set(null);
      this.alertFormNotice.set(null);
      return;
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
      threshold: threshold as number,
      windowDays: windowDays as number,
      cooldownMinutes: cooldownMinutes as number,
      chatId,
    };
    this.alertsBusy.set('save-rule');
    this.alertFormError.set(null);
    this.alertFieldErrors.set({});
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

  protected requestDeleteAlertRule(rule: AlertRule): void {
    this.deletingRuleId.set(rule.id);
    this.focusAlertRuleAction(rule.id, '.alert-confirm-delete');
  }

  protected cancelDeleteAlertRule(rule: AlertRule): void {
    this.deletingRuleId.set(null);
    this.focusAlertRuleAction(rule.id, '.alert-delete-trigger');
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
          this.focusAfterRender('alertsCard');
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

    return 'Все маркетплейсы';
  }

  protected eventSeverityLabel(severity: string): string {
    return severity === 'critical' ? 'Критично' : 'Предупреждение';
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
    this.alertFieldErrors.set({});
  }

  private clearAlertFieldError(field: AlertFormField): void {
    const errors = this.alertFieldErrors();
    if (errors[field] !== undefined) {
      const next = { ...errors };
      delete next[field];
      this.alertFieldErrors.set(next);
    }
  }

  private focusAfterRender(target: FocusTarget): void {
    afterNextRender(
      () => {
        const element = this.host.nativeElement.querySelector<HTMLElement>(FOCUS_SELECTORS[target]);
        element?.scrollIntoView?.({ block: 'center' });
        element?.focus();
      },
      { injector: this.injector },
    );
  }

  private focusAlertRuleAction(ruleId: string, actionSelector: string): void {
    afterNextRender(
      () => {
        const ruleElement = Array.from(
          this.host.nativeElement.querySelectorAll<HTMLElement>('.alert-rule'),
        ).find((element) => element.getAttribute('data-rule-id') === ruleId);
        const element = ruleElement?.querySelector<HTMLElement>(actionSelector) ?? null;
        element?.scrollIntoView?.({ block: 'center' });
        element?.focus();
      },
      { injector: this.injector },
    );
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
