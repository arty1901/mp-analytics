import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { DashboardsApi } from './dashboards-api.service';

describe('DashboardsApi', () => {
  let api: DashboardsApi;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    api = TestBed.inject(DashboardsApi);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('requests assortment with period and optional filters', () => {
    api
      .getAssortment({
        from: '2026-12-01',
        to: '2026-12-07',
        marketplace: 'wb',
        category: 'Футболки',
        sku: 'TSH-BASIC-01',
      })
      .subscribe();

    const request = http.expectOne((candidate) => candidate.url === '/api/v1/dashboard/assortment');
    expect(request.request.method).toBe('GET');
    expect(request.request.params.get('from')).toBe('2026-12-01');
    expect(request.request.params.get('to')).toBe('2026-12-07');
    expect(request.request.params.get('marketplace')).toBe('wb');
    expect(request.request.params.get('category')).toBe('Футболки');
    expect(request.request.params.get('sku')).toBe('TSH-BASIC-01');
    expect(request.request.params.has('warehouse')).toBe(false);
    request.flush({});
  });

  it('requests stocks with warehouse filter', () => {
    api
      .getStocks({
        from: '2026-12-01',
        to: '2026-12-07',
        marketplace: 'ozon',
        warehouse: 'FBO',
      })
      .subscribe();

    const request = http.expectOne((candidate) => candidate.url === '/api/v1/dashboard/stocks');
    expect(request.request.params.get('marketplace')).toBe('ozon');
    expect(request.request.params.get('warehouse')).toBe('FBO');
    request.flush({});
  });

  it('requests ads with campaign filter and omits empty filters', () => {
    api
      .getAds({
        from: '2026-12-01',
        to: '2026-12-07',
        category: '',
        campaign: 'camp-1',
      })
      .subscribe();

    const request = http.expectOne((candidate) => candidate.url === '/api/v1/dashboard/ads');
    expect(request.request.params.get('campaign')).toBe('camp-1');
    expect(request.request.params.has('category')).toBe(false);
    expect(request.request.params.has('marketplace')).toBe(false);
    expect(request.request.params.has('sku')).toBe(false);
    request.flush({});
  });
});
