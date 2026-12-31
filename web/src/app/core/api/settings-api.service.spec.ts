import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { SettingsApi } from './settings-api.service';

describe('SettingsApi', () => {
  let api: SettingsApi;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    api = TestBed.inject(SettingsApi);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('handles WB token settings', () => {
    api.getWbTokenStatus().subscribe();
    http.expectOne('/api/v1/settings/wb/token').flush({});

    api.saveWbToken('secret').subscribe();
    const put = http.expectOne('/api/v1/settings/wb/token');
    expect(put.request.method).toBe('PUT');
    expect(put.request.body).toEqual({ token: 'secret' });
    put.flush({});

    api.deleteWbToken().subscribe();
    const del = http.expectOne('/api/v1/settings/wb/token');
    expect(del.request.method).toBe('DELETE');
    del.flush(null);
  });

  it('handles Ozon credentials settings', () => {
    api.getOzonStatus().subscribe();
    http.expectOne('/api/v1/settings/ozon/credentials').flush({});

    const credentials = { clientId: 'client', apiKey: 'key', performanceApiKey: null };
    api.saveOzonCredentials(credentials).subscribe();
    const put = http.expectOne('/api/v1/settings/ozon/credentials');
    expect(put.request.method).toBe('PUT');
    expect(put.request.body).toEqual(credentials);
    put.flush({});

    api.deleteOzonCredentials().subscribe();
    const del = http.expectOne('/api/v1/settings/ozon/credentials');
    expect(del.request.method).toBe('DELETE');
    del.flush(null);
  });

  it('gets sync status and starts sync', () => {
    api.getSyncStatus('ozon').subscribe();
    const status = http.expectOne('/api/v1/sync/status?marketplace=ozon');
    expect(status.request.method).toBe('GET');
    status.flush({});

    api.startSync('orders_stocks', 'wb').subscribe();
    const start = http.expectOne('/api/v1/sync');
    expect(start.request.method).toBe('POST');
    expect(start.request.body).toEqual({ type: 'orders_stocks', marketplace: 'wb' });
    start.flush({});

    api.startSelectedSync(['cards', 'prices'], 'wb').subscribe();
    const selected = http.expectOne('/api/v1/sync');
    expect(selected.request.method).toBe('POST');
    expect(selected.request.body).toEqual({ blocks: ['cards', 'prices'], marketplace: 'wb' });
    selected.flush({});
  });
});
