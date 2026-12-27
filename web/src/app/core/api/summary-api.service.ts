import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import type { SummaryQuery, SummaryResponse } from './api.models';

@Injectable({ providedIn: 'root' })
export class SummaryApi {
  private readonly http = inject(HttpClient);

  getSummary(query: SummaryQuery): Observable<SummaryResponse> {
    let params = new HttpParams().set('from', query.from).set('to', query.to);
    if (query.marketplace) {
      params = params.set('marketplace', query.marketplace);
    }

    return this.http.get<SummaryResponse>('/api/v1/dashboard/summary', { params });
  }
}
