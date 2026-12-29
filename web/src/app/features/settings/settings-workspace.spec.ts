import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { vi } from 'vitest';
import type { SyncStatusResponse, WorkspaceMember, WorkspaceRole } from '../../core/api/api.models';
import { TokenStore } from '../../core/auth/token-store';
import { PAGE_RELOAD } from '../../core/workspace/page-reload';
import { WorkspaceStore } from '../../core/workspace/workspace-store';
import { SettingsPage } from './settings-page';

function syncStatus(marketplace: 'wb' | 'ozon'): SyncStatusResponse {
  return {
    account: {
      id: `account-${marketplace}`,
      marketplace,
      isActive: true,
      hasCredentials: true,
    },
    activeRun: null,
    latestRun: null,
    lastSuccessfulFull: null,
    lastSuccessfulOrdersStocks: null,
    recentRuns: [],
    freshness: {
      productsUpdatedAt: null,
      pricesCapturedAt: null,
      stocksCapturedAt: null,
      ordersSyncedAt: null,
      salesSyncedAt: null,
      adsSyncedAt: null,
      funnelSyncedAt: null,
      reviewsSyncedAt: null,
      questionsSyncedAt: null,
      searchQueriesSyncedAt: null,
      financeSyncedAt: null,
      suppliesSyncedAt: null,
      competitorPricesSyncedAt: null,
    },
  };
}

function member(overrides: Partial<WorkspaceMember>): WorkspaceMember {
  return {
    userId: 'u1',
    username: 'dev',
    role: 'owner',
    isActive: true,
    joinedAt: '2026-12-29T10:00:00Z',
    ...overrides,
  };
}

