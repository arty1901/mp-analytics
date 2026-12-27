import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { CostsApi } from './costs-api.service';

describe('CostsApi', () => {
  let api: CostsApi;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    api = TestBed.inject(CostsApi);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('loads current costs with optional date and loads SKU history', () => {
    api.getCurrent('2026-12-27').subscribe();
    const current = http.expectOne((request) => request.url === '/api/v1/costs');
    expect(current.request.method).toBe('GET');
    expect(current.request.params.get('effectiveOn')).toBe('2026-12-27');
    current.flush([]);

    api.getSku('TSH/BASIC 01').subscribe();
    const sku = http.expectOne('/api/v1/costs/TSH%2FBASIC%2001');
    expect(sku.request.method).toBe('GET');
    sku.flush({ sku: 'TSH/BASIC 01', current: null, history: [] });
  });

  it('saves a cost and imports a file', () => {
    const request = {
      cost: 500,
      packagingCost: 40,
      otherCosts: 10,
      effectiveFrom: '2026-12-27',
      note: 'manual',
    };
    api.setCost('TSH-BASIC-01', request).subscribe();
    const put = http.expectOne('/api/v1/costs/TSH-BASIC-01');
    expect(put.request.method).toBe('PUT');
    expect(put.request.body).toEqual(request);
    put.flush({});

    api.importCosts('costs.csv', 'c2t1OzQ1NTA=').subscribe();
    const importRequest = http.expectOne('/api/v1/costs/import');
    expect(importRequest.request.method).toBe('POST');
    expect(importRequest.request.body).toEqual({
      fileName: 'costs.csv',
      contentBase64: 'c2t1OzQ1NTA=',
    });
    importRequest.flush({});
  });

  it('lists imports and downloads the template as a blob', () => {
    api.listImports(10).subscribe();
    const list = http.expectOne((request) => request.url === '/api/v1/costs/imports');
    expect(list.request.params.get('limit')).toBe('10');
    list.flush([]);

    api.downloadTemplate().subscribe((blob) => expect(blob).toBeInstanceOf(Blob));
    const template = http.expectOne('/api/v1/costs/import/template');
    expect(template.request.responseType).toBe('blob');
    template.flush(new Blob(['xlsx']));
  });
});
