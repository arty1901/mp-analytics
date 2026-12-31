import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { vi } from 'vitest';
import type { SyncStatusResponse } from '../../core/api/api.models';
import { TokenStore } from '../../core/auth/token-store';
import { WorkspaceStore } from '../../core/workspace/workspace-store';
import {
  PREFERENCES_STORAGE_KEY,
  PreferencesService,
} from '../../core/preferences/preferences.service';
import { formatSyncDuration, SettingsPage } from './settings-page';

function syncStatus(overrides: Partial<SyncStatusResponse> = {}): SyncStatusResponse {
  return {
    account: { id: 'account-1', marketplace: 'wb', isActive: true, hasCredentials: true },
    activeRun: null,
    latestRun: {
      id: 'run-1',
      type: 'full',
      trigger: 'scheduled',
      status: 'succeeded',
      startedAt: '2026-12-27T10:00:00Z',
      finishedAt: '2026-12-27T10:01:00Z',
      durationMs: 60000,
      error: null,
      counts: {
        products: 12,
        prices: 12,
        stocks: 36,
        orders: 5,
        sales: 4,
        ads: 270,
        funnel: 30,
        reviews: 5,
        questions: 3,
        searchQueries: 20,
        financeOperations: 40,
        supplies: 2,
        competitorPrices: 10,
      },
    },
    lastSuccessfulFull: null,
    lastSuccessfulOrdersStocks: null,
    recentRuns: [],
    freshness: {
      productsUpdatedAt: '2026-12-27T10:00:00Z',
      pricesCapturedAt: null,
      stocksCapturedAt: null,
      ordersSyncedAt: '2026-12-27T10:00:00Z',
      salesSyncedAt: null,
      adsSyncedAt: '2026-12-27T10:00:00Z',
      funnelSyncedAt: '2026-12-27T10:00:00Z',
      reviewsSyncedAt: null,
      questionsSyncedAt: null,
      searchQueriesSyncedAt: null,
      financeSyncedAt: null,
      suppliesSyncedAt: null,
      competitorPricesSyncedAt: null,
    },
    ...overrides,
  };
}

