import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { AlertsApi } from './alerts-api.service';

describe('AlertsApi', () => {
  let api: AlertsApi;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    api = TestBed.inject(AlertsApi);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('handles alert rule CRUD', () => {
    api.listRules().subscribe();
    const list = http.expectOne('/api/v1/alerts/rules');
    expect(list.request.method).toBe('GET');
    list.flush([]);

    const request = {
      type: 'oos' as const,
      name: 'OOS',
      marketplace: 'wb' as const,
      isEnabled: true,
      threshold: 2,
      windowDays: 7,
      cooldownMinutes: 60,
      chatId: null,
    };
    api.createRule(request).subscribe();
    const create = http.expectOne('/api/v1/alerts/rules');
    expect(create.request.method).toBe('POST');
    expect(create.request.body).toEqual(request);
    create.flush({});

    api.updateRule('rule-1', { ...request, isEnabled: false }).subscribe();
    const update = http.expectOne('/api/v1/alerts/rules/rule-1');
    expect(update.request.method).toBe('PUT');
    expect(update.request.body).toEqual({ ...request, isEnabled: false });
    update.flush({});

    api.deleteRule('rule-1').subscribe();
    const remove = http.expectOne('/api/v1/alerts/rules/rule-1');
    expect(remove.request.method).toBe('DELETE');
    remove.flush(null);
  });

  it('checks alerts and lists events with limit', () => {
    api.check().subscribe();
    const check = http.expectOne('/api/v1/alerts/check');
    expect(check.request.method).toBe('POST');
    check.flush({});

    api.listEvents(15).subscribe();
    const events = http.expectOne((request) => request.url === '/api/v1/alerts/events');
    expect(events.request.params.get('limit')).toBe('15');
    events.flush([]);
  });
});