describe('SettingsPage workspace management', () => {
  let http: HttpTestingController;
  let reload: ReturnType<typeof vi.fn>;
  let store: WorkspaceStore;

  function configure(role: WorkspaceRole, members: WorkspaceMember[]) {
    TestBed.resetTestingModule();
    localStorage.clear();
    const queryParamMap = convertToParamMap({ section: 'workspace' });
    reload = vi.fn();
    TestBed.configureTestingModule({
      imports: [SettingsPage],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        { provide: PAGE_RELOAD, useValue: reload },
        {
          provide: ActivatedRoute,
          useValue: { snapshot: { queryParamMap }, queryParamMap: of(queryParamMap) },
        },
      ],
    });
    http = TestBed.inject(HttpTestingController);
    TestBed.inject(TokenStore).setSession({
      accessToken: 'token',
      expiresAt: new Date(Date.now() + 60 * 60 * 1000).toISOString(),
      user: { id: 'u1', username: 'dev', telegramUserId: 42 },
    });
    store = TestBed.inject(WorkspaceStore);
    store.set([{ workspaceId: 'ws-1', name: 'Команда', role }], 'ws-1');
    const fixture = TestBed.createComponent(SettingsPage);
    fixture.detectChanges();
    flushInitial(members);
    fixture.detectChanges();
    return fixture;
  }

  function flushInitial(members: WorkspaceMember[]): void {
    http
      .expectOne('/api/v1/settings/wb/token')
      .flush({ configured: false, isActive: false, updatedAt: null });
    http.expectOne('/api/v1/settings/ozon/credentials').flush({
      configured: false,
      isActive: false,
      hasPerformanceKey: false,
      updatedAt: null,
    });
    http
      .expectOne(
        (request) =>
          request.url === '/api/v1/sync/status' && request.params.get('marketplace') === 'wb',
      )
      .flush(syncStatus('wb'));
    http
      .expectOne(
        (request) =>
          request.url === '/api/v1/sync/status' && request.params.get('marketplace') === 'ozon',
      )
      .flush(syncStatus('ozon'));
    http.expectOne('/api/v1/alerts/rules').flush([]);
    http
      .expectOne(
        (request) =>
          request.url === '/api/v1/alerts/events' && request.params.get('limit') === '20',
      )
      .flush([]);
    http.expectOne('/api/v1/workspaces/ws-1/members').flush(members);
  }

  function flushMembersReload(members: WorkspaceMember[]): void {
    http.expectOne('/api/v1/workspaces/ws-1/members').flush(members);
  }

  afterEach(() => {
    http.verify();
    localStorage.clear();
  });

  it('lets an owner rename, invite, change roles, transfer and delete the workspace', () => {
    const owner = member({ userId: 'u1', username: 'dev', role: 'owner' });
    const alice = member({ userId: 'u2', username: 'alice', role: 'editor' });
    const members = [owner, alice];
    const fixture = configure('owner', members);
    const element = fixture.nativeElement as HTMLElement;

    expect(element.querySelector<HTMLInputElement>('#wb-token-input')?.disabled).toBe(false);
    expect(element.querySelector('.workspace-members-card')?.textContent).toContain('alice');
    const aliceRoleSelect = element.querySelector<HTMLSelectElement>(
      '.workspace-member-row[data-user-id="u2"] select',
    )!;
    expect(aliceRoleSelect.value).toBe('editor');
    const addRoleSelect = element.querySelector<HTMLSelectElement>('#workspace-add-member-role')!;
    expect(addRoleSelect.value).toBe('editor');

    const renameInput = element.querySelector<HTMLInputElement>('#workspace-rename-input')!;
    renameInput.value = 'Новое имя';
    renameInput.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    const workspaceForm = renameInput.closest('form')!;
    workspaceForm.dispatchEvent(new Event('submit', { cancelable: true }));
    const renameRequest = http.expectOne('/api/v1/workspaces/ws-1');
    expect(renameRequest.request.method).toBe('PATCH');
    expect(renameRequest.request.body).toEqual({ name: 'Новое имя' });
    renameRequest.flush({
      id: 'ws-1',
      name: 'Новое имя',
      role: 'owner',
      createdAt: '2026-12-29T10:00:00Z',
      updatedAt: '2026-12-29T11:00:00Z',
    });
    fixture.detectChanges();
    expect(store.currentMembership()?.name).toBe('Новое имя');
    expect(element.textContent).toContain('Название изменено.');

    const addInput = element.querySelector<HTMLInputElement>('#workspace-add-member-username')!;
    addInput.value = 'bob';
    addInput.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    addInput.closest('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    const addRequest = http.expectOne('/api/v1/workspaces/ws-1/members');
    expect(addRequest.request.method).toBe('POST');
    expect(addRequest.request.body).toEqual({ username: 'bob', role: 'editor' });
    addRequest.flush(null);
    flushMembersReload([...members, member({ userId: 'u3', username: 'bob', role: 'editor' })]);
    fixture.detectChanges();

    const aliceRow = element.querySelector<HTMLElement>(
      '.workspace-member-row[data-user-id="u2"]',
    )!;
    const roleSelect = aliceRow.querySelector<HTMLSelectElement>('select')!;
    roleSelect.value = 'admin';
    roleSelect.dispatchEvent(new Event('change'));
    const roleRequest = http.expectOne('/api/v1/workspaces/ws-1/members/u2');
    expect(roleRequest.request.method).toBe('PATCH');
    expect(roleRequest.request.body).toEqual({ role: 'admin' });
    roleRequest.flush(null);
    flushMembersReload([
      owner,
      member({ userId: 'u2', username: 'alice', role: 'admin' }),
      member({ userId: 'u3', username: 'bob', role: 'editor' }),
    ]);
    fixture.detectChanges();

    const bobRow = element.querySelector<HTMLElement>('.workspace-member-row[data-user-id="u3"]')!;
    const removeButton = Array.from(bobRow.querySelectorAll<HTMLButtonElement>('button')).find(
      (button) => button.textContent?.trim() === 'Удалить',
    )!;
    removeButton.click();
    const removeRequest = http.expectOne('/api/v1/workspaces/ws-1/members/u3');
    expect(removeRequest.request.method).toBe('DELETE');
    removeRequest.flush(null);
    flushMembersReload([owner, member({ userId: 'u2', username: 'alice', role: 'admin' })]);
    fixture.detectChanges();

    const deleteInput = element.querySelector<HTMLInputElement>('#workspace-delete-confirmation')!;
    const deleteButton = deleteInput
      .closest('form')!
      .querySelector<HTMLButtonElement>('button[type="submit"]')!;
    expect(deleteButton.disabled).toBe(true);
    deleteInput.value = 'Новое имя';
    deleteInput.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    expect(deleteButton.disabled).toBe(false);
    deleteButton.click();
    const deleteRequest = http.expectOne('/api/v1/workspaces/ws-1');
    expect(deleteRequest.request.method).toBe('DELETE');
    expect(deleteRequest.request.body).toEqual({ confirmation: 'Новое имя' });
    deleteRequest.flush(null);
    expect(reload).toHaveBeenCalledTimes(1);
    fixture.destroy();
  });

  it('lets an owner transfer ownership and leave', () => {
    const owner = member({ userId: 'u1', username: 'dev', role: 'owner' });
    const alice = member({ userId: 'u2', username: 'alice', role: 'editor' });
    const fixture = configure('owner', [owner, alice]);
    const element = fixture.nativeElement as HTMLElement;

    const aliceRow = element.querySelector<HTMLElement>(
      '.workspace-member-row[data-user-id="u2"]',
    )!;
    const transferButton = Array.from(aliceRow.querySelectorAll<HTMLButtonElement>('button')).find(
      (button) => button.textContent?.trim() === 'Передать владение',
    )!;
    transferButton.click();
    const transferRequest = http.expectOne('/api/v1/workspaces/ws-1/transfer-ownership');
    expect(transferRequest.request.method).toBe('POST');
    expect(transferRequest.request.body).toEqual({ userId: 'u2' });
    transferRequest.flush(null);
    flushMembersReload([
      member({ userId: 'u1', username: 'dev', role: 'admin' }),
      member({ userId: 'u2', username: 'alice', role: 'owner' }),
    ]);
    fixture.detectChanges();
    expect(store.role()).toBe('admin');

    const leaveButton = Array.from(
      element.querySelectorAll<HTMLButtonElement>('.workspace-actions button'),
    ).find((button) => button.textContent?.trim() === 'Покинуть пространство')!;
    leaveButton.click();
    const leaveRequest = http.expectOne('/api/v1/workspaces/ws-1/leave');
    expect(leaveRequest.request.method).toBe('POST');
    leaveRequest.flush(null);
    expect(reload).toHaveBeenCalledTimes(1);
    fixture.destroy();
  });

  it('shows read-only connection, sync and member controls to a viewer', () => {
    const fixture = configure('viewer', [
      member({ userId: 'u1', username: 'dev', role: 'viewer' }),
      member({ userId: 'u2', username: 'alice', role: 'owner' }),
    ]);
    const element = fixture.nativeElement as HTMLElement;

    expect(element.textContent).toContain(
      'Изменять подключения Wildberries и Ozon могут только Владелец и Администратор',
    );
    expect(element.querySelector<HTMLInputElement>('#wb-token-input')?.disabled).toBe(true);
    expect(element.querySelector<HTMLInputElement>('#ozon-client-id')?.disabled).toBe(true);
    expect(element.querySelector('.workspace-create-form')).toBeNull();
    expect(element.querySelector('#workspace-add-member-username')).toBeNull();
    expect(element.querySelector('#workspace-delete-confirmation')).toBeNull();
    expect(element.querySelector('.workspace-member-row[data-user-id="u1"] select')).toBeNull();
    expect(
      element.querySelector('.workspace-member-row[data-user-id="u1"]')?.textContent,
    ).toContain('Наблюдатель');
    const syncButtons = Array.from(
      element.querySelectorAll<HTMLButtonElement>('.sync-card mat-card-actions button'),
    );
    expect(syncButtons.length).toBeGreaterThan(0);
    expect(syncButtons.every((button) => button.disabled)).toBe(true);
    expect(element.textContent).toContain(
      'Создавать и изменять правила алертов могут Редактор, Администратор и Владелец',
    );
    fixture.destroy();
  });
});
