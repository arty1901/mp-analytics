import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import type { AlertCheckResponse, AlertEvent, AlertRule, SaveAlertRuleRequest } from './api.models';

@Injectable({ providedIn: 'root' })
export class AlertsApi {
  private readonly http = inject(HttpClient);

  listRules(): Observable<AlertRule[]> {
    return this.http.get<AlertRule[]>('/api/v1/alerts/rules');
  }

  createRule(request: SaveAlertRuleRequest): Observable<AlertRule> {
    return this.http.post<AlertRule>('/api/v1/alerts/rules', request);
  }

  updateRule(id: string, request: SaveAlertRuleRequest): Observable<AlertRule> {
    return this.http.put<AlertRule>(`/api/v1/alerts/rules/${id}`, request);
  }

  deleteRule(id: string): Observable<void> {
    return this.http.delete<void>(`/api/v1/alerts/rules/${id}`);
  }

  check(): Observable<AlertCheckResponse> {
    return this.http.post<AlertCheckResponse>('/api/v1/alerts/check', null);
  }

  listEvents(limit = 20): Observable<AlertEvent[]> {
    const params = new HttpParams().set('limit', limit);
    return this.http.get<AlertEvent[]>('/api/v1/alerts/events', { params });
  }
}
