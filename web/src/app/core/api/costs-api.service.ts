import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import type { CostHistory, CostImport, CostSku, SetCostRequest } from './api.models';

@Injectable({ providedIn: 'root' })
export class CostsApi {
  private readonly http = inject(HttpClient);

  getCurrent(effectiveOn?: string): Observable<CostHistory[]> {
    let params = new HttpParams();
    if (effectiveOn) {
      params = params.set('effectiveOn', effectiveOn);
    }

    return this.http.get<CostHistory[]>('/api/v1/costs', { params });
  }

  getSku(sku: string): Observable<CostSku> {
    return this.http.get<CostSku>(`/api/v1/costs/${encodeURIComponent(sku)}`);
  }

  setCost(sku: string, request: SetCostRequest): Observable<CostHistory> {
    return this.http.put<CostHistory>(`/api/v1/costs/${encodeURIComponent(sku)}`, request);
  }

  importCosts(fileName: string, contentBase64: string): Observable<CostImport> {
    return this.http.post<CostImport>('/api/v1/costs/import', { fileName, contentBase64 });
  }

  listImports(limit = 20): Observable<CostImport[]> {
    const params = new HttpParams().set('limit', limit);
    return this.http.get<CostImport[]>('/api/v1/costs/imports', { params });
  }

  downloadTemplate(): Observable<Blob> {
    return this.http.get('/api/v1/costs/import/template', { responseType: 'blob' });
  }
}
