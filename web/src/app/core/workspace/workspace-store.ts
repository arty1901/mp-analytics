import { Injectable, computed, signal } from '@angular/core';
import type { WorkspaceMembership, WorkspaceRole } from '../api/api.models';

@Injectable({ providedIn: 'root' })
export class WorkspaceStore {
  readonly memberships = signal<WorkspaceMembership[]>([]);
  readonly currentWorkspaceId = signal<string | null>(null);
  readonly currentMembership = computed(() => {
    const id = this.currentWorkspaceId();
    if (!id) {
      return null;
    }
    return this.memberships().find((item) => item.workspaceId === id) ?? null;
  });
  readonly role = computed<WorkspaceRole | null>(() => this.currentMembership()?.role ?? null);
  readonly canEdit = computed(() => {
    const role = this.role();
    return role === 'editor' || role === 'admin' || role === 'owner';
  });
  readonly canManageMembers = computed(() => {
    const role = this.role();
    return role === 'admin' || role === 'owner';
  });
  readonly canManageAccounts = computed(() => this.canManageMembers);
  readonly isOwner = computed(() => this.role() === 'owner');

  set(memberships: WorkspaceMembership[], currentId: string | null): void {
    this.memberships.set(memberships);
    this.currentWorkspaceId.set(currentId);
  }

  select(id: string): void {
    this.currentWorkspaceId.set(id);
  }

  updateMembership(workspaceId: string, patch: Partial<WorkspaceMembership>): void {
    this.memberships.update((items) =>
      items.map((item) => (item.workspaceId === workspaceId ? { ...item, ...patch } : item)),
    );
  }

  removeMembership(workspaceId: string): void {
    this.memberships.update((items) => items.filter((item) => item.workspaceId !== workspaceId));
    if (this.currentWorkspaceId() === workspaceId) {
      this.currentWorkspaceId.set(this.memberships()[0]?.workspaceId ?? null);
    }
  }

  clear(): void {
    this.memberships.set([]);
    this.currentWorkspaceId.set(null);
  }
}
