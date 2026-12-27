import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import type {
  AdsQuery,
  AdsResponse,
  AssortmentQuery,
  AssortmentResponse,
  StocksQuery,
  StocksResponse,
} from './api.models';

@Injectable({ providedIn: 'root' })
export class DashboardsApi {
  private readonly http = inject(HttpClient);

  getAssortment(query: AssortmentQuery): Observable<AssortmentResponse> {
    return this.http.get<AssortmentResponse>('/api/v1/dashboard/assortment', {
      params: this.buildParams(query),
    });
  }

  getStocks(query: StocksQuery): Observable<StocksResponse> {
    return this.http.get<StocksResponse>('/api/v1/dashboard/stocks', {
      params: this.buildParams(query),
    });
  }

  getAds(query: AdsQuery): Observable<AdsResponse> {
    return this.http.get<AdsResponse>('/api/v1/dashboard/ads', {
      params: this.buildParams(query),
    });
  }

  private buildParams(query: {
    from: string;
    to: string;
    marketplace?: string;
    category?: string;
    sku?: string;
    warehouse?: string;
    campaign?: string;
  }): HttpParams {
    let params = new HttpParams().set('from', query.from).set('to', query.to);
    const optional: [string, string | undefined][] = [
      ['marketplace', query.marketplace],
      ['category', query.category],
      ['sku', query.sku],
      ['warehouse', query.warehouse],
      ['campaign', query.campaign],
    ];
    for (const [key, value] of optional) {
      if (value) {
        params = params.set(key, value);
      }
    }

    return params;
  }
}
