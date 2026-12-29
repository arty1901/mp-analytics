import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { MetricsApi } from './metrics-api.service';

describe('MetricsApi', () => {
  let api: MetricsApi;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    api = TestBed.inject(MetricsApi);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('requests the metric registry', () => {
    let result: unknown;
    api.list().subscribe((metrics) => (result = metrics));

    const request = http.expectOne('/api/v1/metrics');
    expect(request.request.method).toBe('GET');
    request.flush([
      {
        code: 'gmv_bought',
        title: 'GMV выкупленный',
        formula: 'sum(gmv_bought)',
        source: 'orders',
        granularity: 'day',
        available: true,
        note: null,
      },
    ]);

    expect(result).toEqual([
      {
        code: 'gmv_bought',
        title: 'GMV выкупленный',
        formula: 'sum(gmv_bought)',
        source: 'orders',
        granularity: 'day',
        available: true,
        note: null,
      },
    ]);
  });
});
