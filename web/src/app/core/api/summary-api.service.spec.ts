import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { SummaryApi } from './summary-api.service';

describe('SummaryApi', () => {
  let api: SummaryApi;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    api = TestBed.inject(SummaryApi);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('requests summary with period and optional marketplace', () => {
    api.getSummary({ from: '2026-12-01', to: '2026-12-07', marketplace: 'wb' }).subscribe();

    const request = http.expectOne(
      '/api/v1/dashboard/summary?from=2026-12-01&to=2026-12-07&marketplace=wb',
    );
    expect(request.request.method).toBe('GET');
    request.flush({});
  });

  it('omits marketplace when it is not selected', () => {
    api.getSummary({ from: '2026-12-01', to: '2026-12-07' }).subscribe();

    const request = http.expectOne((candidate) => candidate.url === '/api/v1/dashboard/summary');
    expect(request.request.params.has('marketplace')).toBe(false);
    request.flush({});
  });
});
