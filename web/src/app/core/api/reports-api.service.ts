import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import type { CreateReportRequest, ReportJobResponse } from './api.models';

@Injectable({ providedIn: 'root' })
export class ReportsApi {
  private readonly http = inject(HttpClient);

  list(): Observable<ReportJobResponse[]> {
    return this.http.get<ReportJobResponse[]>('/api/v1/reports');
  }

  get(id: string): Observable<ReportJobResponse> {
    return this.http.get<ReportJobResponse>(`/api/v1/reports/${encodeURIComponent(id)}`);
  }

  create(request: CreateReportRequest): Observable<ReportJobResponse> {
    return this.http.post<ReportJobResponse>('/api/v1/reports', request);
  }
}
