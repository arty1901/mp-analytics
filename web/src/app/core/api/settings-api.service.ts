import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import type {
  MarketplaceValue,
  OzonCredentialsRequest,
  OzonCredentialsStatus,
  SyncRunType,
  SyncStartResponse,
  SyncStatusResponse,
  WbTokenStatus,
} from './api.models';

@Injectable({ providedIn: 'root' })
export class SettingsApi {
  private readonly http = inject(HttpClient);

  getWbTokenStatus(): Observable<WbTokenStatus> {
    return this.http.get<WbTokenStatus>('/api/v1/settings/wb/token');
  }

  saveWbToken(token: string): Observable<WbTokenStatus> {
    return this.http.put<WbTokenStatus>('/api/v1/settings/wb/token', { token });
  }

  deleteWbToken(): Observable<void> {
    return this.http.delete<void>('/api/v1/settings/wb/token');
  }

  getOzonStatus(): Observable<OzonCredentialsStatus> {
    return this.http.get<OzonCredentialsStatus>('/api/v1/settings/ozon/credentials');
  }

  saveOzonCredentials(credentials: OzonCredentialsRequest): Observable<OzonCredentialsStatus> {
    return this.http.put<OzonCredentialsStatus>('/api/v1/settings/ozon/credentials', credentials);
  }

  deleteOzonCredentials(): Observable<void> {
    return this.http.delete<void>('/api/v1/settings/ozon/credentials');
  }

  getSyncStatus(marketplace: MarketplaceValue): Observable<SyncStatusResponse> {
    const params = new HttpParams().set('marketplace', marketplace);
    return this.http.get<SyncStatusResponse>('/api/v1/sync/status', { params });
  }

  startSync(type: SyncRunType, marketplace: MarketplaceValue): Observable<SyncStartResponse> {
    return this.http.post<SyncStartResponse>('/api/v1/sync', { type, marketplace });
  }

  startSelectedSync(
    blocks: string[],
    marketplace: MarketplaceValue,
  ): Observable<SyncStartResponse> {
    return this.http.post<SyncStartResponse>('/api/v1/sync', { blocks, marketplace });
  }
}
