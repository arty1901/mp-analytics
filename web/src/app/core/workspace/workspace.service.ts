import { Injectable, inject } from '@angular/core';
import { Observable, catchError, finalize, map, of, shareReplay, tap, throwError } from 'rxjs';
import type {
  MeResponse,
  WorkspaceMember,
  WorkspaceMembership,
  WorkspaceResponse,
  WorkspaceRole,
} from '../api/api.models';
import { WorkspaceApi } from '../api/workspace-api.service';
import { TokenStore } from '../auth/token-store';
import { PreferencesService } from '../preferences/preferences.service';
import { SavedViewsService } from '../saved-views/saved-views.service';
import { WorkspaceStore } from './workspace-store';

export const WORKSPACE_STORAGE_PREFIX = 'mp-analytics.workspace.v1';

export function workspaceStorageKey(userId: string): string {
  return `${WORKSPACE_STORAGE_PREFIX}.${userId}`;
}

@Injectable({ providedIn: 'root' })
export class WorkspaceService {
  private readonly api = inject(WorkspaceApi);
  private readonly tokens = inject(TokenStore);
  readonly store = inject(WorkspaceStore);
  private readonly preferences = inject(PreferencesService);
  private readonly savedViews = inject(SavedViewsService);
  private pending: Observable<boolean> | null = null;
  private loadedUserId: string | null = null;

  ensureLoaded(): Observable<boolean> {
    const userId = this.tokens.user()?.id;
    if (!userId) {
      return of(false);
    }
    if (this.loadedUserId === userId) {
      return of(true);
    }
    if (this.pending) {
      return this.pending;
    }

    const request$ = this.api.getMe().pipe(
      tap((me) => this.applyMe(userId, me)),
      map(() => true),
      catchError(() => {
        this.loadedUserId = null;
        return of(false);
      }),
      finalize(() => {
        this.pending = null;
      }),
      shareReplay({ bufferSize: 1, refCount: false }),
    );
    this.pending = request$;
    return request$;
  }

  selectWorkspace(workspaceId: string): boolean {
    if (!this.store.memberships().some((item) => item.workspaceId === workspaceId)) {
      return false;
    }
    this.store.select(workspaceId);
    this.persistSelection(workspaceId);
    this.applyWorkspace(workspaceId);
    return true;
  }

  createWorkspace(name: string): Observable<WorkspaceResponse> {
    const trimmed = name.trim();
    if (!trimmed) {
      return throwError(() => new Error('Укажите название рабочего пространства.'));
    }
    return this.api.createWorkspace(trimmed).pipe(
      tap((workspace) => {
        const membership: WorkspaceMembership = {
          workspaceId: workspace.id,
          name: workspace.name,
          role: workspace.role,
        };
        this.store.set([...this.store.memberships(), membership], workspace.id);
        this.persistSelection(workspace.id);
        this.applyWorkspace(workspace.id);
      }),
    );
  }

  renameWorkspace(workspaceId: string, name: string): Observable<WorkspaceResponse> {
    const trimmed = name.trim();
    if (!trimmed) {
      return throwError(() => new Error('Укажите название рабочего пространства.'));
    }
    return this.api.renameWorkspace(workspaceId, trimmed).pipe(
      tap((workspace) => {
        this.store.updateMembership(workspaceId, { name: workspace.name });
      }),
    );
  }

  deleteWorkspace(workspaceId: string, confirmation: string): Observable<void> {
    return this.api.deleteWorkspace(workspaceId, confirmation).pipe(
      tap(() => {
        this.store.removeMembership(workspaceId);
        const nextId = this.store.currentWorkspaceId();
        this.persistSelection(nextId);
        this.applyWorkspace(nextId);
      }),
    );
  }

  loadMembers(workspaceId: string): Observable<WorkspaceMember[]> {
    return this.api.listMembers(workspaceId);
  }

  addMember(workspaceId: string, username: string, role: WorkspaceRole): Observable<void> {
    return this.api.addMember(workspaceId, username.trim(), role);
  }

  changeMemberRole(workspaceId: string, userId: string, role: WorkspaceRole): Observable<void> {
    return this.api.changeMemberRole(workspaceId, userId, role);
  }

  removeMember(workspaceId: string, userId: string): Observable<void> {
    return this.api.removeMember(workspaceId, userId);
  }

  leaveWorkspace(workspaceId: string): Observable<void> {
    return this.api.leaveWorkspace(workspaceId).pipe(
      tap(() => {
        this.store.removeMembership(workspaceId);
        const nextId = this.store.currentWorkspaceId();
        this.persistSelection(nextId);
        this.applyWorkspace(nextId);
      }),
    );
  }

  transferOwnership(workspaceId: string, userId: string): Observable<void> {
    return this.api.transferOwnership(workspaceId, userId).pipe(
      tap(() => {
        this.store.updateMembership(workspaceId, { role: 'admin' });
      }),
    );
  }

  refreshMemberships(): Observable<WorkspaceMembership[]> {
    return this.api.listWorkspaces().pipe(
      tap((memberships) => {
        const current = this.store.currentWorkspaceId();
        const selected = memberships.some((item) => item.workspaceId === current)
          ? current
          : (memberships[0]?.workspaceId ?? null);
        this.store.set(memberships, selected);
        this.persistSelection(selected);
        this.applyWorkspace(selected);
      }),
    );
  }

  reset(): void {
    this.loadedUserId = null;
    this.pending = null;
    this.store.clear();
    this.applyWorkspace(null);
  }

  private applyMe(userId: string, me: MeResponse): void {
    const stored = this.readSelection(userId);
    const selected = me.workspaces.some((item) => item.workspaceId === stored)
      ? stored
      : (me.workspaces[0]?.workspaceId ?? null);
    this.store.set(me.workspaces, selected);
    this.persistSelection(selected);
    this.applyWorkspace(selected);
    this.loadedUserId = userId;
  }

  private applyWorkspace(workspaceId: string | null): void {
    this.preferences.useWorkspace(workspaceId);
    this.savedViews.useWorkspace(workspaceId);
  }

  private readSelection(userId: string): string | null {
    try {
      return localStorage.getItem(workspaceStorageKey(userId));
    } catch {
      return null;
    }
  }

  private persistSelection(workspaceId: string | null): void {
    const userId = this.tokens.user()?.id;
    if (!userId) {
      return;
    }
    try {
      if (workspaceId) {
        localStorage.setItem(workspaceStorageKey(userId), workspaceId);
      } else {
        localStorage.removeItem(workspaceStorageKey(userId));
      }
    } catch {
      // Storage may be unavailable; in-memory selection remains active.
    }
  }
}
