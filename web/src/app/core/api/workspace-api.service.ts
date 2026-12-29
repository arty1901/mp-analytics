import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import type {
  MeResponse,
  WorkspaceMember,
  WorkspaceMembership,
  WorkspaceResponse,
  WorkspaceRole,
} from './api.models';

@Injectable({ providedIn: 'root' })
export class WorkspaceApi {
  private readonly http = inject(HttpClient);

  getMe(): Observable<MeResponse> {
    return this.http.get<MeResponse>('/api/v1/me');
  }

  listWorkspaces(): Observable<WorkspaceMembership[]> {
    return this.http.get<WorkspaceMembership[]>('/api/v1/workspaces');
  }

  createWorkspace(name: string): Observable<WorkspaceResponse> {
    return this.http.post<WorkspaceResponse>('/api/v1/workspaces', { name });
  }

  renameWorkspace(id: string, name: string): Observable<WorkspaceResponse> {
    return this.http.patch<WorkspaceResponse>(`/api/v1/workspaces/${id}`, { name });
  }

  deleteWorkspace(id: string, confirmation: string): Observable<void> {
    return this.http.request<void>('delete', `/api/v1/workspaces/${id}`, {
      body: { confirmation },
    });
  }

  listMembers(id: string): Observable<WorkspaceMember[]> {
    return this.http.get<WorkspaceMember[]>(`/api/v1/workspaces/${id}/members`);
  }

  addMember(id: string, username: string, role: WorkspaceRole): Observable<void> {
    return this.http.post<void>(`/api/v1/workspaces/${id}/members`, { username, role });
  }

  changeMemberRole(id: string, userId: string, role: WorkspaceRole): Observable<void> {
    return this.http.patch<void>(`/api/v1/workspaces/${id}/members/${userId}`, { role });
  }

  removeMember(id: string, userId: string): Observable<void> {
    return this.http.delete<void>(`/api/v1/workspaces/${id}/members/${userId}`);
  }

  leaveWorkspace(id: string): Observable<void> {
    return this.http.post<void>(`/api/v1/workspaces/${id}/leave`, null);
  }

  transferOwnership(id: string, userId: string): Observable<void> {
    return this.http.post<void>(`/api/v1/workspaces/${id}/transfer-ownership`, { userId });
  }
}
