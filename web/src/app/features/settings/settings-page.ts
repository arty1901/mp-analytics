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
  SyncBlock,
  SyncRunType,
  SyncStatusResponse,
  WbTokenStatus,
  WorkspaceMember,
  WorkspaceRole,
} from '../../core/api/api.models';
import { AlertsApi } from '../../core/api/alerts-api.service';
import { SettingsApi } from '../../core/api/settings-api.service';
import { TokenStore } from '../../core/auth/token-store';
import { PAGE_RELOAD } from '../../core/workspace/page-reload';
import { WorkspaceService } from '../../core/workspace/workspace.service';
import { WorkspaceStore } from '../../core/workspace/workspace-store';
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

function workspaceRoleLabel(role: WorkspaceRole): string {
  switch (role) {
    case 'owner':
      return 'Владелец';
    case 'admin':
      return 'Администратор';
    case 'editor':
      return 'Редактор';
    case 'viewer':
      return 'Наблюдатель';
  }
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
  private readonly workspace = inject(WorkspaceService);
  private readonly reloadPage = inject(PAGE_RELOAD);
  protected readonly workspaceStore = inject(WorkspaceStore);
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
  private workspaceMembersRequestId = 0;
  private destroyed = false;

  protected readonly username = computed(() => this.tokens.user()?.username ?? '');
  protected readonly currentUserId = computed(() => this.tokens.user()?.id ?? '');
  protected readonly currentWorkspace = this.workspaceStore.currentMembership;
  protected readonly currentWorkspaceRole = this.workspaceStore.role;
  protected readonly canManageWorkspace = this.workspaceStore.canManageMembers;
  protected readonly canEditWorkspace = this.workspaceStore.canEdit;
  protected readonly isWorkspaceOwner = this.workspaceStore.isOwner;
  protected readonly workspaceRoleLabel = workspaceRoleLabel;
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
  protected readonly selectedBlocks = signal<Record<MarketplaceValue, string[]>>({
    wb: [],
    ozon: [],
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

  protected readonly workspaceMembers = signal<WorkspaceMember[]>([]);
  protected readonly workspaceMembersLoading = signal(false);
  protected readonly workspaceMembersError = signal<string | null>(null);
  protected readonly workspaceBusy = signal<string | null>(null);
  protected readonly workspaceActionError = signal<string | null>(null);
  protected readonly workspaceNotice = signal<string | null>(null);
  protected readonly workspaceRenameName = signal('');
  protected readonly workspaceCreateName = signal('');
  protected readonly addMemberUsername = signal('');
  protected readonly addMemberRole = signal<WorkspaceRole>('editor');
  protected readonly deleteWorkspaceConfirmation = signal('');
  protected readonly memberRoleOptions = computed<WorkspaceRole[]>(() =>
    this.isWorkspaceOwner() ? ['viewer', 'editor', 'admin'] : ['viewer', 'editor'],
  );
  protected readonly canDeleteCurrentWorkspace = computed(
    () =>
      this.isWorkspaceOwner() &&
      this.deleteWorkspaceConfirmation().trim() === (this.currentWorkspace()?.name ?? ''),
  );

  constructor() {
    const initialSection = this.route.snapshot.queryParamMap.get('section');
    this.activeSection.set(isSettingsSectionId(initialSection) ? initialSection : 'appearance');
    this.route.queryParamMap.pipe(takeUntilDestroyed(this.destroyRef)).subscribe((params) => {
      const section = params.get('section');
      const resolved = isSettingsSectionId(section) ? section : 'appearance';
      this.activeSection.set(resolved);
      if (resolved === 'workspace') {
        this.loadWorkspaceMembers();
      }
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
    if (section === 'workspace') {
      this.loadWorkspaceMembers();
    }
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

  protected loadWorkspaceMembers(): void {
    const workspaceId = this.workspaceStore.currentWorkspaceId();
    if (!workspaceId) {
      this.workspaceMembers.set([]);
      return;
    }
    const requestId = ++this.workspaceMembersRequestId;
    this.workspaceMembersLoading.set(true);
    this.workspaceMembersError.set(null);
    if (!this.workspaceRenameName()) {
      this.workspaceRenameName.set(this.currentWorkspace()?.name ?? '');
    }
    this.workspace
      .loadMembers(workspaceId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (members) => {
          if (requestId !== this.workspaceMembersRequestId) {
            return;
          }
          this.workspaceMembers.set(members);
          this.workspaceMembersLoading.set(false);
        },
        error: (failure: unknown) => {
          if (requestId !== this.workspaceMembersRequestId) {
            return;
          }
          this.workspaceMembersLoading.set(false);
          this.workspaceMembersError.set(problemTitle(failure));
        },
      });
  }

  protected onWorkspaceRenameInput(event: Event): void {
    this.workspaceRenameName.set((event.target as HTMLInputElement).value);
    this.workspaceActionError.set(null);
  }

  protected renameWorkspace(event: Event): void {
    event.preventDefault();
    const workspaceId = this.workspaceStore.currentWorkspaceId();
    if (!workspaceId || this.workspaceBusy()) {
      return;
    }
    const name = this.workspaceRenameName().trim();
    if (!name) {
      this.workspaceActionError.set('Введите название рабочего пространства.');
      return;
    }
    this.workspaceBusy.set('rename');
    this.workspaceActionError.set(null);
    this.workspaceNotice.set(null);
    this.workspace.renameWorkspace(workspaceId, name).subscribe({
      next: (response) => {
        this.workspaceBusy.set(null);
        this.workspaceRenameName.set(response.name);
        this.workspaceNotice.set('Название изменено.');
      },
      error: (failure: unknown) => {
        this.workspaceBusy.set(null);
        this.workspaceActionError.set(problemTitle(failure));
      },
    });
  }

  protected onWorkspaceCreateInput(event: Event): void {
    this.workspaceCreateName.set((event.target as HTMLInputElement).value);
    this.workspaceActionError.set(null);
  }

  protected createWorkspace(event: Event): void {
    event.preventDefault();
    if (this.workspaceBusy()) {
      return;
    }
    const name = this.workspaceCreateName().trim();
    if (!name) {
      this.workspaceActionError.set('Введите название рабочего пространства.');
      return;
    }
    this.workspaceBusy.set('create');
    this.workspaceActionError.set(null);
    this.workspaceNotice.set(null);
    this.workspace.createWorkspace(name).subscribe({
      next: () => {
        this.workspaceBusy.set(null);
        this.workspaceCreateName.set('');
        this.workspaceNotice.set('Рабочее пространство создано и выбрано.');
        this.workspaceRenameName.set(this.currentWorkspace()?.name ?? '');
        this.loadWorkspaceMembers();
      },
      error: (failure: unknown) => {
        this.workspaceBusy.set(null);
        this.workspaceActionError.set(problemTitle(failure));
      },
    });
  }

  protected onAddMemberUsernameInput(event: Event): void {
    this.addMemberUsername.set((event.target as HTMLInputElement).value);
    this.workspaceActionError.set(null);
  }

  protected onAddMemberRoleChange(event: Event): void {
    const value = (event.target as HTMLSelectElement).value as WorkspaceRole;
    this.addMemberRole.set(value);
  }

  protected addMember(event: Event): void {
    event.preventDefault();
    const workspaceId = this.workspaceStore.currentWorkspaceId();
    if (!workspaceId || this.workspaceBusy()) {
      return;
    }
    const username = this.addMemberUsername().trim();
    if (!username) {
      this.workspaceActionError.set('Укажите username участника.');
      return;
    }
    this.workspaceBusy.set('add-member');
    this.workspaceActionError.set(null);
    this.workspaceNotice.set(null);
    this.workspace.addMember(workspaceId, username, this.addMemberRole()).subscribe({
      next: () => {
        this.workspaceBusy.set(null);
        this.addMemberUsername.set('');
        this.workspaceNotice.set('Участник добавлен.');
        this.loadWorkspaceMembers();
      },
      error: (failure: unknown) => {
        this.workspaceBusy.set(null);
        this.workspaceActionError.set(problemTitle(failure));
      },
    });
  }

  protected changeMemberRole(member: WorkspaceMember, event: Event): void {
    const workspaceId = this.workspaceStore.currentWorkspaceId();
    const role = (event.target as HTMLSelectElement).value as WorkspaceRole;
    if (!workspaceId || this.workspaceBusy() || role === member.role) {
      return;
    }
    this.workspaceBusy.set(`role:${member.userId}`);
    this.workspaceActionError.set(null);
    this.workspaceNotice.set(null);
    this.workspace.changeMemberRole(workspaceId, member.userId, role).subscribe({
      next: () => {
        this.workspaceBusy.set(null);
        this.workspaceNotice.set('Роль участника изменена.');
        this.loadWorkspaceMembers();
      },
      error: (failure: unknown) => {
        this.workspaceBusy.set(null);
        this.workspaceActionError.set(problemTitle(failure));
        this.loadWorkspaceMembers();
      },
    });
  }

  protected removeMember(member: WorkspaceMember): void {
    const workspaceId = this.workspaceStore.currentWorkspaceId();
    if (!workspaceId || this.workspaceBusy()) {
      return;
    }
    this.workspaceBusy.set(`remove:${member.userId}`);
    this.workspaceActionError.set(null);
    this.workspaceNotice.set(null);
    this.workspace.removeMember(workspaceId, member.userId).subscribe({
      next: () => {
        this.workspaceBusy.set(null);
        this.workspaceNotice.set('Участник удалён из пространства.');
        this.loadWorkspaceMembers();
      },
      error: (failure: unknown) => {
        this.workspaceBusy.set(null);
        this.workspaceActionError.set(problemTitle(failure));
      },
    });
  }

  protected transferOwnership(member: WorkspaceMember): void {
    const workspaceId = this.workspaceStore.currentWorkspaceId();
    if (!workspaceId || this.workspaceBusy()) {
      return;
    }
    this.workspaceBusy.set(`transfer:${member.userId}`);
    this.workspaceActionError.set(null);
    this.workspaceNotice.set(null);
    this.workspace.transferOwnership(workspaceId, member.userId).subscribe({
      next: () => {
        this.workspaceBusy.set(null);
        this.workspaceNotice.set('Владение передано участнику.');
        this.loadWorkspaceMembers();
      },
      error: (failure: unknown) => {
        this.workspaceBusy.set(null);
        this.workspaceActionError.set(problemTitle(failure));
      },
    });
  }

  protected leaveCurrentWorkspace(): void {
    const workspaceId = this.workspaceStore.currentWorkspaceId();
    if (!workspaceId || this.workspaceBusy()) {
      return;
    }
    this.workspaceBusy.set('leave');
    this.workspaceActionError.set(null);
    this.workspaceNotice.set(null);
    this.workspace.leaveWorkspace(workspaceId).subscribe({
      next: () => {
        this.workspaceBusy.set(null);
        this.workspaceNotice.set('Вы вышли из рабочего пространства.');
        this.reloadAfterWorkspaceChange();
      },
      error: (failure: unknown) => {
        this.workspaceBusy.set(null);
        this.workspaceActionError.set(problemTitle(failure));
      },
    });
  }

  protected onDeleteWorkspaceConfirmationInput(event: Event): void {
    this.deleteWorkspaceConfirmation.set((event.target as HTMLInputElement).value);
    this.workspaceActionError.set(null);
  }

  protected deleteWorkspace(event: Event): void {
    event.preventDefault();
    const workspaceId = this.workspaceStore.currentWorkspaceId();
    if (!workspaceId || !this.canDeleteCurrentWorkspace() || this.workspaceBusy()) {
      return;
    }
    this.workspaceBusy.set('delete');
    this.workspaceActionError.set(null);
    this.workspaceNotice.set(null);
    this.workspace
      .deleteWorkspace(workspaceId, this.deleteWorkspaceConfirmation().trim())
      .subscribe({
        next: () => {
          this.workspaceBusy.set(null);
          this.workspaceNotice.set('Рабочее пространство удаляется.');
          this.reloadAfterWorkspaceChange();
        },
        error: (failure: unknown) => {
          this.workspaceBusy.set(null);
          this.workspaceActionError.set(problemTitle(failure));
        },
      });
  }

  private reloadAfterWorkspaceChange(): void {
    this.reloadPage();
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
    if (this.wbBusy() || !this.canManageWorkspace()) {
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
    if (this.wbBusy() || !this.canManageWorkspace()) {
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
    if (this.ozonBusy() || !this.canManageWorkspace()) {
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
    if (this.ozonBusy() || !this.canManageWorkspace()) {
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
    if (state.starting !== null || !this.canStartSync(state) || !this.canEditWorkspace()) {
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

  protected startSelectedSync(marketplace: MarketplaceValue): void {
    const state = this.sync()[marketplace];
    if (
      state.starting !== null ||
      !this.canStartSync(state) ||
      !this.canEditWorkspace() ||
      this.selectedBlocks()[marketplace].length === 0
    ) {
      return;
    }

    const blocks = this.selectedBlocks()[marketplace];
    this.patchSync(marketplace, { starting: 'selected', error: null });
    this.api
      .startSelectedSync(blocks, marketplace)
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

  protected selectedBlockCount(marketplace: MarketplaceValue): number {
    return this.selectedBlocks()[marketplace].length;
  }

  protected isBlockSelected(marketplace: MarketplaceValue, key: string): boolean {
    return this.selectedBlocks()[marketplace].includes(key);
  }

  protected toggleBlock(marketplace: MarketplaceValue, key: string, event: Event): void {
    const checked = (event.target as HTMLInputElement).checked;
    this.selectedBlocks.update((state) => {
      const current = state[marketplace];
      const next = checked
        ? [...current.filter((candidate) => candidate !== key), key]
        : current.filter((candidate) => candidate !== key);
      return { ...state, [marketplace]: next };
    });
  }

  protected canStartSelectedSync(state: SyncState, marketplace: MarketplaceValue): boolean {
    return (
      this.canStartSync(state) &&
      this.canEditWorkspace() &&
      this.selectedBlocks()[marketplace].length > 0
    );
  }

  protected syncBlockGroups(
    status: SyncStatusResponse,
  ): { section: string; blocks: SyncBlock[] }[] {
    const groups = new Map<string, SyncBlock[]>();
    for (const block of status.blocks ?? []) {
      const existing = groups.get(block.section);
      if (existing) {
        existing.push(block);
      } else {
        groups.set(block.section, [block]);
      }
    }
    return Array.from(groups, ([section, blocks]) => ({ section, blocks }));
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

  protected runTypeLabel(
    type: SyncRunType,
    blocks: string[] | null | undefined,
    marketplace: MarketplaceValue,
  ): string {
    if (type === 'full') {
      return 'полная';
    }
    if (type === 'orders_stocks') {
      return 'заказы и остатки';
    }
    const catalog = this.sync()[marketplace].status?.blocks ?? [];
    const titles = (blocks ?? []).map((key) => {
      const block = catalog.find((candidate) => candidate.key === key);
      return block ? `«${block.title}»` : key;
    });
    return titles.length > 0 ? `выборочная: ${titles.join(', ')}` : 'выборочная';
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
    if (this.alertsBusy() || !this.canEditWorkspace()) {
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
    if (this.alertsBusy() || !this.canEditWorkspace()) {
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
    if (this.alertsBusy() || !this.canEditWorkspace()) {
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
    if (this.alertsBusy() || !this.canEditWorkspace()) {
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
