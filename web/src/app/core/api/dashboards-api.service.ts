import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import type {
  AdsQuery,
  AdsResponse,
  AssortmentQuery,
  AssortmentResponse,
  FinanceQuery,
  FinanceResponse,
  FunnelQuery,
  FunnelResponse,
  PricesQuery,
  PricesResponse,
  ReviewsQuery,
  ReviewsResponse,
  SearchQuery,
  SearchResponse,
  StocksQuery,
  StocksResponse,
  SuppliesQuery,
  SuppliesResponse,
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

  getFunnel(query: FunnelQuery): Observable<FunnelResponse> {
    return this.http.get<FunnelResponse>('/api/v1/dashboard/funnel', {
      params: this.buildParams(query),
    });
  }

  getReviews(query: ReviewsQuery): Observable<ReviewsResponse> {
    return this.http.get<ReviewsResponse>('/api/v1/dashboard/reviews', {
      params: this.buildParams(query),
    });
  }

  getSearch(query: SearchQuery): Observable<SearchResponse> {
    return this.http.get<SearchResponse>('/api/v1/dashboard/search', {
      params: this.buildParams(query),
    });
  }

  getFinance(query: FinanceQuery): Observable<FinanceResponse> {
    return this.http.get<FinanceResponse>('/api/v1/dashboard/finance', {
      params: this.buildParams(query),
    });
  }

  getSupplies(query: SuppliesQuery): Observable<SuppliesResponse> {
    return this.http.get<SuppliesResponse>('/api/v1/dashboard/supplies', {
      params: this.buildParams(query),
    });
  }

  getPrices(query: PricesQuery): Observable<PricesResponse> {
    return this.http.get<PricesResponse>('/api/v1/dashboard/prices', {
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
