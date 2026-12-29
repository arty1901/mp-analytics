import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import type { MetricDefinition } from './api.models';

@Injectable({ providedIn: 'root' })
export class MetricsApi {
  private readonly http = inject(HttpClient);

  list(): Observable<MetricDefinition[]> {
    return this.http.get<MetricDefinition[]>('/api/v1/metrics');
  }
}
