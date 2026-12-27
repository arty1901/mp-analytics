import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ReportsApi } from './reports-api.service';

describe('ReportsApi', () => {
  let api: ReportsApi;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    api = TestBed.inject(ReportsApi);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('lists reports', () => {
    api.list().subscribe();

    const request = http.expectOne('/api/v1/reports');
    expect(request.request.method).toBe('GET');
    request.flush([]);
  });

  it('gets a single report', () => {
    api.get('report-1').subscribe();

    const request = http.expectOne('/api/v1/reports/report-1');
    expect(request.request.method).toBe('GET');
    request.flush({});
  });

  it('creates a report', () => {
    const payload = {
      type: 'summary',
      marketplace: 'ozon' as const,
      dateFrom: '2026-12-01',
      dateTo: '2026-12-07',
    };
    api.create(payload).subscribe();

    const request = http.expectOne('/api/v1/reports');
    expect(request.request.method).toBe('POST');
    expect(request.request.body).toEqual(payload);
    request.flush({});
  });
});