describe('SettingsPage', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    localStorage.removeItem(PREFERENCES_STORAGE_KEY);
    delete document.documentElement.dataset['theme'];
    delete document.documentElement.dataset['density'];
    TestBed.configureTestingModule({
      imports: [SettingsPage],
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    http = TestBed.inject(HttpTestingController);
    TestBed.inject(TokenStore).setSession({
      accessToken: 'token',
      expiresAt: new Date(Date.now() + 60 * 60 * 1000).toISOString(),
      user: { id: 'u1', username: 'dev', telegramUserId: 42 },
    });
    TestBed.inject(WorkspaceStore).set(
      [{ workspaceId: 'ws-1', name: 'Тестовое пространство', role: 'owner' }],
      'ws-1',
    );
  });

  afterEach(() => {
    vi.useRealTimers();
    http.verify();
  });

  function flushInitial(state?: {
    wb?: object;
    ozon?: object;
    syncWb?: SyncStatusResponse;
    syncOzon?: SyncStatusResponse;
    alerts?: object;
    events?: object;
  }): void {
    http
      .expectOne('/api/v1/settings/wb/token')
      .flush(state?.wb ?? { configured: false, isActive: false, updatedAt: null });
    http.expectOne('/api/v1/settings/ozon/credentials').flush(
      state?.ozon ?? {
        configured: false,
        isActive: false,
        hasPerformanceKey: false,
        updatedAt: null,
      },
    );
    const wbStatus = http.expectOne(
      (request) =>
        request.url === '/api/v1/sync/status' && request.params.get('marketplace') === 'wb',
    );
    wbStatus.flush(state?.syncWb ?? syncStatus());
    const ozonStatus = http.expectOne(
      (request) =>
        request.url === '/api/v1/sync/status' && request.params.get('marketplace') === 'ozon',
    );
    ozonStatus.flush(
      state?.syncOzon ?? syncStatus({ account: { ...syncStatus().account!, marketplace: 'ozon' } }),
    );
    http.expectOne('/api/v1/alerts/rules').flush(state?.alerts ?? []);
    http
      .expectOne(
        (request) =>
          request.url === '/api/v1/alerts/events' && request.params.get('limit') === '20',
      )
      .flush(state?.events ?? []);
  }

  function expectSyncStatus(marketplace: 'wb' | 'ozon') {
    return http.expectOne(
      (request) =>
        request.url === '/api/v1/sync/status' && request.params.get('marketplace') === marketplace,
    );
  }

  it('loads account statuses and sync state for both marketplaces', () => {
    const fixture = TestBed.createComponent(SettingsPage);
    fixture.detectChanges();

    flushInitial({
      wb: { configured: true, isActive: true, updatedAt: '2026-12-27T10:00:00Z' },
      ozon: {
        configured: true,
        isActive: true,
        hasPerformanceKey: true,
        updatedAt: '2026-12-27T11:00:00Z',
      },
    });
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const text = element.textContent ?? '';

    expect(text).toContain('Пользователь: dev');
    expect(text).toContain('Подключён');
    expect(text).toContain('27.12.2026 13:00');
    expect(text).toContain('27.12.2026 14:00');
    expect(text).toContain('Performance API-Key добавлен');
    expect(text).toContain('Пустое поле Performance API-Key удалит');
    expect(text).toContain('Последняя синхронизация: полная · успешно');
    expect(text).toContain('запуск по расписанию');
    expect(text).toContain('длительность 1 мин');
    expect(text).toContain('Свежесть продаж:');
    expect(formatSyncDuration(1500)).toBe('1,5 с');
    expect(formatSyncDuration(60_000)).toBe('1 мин');
    expect(formatSyncDuration(125_000)).toBe('2 мин 5 с');
    expect(formatSyncDuration(null)).toBe('—');
    expect(text).toContain(
      'Товары 12 · цены 12 · остатки 36 · заказы 5 · продажи 4 · реклама 270 · воронка 30 · отзывы 5 · вопросы 3 · поиск 20 · финансы 40 · поставки 2 · конкуренты 10',
    );
    expect(text).toContain('Свежесть аналитики: воронка 27.12.2026 13:00');
    expect(text).toContain('Правил пока нет');
    expect(text).toContain('Срабатываний ещё не было');
    expect(text).toContain('Себестоимость и импорт файлов');
    const costLink = element.querySelector<HTMLAnchorElement>('.settings-header a');
    expect(costLink?.getAttribute('href')).toBe('/costs');
  });

  it('wraps credential inputs in forms with password autocomplete', () => {
    const fixture = TestBed.createComponent(SettingsPage);
    fixture.detectChanges();
    flushInitial();
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const wbCard = element.querySelector<HTMLElement>('.wb-card')!;
    const ozonCard = element.querySelector<HTMLElement>('.ozon-card')!;
    const wbForm = wbCard.closest('form');
    const ozonForm = ozonCard.closest('form');
    const wbToken = element.querySelector<HTMLInputElement>('input[name="wbToken"]')!;
    const apiKey = element.querySelector<HTMLInputElement>('input[name="ozonApiKey"]')!;
    const performanceKey = element.querySelector<HTMLInputElement>(
      'input[name="ozonPerformanceKey"]',
    )!;

    expect(wbForm).not.toBeNull();
    expect(ozonForm).not.toBeNull();
    expect(wbForm?.contains(wbToken)).toBe(true);
    expect(ozonForm?.contains(apiKey)).toBe(true);
    expect(ozonForm?.contains(performanceKey)).toBe(true);
    expect(wbToken.getAttribute('autocomplete')).toBe('new-password');
    expect(apiKey.getAttribute('autocomplete')).toBe('new-password');
    expect(performanceKey.getAttribute('autocomplete')).toBe('new-password');
    expect(wbForm?.querySelector('button[type="submit"]')).not.toBeNull();
    expect(ozonForm?.querySelector('button[type="submit"]')).not.toBeNull();
    expect(wbForm?.querySelector('input[autocomplete="username"]')).not.toBeNull();
    expect(ozonForm?.querySelector('input[autocomplete="username"]')).not.toBeNull();
  });

  it('validates and saves the WB token, then deletes it with confirmation', async () => {
    const fixture = TestBed.createComponent(SettingsPage);
    fixture.detectChanges();
    flushInitial();
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const input = element.querySelector<HTMLInputElement>('input[name="wbToken"]')!;
    const saveButton = element.querySelector<HTMLButtonElement>(
      '.wb-card mat-card-actions button',
    )!;

    saveButton.click();
    fixture.detectChanges();
    expect(element.textContent).toContain('Введите токен Wildberries');
    expect(input.getAttribute('aria-invalid')).toBe('true');
    expect(input.getAttribute('aria-describedby')).toBe('wb-token-error');
    http.expectNone('/api/v1/settings/wb/token');

    input.value = 'wb-secret-token';
    saveButton.click();
    const saveRequest = http.expectOne('/api/v1/settings/wb/token');
    expect(saveRequest.request.method).toBe('PUT');
    expect(saveRequest.request.body).toEqual({ token: 'wb-secret-token' });
    saveRequest.flush({
      configured: true,
      isActive: true,
      updatedAt: '2026-12-27T10:00:00Z',
    });
    expectSyncStatus('wb').flush(syncStatus());
    fixture.detectChanges();
    expect(input.value).toBe('');
    expect(element.textContent).toContain('Токен сохранён');
    expect(element.textContent).toContain('Подключён');

    const deleteButton = Array.from(
      element.querySelectorAll<HTMLButtonElement>('.wb-card button'),
    ).find((button) => button.textContent?.includes('Удалить токен'))!;
    deleteButton.click();
    fixture.detectChanges();
    await fixture.whenStable();
    expect(element.textContent).toContain('Подтвердить удаление');
    http.expectNone('/api/v1/settings/wb/token');
    const confirmButton = Array.from(
      element.querySelectorAll<HTMLButtonElement>('.wb-card button'),
    ).find((button) => button.textContent?.includes('Подтвердить удаление'))!;
    expect(document.activeElement).toBe(confirmButton);
    expect(deleteButton.classList.contains('destructive-button')).toBe(true);

    confirmButton.click();
    fixture.detectChanges();
    const deleteRequest = http.expectOne('/api/v1/settings/wb/token');
    expect(deleteRequest.request.method).toBe('DELETE');
    const cancelWhileDeleting = Array.from(
      element.querySelectorAll<HTMLButtonElement>('.wb-card button'),
    ).find((button) => button.textContent?.trim() === 'Отмена')!;
    expect(cancelWhileDeleting.disabled).toBe(true);
    expect(confirmButton.disabled).toBe(true);
    deleteRequest.flush(null);
    expectSyncStatus('wb').flush(
      syncStatus({
        account: { id: 'account-1', marketplace: 'wb', isActive: false, hasCredentials: false },
      }),
    );
    fixture.detectChanges();
    await fixture.whenStable();
    expect(document.activeElement).toBe(input);
    expect(element.textContent).toContain('Токен удалён');
    expect(element.textContent).toContain('Не настроен');
    const wbSyncCard = element.querySelector<HTMLElement>('.sync-card[data-marketplace="wb"]')!;
    expect(wbSyncCard.textContent).toContain('Не настроен');
  });

  it('shows WB token validation errors', () => {
    const fixture = TestBed.createComponent(SettingsPage);
    fixture.detectChanges();
    flushInitial();
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    element.querySelector<HTMLInputElement>('input[name="wbToken"]')!.value = 'bad-token';
    element.querySelector<HTMLButtonElement>('.wb-card mat-card-actions button')!.click();

    http
      .expectOne('/api/v1/settings/wb/token')
      .flush({ title: 'Токен Wildberries отклонён' }, { status: 400, statusText: 'Bad Request' });
    fixture.detectChanges();

    expect(element.textContent).toContain('Токен Wildberries отклонён');
  });

  it('validates, saves and deletes Ozon credentials', () => {
    const fixture = TestBed.createComponent(SettingsPage);
    fixture.detectChanges();
    flushInitial();
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const clientId = element.querySelector<HTMLInputElement>('input[name="ozonClientId"]')!;
    const apiKey = element.querySelector<HTMLInputElement>('input[name="ozonApiKey"]')!;
    const performanceKey = element.querySelector<HTMLInputElement>(
      'input[name="ozonPerformanceKey"]',
    )!;
    const saveButton = element.querySelector<HTMLButtonElement>(
      '.ozon-card mat-card-actions button',
    )!;

    saveButton.click();
    fixture.detectChanges();
    expect(element.textContent).toContain('Укажите Client-Id и Api-Key');
    expect(clientId.getAttribute('aria-invalid')).toBe('true');
    expect(clientId.getAttribute('aria-describedby')).toBe('ozon-credentials-error');
    http.expectNone('/api/v1/settings/ozon/credentials');

    clientId.value = 'client-1';
    apiKey.value = 'api-key-1';
    saveButton.click();
    const saveRequest = http.expectOne('/api/v1/settings/ozon/credentials');
    expect(saveRequest.request.method).toBe('PUT');
    expect(saveRequest.request.body).toEqual({
      clientId: 'client-1',
      apiKey: 'api-key-1',
      performanceApiKey: null,
    });
    saveRequest.flush({
      configured: true,
      isActive: true,
      hasPerformanceKey: false,
      updatedAt: '2026-12-27T10:00:00Z',
    });
    expectSyncStatus('ozon').flush(
      syncStatus({ account: { ...syncStatus().account!, marketplace: 'ozon' } }),
    );
    fixture.detectChanges();
    expect(clientId.value).toBe('');
    expect(apiKey.value).toBe('');
    expect(performanceKey.value).toBe('');
    expect(element.textContent).toContain('Ключи Ozon сохранены');

    const deleteButton = Array.from(
      element.querySelectorAll<HTMLButtonElement>('.ozon-card button'),
    ).find((button) => button.textContent?.includes('Удалить ключи'))!;
    deleteButton.click();
    fixture.detectChanges();
    const confirmButton = Array.from(
      element.querySelectorAll<HTMLButtonElement>('.ozon-card button'),
    ).find((button) => button.textContent?.includes('Подтвердить удаление'))!;
    confirmButton.click();
    const deleteRequest = http.expectOne('/api/v1/settings/ozon/credentials');
    expect(deleteRequest.request.method).toBe('DELETE');
    deleteRequest.flush(null);
    expectSyncStatus('ozon').flush(
      syncStatus({
        account: { id: 'account-1', marketplace: 'ozon', isActive: false, hasCredentials: false },
      }),
    );
    fixture.detectChanges();
    expect(element.textContent).toContain('Ключи Ozon удалены');
    const ozonSyncCard = element.querySelector<HTMLElement>('.sync-card[data-marketplace="ozon"]')!;
    expect(ozonSyncCard.textContent).toContain('Не настроен');
  });

  it('sends optional performance key and shows Ozon API errors', () => {
    const fixture = TestBed.createComponent(SettingsPage);
    fixture.detectChanges();
    flushInitial();
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    element.querySelector<HTMLInputElement>('input[name="ozonClientId"]')!.value = 'client-2';
    element.querySelector<HTMLInputElement>('input[name="ozonApiKey"]')!.value = 'key-2';
    element.querySelector<HTMLInputElement>('input[name="ozonPerformanceKey"]')!.value = 'perf-2';
    element.querySelector<HTMLButtonElement>('.ozon-card mat-card-actions button')!.click();

    const saveRequest = http.expectOne('/api/v1/settings/ozon/credentials');
    expect(saveRequest.request.body).toEqual({
      clientId: 'client-2',
      apiKey: 'key-2',
      performanceApiKey: 'perf-2',
    });
    saveRequest.flush({ title: 'Ozon API недоступен' }, { status: 502, statusText: 'Bad Gateway' });
    fixture.detectChanges();

    expect(element.textContent).toContain('Ozon API недоступен');
  });

  it('triggers manual syncs, shows errors and polls active runs', async () => {
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] });
    const fixture = TestBed.createComponent(SettingsPage);
    fixture.detectChanges();
    const runningStatus = syncStatus({
      activeRun: {
        ...syncStatus().latestRun!,
        status: 'running',
        finishedAt: null,
        durationMs: null,
      },
    });
    flushInitial({ syncWb: runningStatus });
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    expect(element.textContent).toContain('Выполняется синхронизация: полная');

    await vi.advanceTimersByTimeAsync(1500);
    http
      .expectOne(
        (request) =>
          request.url === '/api/v1/sync/status' && request.params.get('marketplace') === 'wb',
      )
      .flush(syncStatus());
    fixture.detectChanges();
    await vi.advanceTimersByTimeAsync(3000);
    http.expectNone(
      (request) =>
        request.url === '/api/v1/sync/status' && request.params.get('marketplace') === 'wb',
    );

    const ozonCard = element.querySelector<HTMLElement>('.sync-card[data-marketplace="ozon"]')!;
    ozonCard.querySelectorAll<HTMLButtonElement>('mat-card-actions button')[0]!.click();
    const startOzon = http.expectOne('/api/v1/sync');
    expect(startOzon.request.method).toBe('POST');
    expect(startOzon.request.body).toEqual({ type: 'full', marketplace: 'ozon' });
    startOzon.flush({
      runId: 'run-2',
      type: 'full',
      status: 'running',
      startedAt: '2026-12-27T12:00:00Z',
    });
    const ozonRefresh = http.expectOne(
      (request) =>
        request.url === '/api/v1/sync/status' && request.params.get('marketplace') === 'ozon',
    );
    ozonRefresh.flush(
      syncStatus({
        account: { ...syncStatus().account!, marketplace: 'ozon' },
        activeRun: {
          ...syncStatus().latestRun!,
          id: 'run-2',
          status: 'running',
          finishedAt: null,
          durationMs: null,
        },
      }),
    );
    fixture.detectChanges();
    await vi.advanceTimersByTimeAsync(1500);
    http
      .expectOne(
        (request) =>
          request.url === '/api/v1/sync/status' && request.params.get('marketplace') === 'ozon',
      )
      .flush(syncStatus({ account: { ...syncStatus().account!, marketplace: 'ozon' } }));
    fixture.detectChanges();

    const wbCard = element.querySelector<HTMLElement>('.sync-card[data-marketplace="wb"]')!;
    wbCard.querySelectorAll<HTMLButtonElement>('mat-card-actions button')[1]!.click();
    const startWb = http.expectOne('/api/v1/sync');
    expect(startWb.request.body).toEqual({ type: 'orders_stocks', marketplace: 'wb' });
    startWb.flush(
      { title: 'Синхронизация уже выполняется' },
      { status: 409, statusText: 'Conflict' },
    );
    expectSyncStatus('wb').flush(syncStatus());
    fixture.detectChanges();
    expect(element.textContent).toContain('Синхронизация уже выполняется');

    fixture.destroy();
  });

  it('keeps other sections working when one status request fails', () => {
    const fixture = TestBed.createComponent(SettingsPage);
    fixture.detectChanges();
    http
      .expectOne('/api/v1/settings/wb/token')
      .flush({ title: 'Сервис недоступен' }, { status: 503, statusText: 'Service Unavailable' });
    http
      .expectOne('/api/v1/settings/ozon/credentials')
      .flush({ configured: false, isActive: false, hasPerformanceKey: false, updatedAt: null });
    http
      .expectOne(
        (request) =>
          request.url === '/api/v1/sync/status' && request.params.get('marketplace') === 'wb',
      )
      .flush(syncStatus());
    http
      .expectOne(
        (request) =>
          request.url === '/api/v1/sync/status' && request.params.get('marketplace') === 'ozon',
      )
      .flush(syncStatus({ account: { ...syncStatus().account!, marketplace: 'ozon' } }));
    http.expectOne('/api/v1/alerts/rules').flush([]);
    http
      .expectOne(
        (request) =>
          request.url === '/api/v1/alerts/events' && request.params.get('limit') === '20',
      )
      .flush([]);
    fixture.detectChanges();

    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).toContain('Сервис недоступен');
    expect(text).toContain('Ozon');
    expect(text).toContain('Последняя синхронизация');
  });

  it('shows not configured account status and disables sync without active credentials', () => {
    const fixture = TestBed.createComponent(SettingsPage);
    fixture.detectChanges();
    const activeOzonRun = {
      ...syncStatus().latestRun!,
      status: 'running' as const,
      finishedAt: null,
      durationMs: null,
    };
    flushInitial({
      syncWb: syncStatus({
        account: { id: 'account-1', marketplace: 'wb', isActive: false, hasCredentials: false },
      }),
      syncOzon: syncStatus({
        account: { id: 'account-2', marketplace: 'ozon', isActive: true, hasCredentials: true },
        activeRun: activeOzonRun,
      }),
    });
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const wbCard = element.querySelector<HTMLElement>('.sync-card[data-marketplace="wb"]')!;
    const ozonCard = element.querySelector<HTMLElement>('.sync-card[data-marketplace="ozon"]')!;

    expect(wbCard.textContent).toContain('Не настроен');
    expect(wbCard.textContent).not.toContain('Настроен, но неактивен');
    expect(Array.from(wbCard.querySelectorAll('button')).every((button) => button.disabled)).toBe(
      true,
    );
    expect(Array.from(ozonCard.querySelectorAll('button')).every((button) => button.disabled)).toBe(
      true,
    );
  });

  it('retries a failed status request', () => {
    const fixture = TestBed.createComponent(SettingsPage);
    fixture.detectChanges();
    http
      .expectOne('/api/v1/settings/wb/token')
      .flush({ title: 'Сервис недоступен' }, { status: 503, statusText: 'Service Unavailable' });
    http
      .expectOne('/api/v1/settings/ozon/credentials')
      .flush({ configured: false, isActive: false, hasPerformanceKey: false, updatedAt: null });
    expectSyncStatus('wb').flush(syncStatus());
    expectSyncStatus('ozon').flush(
      syncStatus({ account: { ...syncStatus().account!, marketplace: 'ozon' } }),
    );
    http.expectOne('/api/v1/alerts/rules').flush([]);
    http
      .expectOne(
        (request) =>
          request.url === '/api/v1/alerts/events' && request.params.get('limit') === '20',
      )
      .flush([]);
    fixture.detectChanges();
    const wbCard = (fixture.nativeElement as HTMLElement).querySelector<HTMLElement>('.wb-card')!;
    const retry = Array.from(wbCard.querySelectorAll<HTMLButtonElement>('button')).find((button) =>
      button.textContent?.includes('Повторить'),
    )!;

    retry.click();
    fixture.detectChanges();
    http
      .expectOne('/api/v1/settings/wb/token')
      .flush({ configured: true, isActive: true, updatedAt: '2026-12-27T10:00:00Z' });
    fixture.detectChanges();

    expect(wbCard.textContent).toContain('Подключён');
    expect(wbCard.textContent).not.toContain('Сервис недоступен');
  });

  it('ignores a stale WB status response that arrives after saving a token', () => {
    const fixture = TestBed.createComponent(SettingsPage);
    fixture.detectChanges();
    const staleWbStatus = http.expectOne('/api/v1/settings/wb/token');
    http
      .expectOne('/api/v1/settings/ozon/credentials')
      .flush({ configured: false, isActive: false, hasPerformanceKey: false, updatedAt: null });
    http
      .expectOne(
        (request) =>
          request.url === '/api/v1/sync/status' && request.params.get('marketplace') === 'wb',
      )
      .flush(syncStatus());
    http
      .expectOne(
        (request) =>
          request.url === '/api/v1/sync/status' && request.params.get('marketplace') === 'ozon',
      )
      .flush(syncStatus({ account: { ...syncStatus().account!, marketplace: 'ozon' } }));
    http.expectOne('/api/v1/alerts/rules').flush([]);
    http
      .expectOne(
        (request) =>
          request.url === '/api/v1/alerts/events' && request.params.get('limit') === '20',
      )
      .flush([]);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const input = element.querySelector<HTMLInputElement>('input[name="wbToken"]')!;
    input.value = 'fresh-token';
    element.querySelector<HTMLButtonElement>('.wb-card mat-card-actions button')!.click();

    const saveRequest = http.expectOne('/api/v1/settings/wb/token');
    saveRequest.flush({ configured: true, isActive: true, updatedAt: '2026-12-27T10:00:00Z' });
    expectSyncStatus('wb').flush(syncStatus());
    fixture.detectChanges();
    expect(element.textContent).toContain('Подключён');

    staleWbStatus.flush({ configured: false, isActive: false, updatedAt: null });
    fixture.detectChanges();
    expect(element.textContent).toContain('Подключён');
  });

  it('does not apply an in-flight sync status or schedule polling after destroy', async () => {
    vi.useFakeTimers();
    const fixture = TestBed.createComponent(SettingsPage);
    fixture.detectChanges();
    http
      .expectOne('/api/v1/settings/wb/token')
      .flush({ configured: true, isActive: true, updatedAt: null });
    http.expectOne('/api/v1/settings/ozon/credentials').flush({
      configured: true,
      isActive: true,
      hasPerformanceKey: false,
      updatedAt: null,
    });
    const wbRequest = expectSyncStatus('wb');
    expectSyncStatus('ozon').flush(
      syncStatus({ account: { ...syncStatus().account!, marketplace: 'ozon' } }),
    );
    http.expectOne('/api/v1/alerts/rules').flush([]);
    http
      .expectOne(
        (request) =>
          request.url === '/api/v1/alerts/events' && request.params.get('limit') === '20',
      )
      .flush([]);

    fixture.destroy();
    expect(wbRequest.cancelled).toBe(true);
    await vi.advanceTimersByTimeAsync(3000);

    http.expectNone(
      (request) =>
        request.url === '/api/v1/sync/status' && request.params.get('marketplace') === 'wb',
    );
  });

  it('shows block restrictions, selects blocks and starts selective sync', () => {
    const fixture = TestBed.createComponent(SettingsPage);
    fixture.detectChanges();
    const cardsBlock = {
      key: 'cards',
      section: 'Работа с товарами',
      title: 'Карточки товаров',
      available: true,
      unavailableReason: null,
      requirements: [
        {
          kind: 'wb_token_scope',
          title: 'Категория токена WB: «Контент»',
          description: 'Нужна категория.',
        },
      ],
      restrictions: [
        { kind: 'rate_limit', title: 'Лимит запросов', description: '100 запросов/мин.' },
      ],
      freshnessAt: '2026-12-27T10:00:00Z',
    };
    const ordersBlock = {
      key: 'orders',
      section: 'Основные отчёты',
      title: 'Заказы',
      available: true,
      unavailableReason: null,
      requirements: [
        {
          kind: 'wb_token_scope',
          title: 'Категория токена WB: «Статистика»',
          description: 'Нужна категория.',
        },
      ],
      restrictions: [
        {
          kind: 'page_limit',
          title: 'Размер страницы',
          description:
            'Не более 80 000 строк за один ответ; клиент продолжает запросы по lastChangeDate.',
        },
      ],
      freshnessAt: null,
    };
    const selectedRun = {
      ...syncStatus().latestRun!,
      id: 'run-selected',
      type: 'selected' as const,
      blocks: ['cards'],
      issues: [
        {
          blockKey: 'cards',
          blockTitle: 'Карточки товаров',
          severity: 'warning',
          message: 'Блок пропущен: WB вернул HTTP 403.',
        },
      ],
    };
    flushInitial({
      syncWb: syncStatus({ blocks: [cardsBlock, ordersBlock], latestRun: selectedRun }),
      syncOzon: syncStatus({
        account: { ...syncStatus().account!, marketplace: 'ozon', hasPerformanceKey: false },
        blocks: [
          {
            key: 'ads',
            section: 'Performance API',
            title: 'Кампании и статистика',
            available: false,
            unavailableReason: 'Нужен ключ Performance API.',
            requirements: [
              {
                kind: 'performance_key',
                title: 'Ключ Performance API Ozon',
                description: 'Нужен отдельный ключ.',
              },
            ],
            restrictions: [
              {
                kind: 'access',
                title: 'Доступ',
                description: 'Отдельный хост api-performance.ozon.ru.',
              },
            ],
            freshnessAt: null,
          },
        ],
      }),
    });
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const wbCard = element.querySelector<HTMLElement>('.sync-card[data-marketplace="wb"]')!;
    const ozonCard = element.querySelector<HTMLElement>('.sync-card[data-marketplace="ozon"]')!;

    expect(wbCard.textContent).toContain('Блоки данных и ограничения методов');
    expect(wbCard.textContent).toContain('Карточки товаров');
    expect(wbCard.textContent).toContain('Не более 80 000 строк за один ответ');
    expect(wbCard.textContent).toContain('Категория токена WB: «Контент»');
    expect(wbCard.textContent).toContain('выборочная: «Карточки товаров»');
    expect(wbCard.textContent).toContain('Блок пропущен: WB вернул HTTP 403.');
    expect(ozonCard.textContent).toContain('Нужен ключ Performance API.');
    const adsCheckbox = ozonCard.querySelector<HTMLInputElement>(
      '.sync-block[data-block-key="ads"] input[type="checkbox"]',
    )!;
    expect(adsCheckbox.disabled).toBe(true);
    expect(ozonCard.textContent).toContain('Синхронизировать выбранные (0)');

    const cardsRow = wbCard.querySelector<HTMLElement>('.sync-block[data-block-key="cards"]')!;
    const cardsCheckbox = cardsRow.querySelector<HTMLInputElement>('input[type="checkbox"]')!;
    cardsCheckbox.checked = true;
    cardsCheckbox.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    expect(wbCard.textContent).toContain('Синхронизировать выбранные (1)');

    const selectedButton = Array.from(wbCard.querySelectorAll<HTMLButtonElement>('button')).find(
      (button) => button.textContent?.includes('Синхронизировать выбранные'),
    )!;
    selectedButton.click();
    const start = http.expectOne('/api/v1/sync');
    expect(start.request.method).toBe('POST');
    expect(start.request.body).toEqual({ blocks: ['cards'], marketplace: 'wb' });
    start.flush({
      runId: 'run-new',
      type: 'selected',
      status: 'running',
      startedAt: '2026-12-27T10:00:00Z',
      blocks: ['cards'],
    });
    expectSyncStatus('wb').flush(syncStatus({ blocks: [cardsBlock, ordersBlock] }));
    fixture.detectChanges();
    expect(wbCard.textContent).toContain('Карточки товаров');
  });

  it('renders section navigation and labeled sections', () => {
    const fixture = TestBed.createComponent(SettingsPage);
    fixture.detectChanges();
    flushInitial();
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;

    const nav = element.querySelector<HTMLElement>('#settings-nav');
    expect(nav?.getAttribute('aria-label')).toBe('Разделы настроек');
    const links = Array.from(nav?.querySelectorAll<HTMLAnchorElement>('a.settings-nav-link') ?? []);
    expect(links.map((link) => link.getAttribute('href'))).toEqual([
      '/settings?section=appearance',
      '/settings?section=formats',
      '/settings?section=workspace',
      '/settings?section=connections',
      '/settings?section=sync',
      '/settings?section=alerts',
    ]);
    expect(element.querySelector('#settings-appearance')).not.toBeNull();
    expect(element.querySelector('#settings-formats')).not.toBeNull();
    expect(element.querySelector('#settings-workspace')).not.toBeNull();
    expect(element.querySelector('#settings-connections')).not.toBeNull();
    expect(element.querySelector('#settings-sync')).not.toBeNull();
    expect(element.querySelector('#settings-alerts')).not.toBeNull();
  });

  it('updates and persists appearance preferences from the appearance section', () => {
    const fixture = TestBed.createComponent(SettingsPage);
    fixture.detectChanges();
    flushInitial();
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;

    const theme = element.querySelector<HTMLSelectElement>('#pref-theme')!;
    theme.value = 'dark';
    theme.dispatchEvent(new Event('change'));
    const density = element.querySelector<HTMLSelectElement>('#pref-density')!;
    density.value = 'compact';
    density.dispatchEvent(new Event('change'));
    const sidebar = element.querySelector<HTMLInputElement>('#pref-sidebar-collapsed')!;
    sidebar.checked = true;
    sidebar.dispatchEvent(new Event('change'));
    fixture.detectChanges();

    const preferences = TestBed.inject(PreferencesService);
    expect(preferences.theme()).toBe('dark');
    expect(preferences.density()).toBe('compact');
    expect(preferences.sidebarCollapsed()).toBe(true);
    expect(document.documentElement.dataset['theme']).toBe('dark');
    expect(document.documentElement.dataset['density']).toBe('compact');
    expect(JSON.parse(localStorage.getItem(PREFERENCES_STORAGE_KEY) ?? '{}')).toMatchObject({
      theme: 'dark',
      density: 'compact',
      sidebarCollapsed: true,
    });
  });

  it('updates format preferences and reacts in the preview', () => {
    const fixture = TestBed.createComponent(SettingsPage);
    fixture.detectChanges();
    flushInitial();
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;

    const numberPreview = element.querySelector<HTMLElement>('.format-preview-number')!;
    const datePreview = element.querySelector<HTMLElement>('.format-preview-date')!;
    expect(numberPreview.textContent).toContain('1');
    expect(numberPreview.textContent).toContain('234');
    expect(datePreview.textContent).toBe('05.03.2026');

    const numberFormat = element.querySelector<HTMLSelectElement>('#pref-number-format')!;
    numberFormat.value = 'en';
    numberFormat.dispatchEvent(new Event('change'));
    const dateFormat = element.querySelector<HTMLSelectElement>('#pref-date-format')!;
    dateFormat.value = 'yyyy-MM-dd';
    dateFormat.dispatchEvent(new Event('change'));
    fixture.detectChanges();

    const preferences = TestBed.inject(PreferencesService);
    expect(preferences.numberFormat()).toBe('en');
    expect(preferences.dateFormat()).toBe('yyyy-MM-dd');
    expect(numberPreview.textContent).toContain('1,234');
    expect(datePreview.textContent).toBe('2026-03-05');
    expect(JSON.parse(localStorage.getItem(PREFERENCES_STORAGE_KEY) ?? '{}')).toMatchObject({
      numberFormat: 'en',
      dateFormat: 'yyyy-MM-dd',
    });
  });

  it('hydrates the active section from the query param and shows workspace info', () => {
    TestBed.resetTestingModule();
    const queryParamMap = convertToParamMap({ section: 'workspace' });
    TestBed.configureTestingModule({
      imports: [SettingsPage],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        {
          provide: ActivatedRoute,
          useValue: { snapshot: { queryParamMap }, queryParamMap: of(queryParamMap) },
        },
      ],
    });
    http = TestBed.inject(HttpTestingController);
    TestBed.inject(TokenStore).setSession({
      accessToken: 'token',
      expiresAt: new Date(Date.now() + 60 * 60 * 1000).toISOString(),
      user: { id: 'u1', username: 'dev', telegramUserId: 42 },
    });
    TestBed.inject(WorkspaceStore).set(
      [{ workspaceId: 'ws-1', name: 'Тестовое пространство', role: 'owner' }],
      'ws-1',
    );

    const fixture = TestBed.createComponent(SettingsPage);
    fixture.detectChanges();
    flushInitial({
      wb: { configured: true, isActive: true, updatedAt: '2026-12-27T10:00:00Z' },
    });
    http.expectOne('/api/v1/workspaces/ws-1/members').flush([
      {
        userId: 'u1',
        username: 'dev',
        role: 'owner',
        isActive: true,
        joinedAt: '2026-12-27T10:00:00Z',
      },
    ]);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;

    const activeLink = element.querySelector<HTMLAnchorElement>(
      'a.settings-nav-link.settings-nav-link-active',
    );
    expect(activeLink?.getAttribute('href')).toBe('/settings?section=workspace');
    expect(activeLink?.getAttribute('aria-current')).toBe('page');

    const workspace = element.querySelector<HTMLElement>('#settings-workspace')!;
    const text = workspace.textContent ?? '';
    expect(text).toContain('MP Analytics');
    expect(text).toContain('dev');
    expect(text).toContain('МСК (UTC+3)');
    expect(text).toContain('₽');
    expect(text).toContain('Wildberries');
    expect(text).toContain('Подключён');
    expect(text).toContain('Ozon');
    expect(text).toContain('Не настроен');
    expect(workspace.querySelector('a[href="/settings?section=connections"]')).not.toBeNull();
    expect(workspace.querySelector('a[href="/settings?section=sync"]')).not.toBeNull();
  });
});
