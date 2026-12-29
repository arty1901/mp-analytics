import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { firstValueFrom } from 'rxjs';
import type { MeResponse, WorkspaceMembership } from '../api/api.models';
import { TokenStore } from '../auth/token-store';
import { PREFERENCES_STORAGE_KEY, PreferencesService } from '../preferences/preferences.service';
import { SavedViewsService, savedViewsStorageKey } from '../saved-views/saved-views.service';
import { WorkspaceService, workspaceStorageKey } from './workspace.service';
import { WorkspaceStore } from './workspace-store';

const MEMBERSHIPS: WorkspaceMembership[] = [
  { workspaceId: 'ws-1', name: 'Основное', role: 'owner' },
  { workspaceId: 'ws-2', name: 'Магазин', role: 'editor' },
];

const ME: MeResponse = {
  id: 'u1',
  username: 'dev',
  telegramUserId: 42,
  workspaces: MEMBERSHIPS,
};

describe('WorkspaceService', () => {
  let http: HttpTestingController;
  let store: WorkspaceStore;
  let service: WorkspaceService;
  let preferences: PreferencesService;
  let savedViews: SavedViewsService;

  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
    store = TestBed.inject(WorkspaceStore);
    service = TestBed.inject(WorkspaceService);
    preferences = TestBed.inject(PreferencesService);
    savedViews = TestBed.inject(SavedViewsService);
    TestBed.inject(TokenStore).setSession({
      accessToken: 'token',
      expiresAt: new Date(Date.now() + 60 * 60 * 1000).toISOString(),
      user: { id: 'u1', username: 'dev', telegramUserId: 42 },
    });
  });

  afterEach(() => {
    http.verify();
    localStorage.clear();
  });

  async function loadWorkspace(): Promise<void> {
    const loaded = firstValueFrom(service.ensureLoaded());
    http.expectOne('/api/v1/me').flush(ME);
    await expect(loaded).resolves.toBe(true);
  }

  it('loads /me, selects the first workspace and persists the selection', async () => {
    await loadWorkspace();

    expect(store.memberships()).toEqual(MEMBERSHIPS);
    expect(store.currentWorkspaceId()).toBe('ws-1');
    expect(store.role()).toBe('owner');
    expect(store.canEdit()).toBe(true);
    expect(store.canManageMembers()).toBe(true);
    expect(store.isOwner()).toBe(true);
    expect(localStorage.getItem(workspaceStorageKey('u1'))).toBe('ws-1');
  });

  it('restores a stored workspace selection and scopes preferences and saved views', async () => {
    localStorage.setItem(workspaceStorageKey('u1'), 'ws-2');
    await loadWorkspace();
    expect(store.currentWorkspaceId()).toBe('ws-2');
    expect(store.role()).toBe('editor');
    expect(store.isOwner()).toBe(false);

    savedViews.create({
      name: 'GMV магазина',
      section: 'overview',
      route: '/overview',
      queryParams: {},
      periodMode: 'relative',
      favorites: false,
    });
    expect(localStorage.getItem(savedViewsStorageKey('u1:ws-2'))).toContain('GMV магазина');
    expect(localStorage.getItem(savedViewsStorageKey('u1'))).toBeNull();

    preferences.update({ theme: 'dark' });
    expect(localStorage.getItem(`${PREFERENCES_STORAGE_KEY}.ws-2`)).toContain('"dark"');

    expect(service.selectWorkspace('ws-1')).toBe(true);
    expect(store.currentWorkspaceId()).toBe('ws-1');
    expect(localStorage.getItem(workspaceStorageKey('u1'))).toBe('ws-1');
    expect(savedViews.views()).toEqual([]);
    expect(preferences.theme()).toBe('system');

    savedViews.create({
      name: 'GMV основного',
      section: 'overview',
      route: '/overview',
      queryParams: {},
      periodMode: 'relative',
      favorites: false,
    });
    expect(savedViews.views()[0]?.name).toBe('GMV основного');

    expect(service.selectWorkspace('ws-2')).toBe(true);
    expect(savedViews.views()[0]?.name).toBe('GMV магазина');
    expect(service.selectWorkspace('missing')).toBe(false);
    expect(store.currentWorkspaceId()).toBe('ws-2');
  });

  it('creates, renames and deletes workspaces through the API', async () => {
    await loadWorkspace();

    const createPromise = firstValueFrom(service.createWorkspace(' Новый кабинет '));
    const createRequest = http.expectOne('/api/v1/workspaces');
    expect(createRequest.request.method).toBe('POST');
    expect(createRequest.request.body).toEqual({ name: 'Новый кабинет' });
    createRequest.flush({
      id: 'ws-3',
      name: 'Новый кабинет',
      role: 'owner',
      createdAt: '2026-12-29T10:00:00Z',
      updatedAt: '2026-12-29T10:00:00Z',
    });
    await createPromise;

    expect(store.currentWorkspaceId()).toBe('ws-3');
    expect(store.memberships().map((item) => item.workspaceId)).toEqual(['ws-1', 'ws-2', 'ws-3']);
    expect(localStorage.getItem(workspaceStorageKey('u1'))).toBe('ws-3');

    const renamePromise = firstValueFrom(service.renameWorkspace('ws-3', 'Переименованный'));
    const renameRequest = http.expectOne('/api/v1/workspaces/ws-3');
    expect(renameRequest.request.method).toBe('PATCH');
    expect(renameRequest.request.body).toEqual({ name: 'Переименованный' });
    renameRequest.flush({
      id: 'ws-3',
      name: 'Переименованный',
      role: 'owner',
      createdAt: '2026-12-29T10:00:00Z',
      updatedAt: '2026-12-29T10:05:00Z',
    });
    await renamePromise;
    expect(store.currentMembership()?.name).toBe('Переименованный');

    const deletePromise = firstValueFrom(service.deleteWorkspace('ws-3', 'Переименованный'));
    const deleteRequest = http.expectOne('/api/v1/workspaces/ws-3');
    expect(deleteRequest.request.method).toBe('DELETE');
    expect(deleteRequest.request.body).toEqual({ confirmation: 'Переименованный' });
    deleteRequest.flush(null);
    await deletePromise;

    expect(store.memberships().map((item) => item.workspaceId)).toEqual(['ws-1', 'ws-2']);
    expect(store.currentWorkspaceId()).toBe('ws-1');
    expect(localStorage.getItem(workspaceStorageKey('u1'))).toBe('ws-1');
  });

  it('manages members and ownership through the API', async () => {
    await loadWorkspace();

    const membersPromise = firstValueFrom(service.loadMembers('ws-1'));
    http.expectOne('/api/v1/workspaces/ws-1/members').flush([
      {
        userId: 'u1',
        username: 'dev',
        role: 'owner',
        isActive: true,
        joinedAt: '2026-12-29T10:00:00Z',
      },
    ]);
    expect((await membersPromise)[0]?.username).toBe('dev');

    const addPromise = firstValueFrom(service.addMember('ws-1', ' alice ', 'editor'));
    const addRequest = http.expectOne('/api/v1/workspaces/ws-1/members');
    expect(addRequest.request.method).toBe('POST');
    expect(addRequest.request.body).toEqual({ username: 'alice', role: 'editor' });
    addRequest.flush(null);
    await addPromise;

    const rolePromise = firstValueFrom(service.changeMemberRole('ws-1', 'u2', 'admin'));
    const roleRequest = http.expectOne('/api/v1/workspaces/ws-1/members/u2');
    expect(roleRequest.request.method).toBe('PATCH');
    expect(roleRequest.request.body).toEqual({ role: 'admin' });
    roleRequest.flush(null);
    await rolePromise;

    const removePromise = firstValueFrom(service.removeMember('ws-1', 'u2'));
    const removeRequest = http.expectOne('/api/v1/workspaces/ws-1/members/u2');
    expect(removeRequest.request.method).toBe('DELETE');
    removeRequest.flush(null);
    await removePromise;

    const transferPromise = firstValueFrom(service.transferOwnership('ws-1', 'u2'));
    const transferRequest = http.expectOne('/api/v1/workspaces/ws-1/transfer-ownership');
    expect(transferRequest.request.method).toBe('POST');
    expect(transferRequest.request.body).toEqual({ userId: 'u2' });
    transferRequest.flush(null);
    await transferPromise;
    expect(store.role()).toBe('admin');
  });

  it('leaves a workspace and switches to the remaining membership', async () => {
    await loadWorkspace();

    const leavePromise = firstValueFrom(service.leaveWorkspace('ws-1'));
    const leaveRequest = http.expectOne('/api/v1/workspaces/ws-1/leave');
    expect(leaveRequest.request.method).toBe('POST');
    leaveRequest.flush(null);
    await leavePromise;

    expect(store.memberships().map((item) => item.workspaceId)).toEqual(['ws-2']);
    expect(store.currentWorkspaceId()).toBe('ws-2');
  });
});
