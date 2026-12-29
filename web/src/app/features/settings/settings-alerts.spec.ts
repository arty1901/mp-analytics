import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { vi } from 'vitest';
import type { AlertEvent, AlertRule, SyncStatusResponse } from '../../core/api/api.models';
import { TokenStore } from '../../core/auth/token-store';
import { WorkspaceStore } from '../../core/workspace/workspace-store';
import { SettingsPage } from './settings-page';

function syncStatus(overrides: Partial<SyncStatusResponse> = {}): SyncStatusResponse {
  return {
    account: { id: 'account-1', marketplace: 'wb', isActive: true, hasCredentials: true },
    activeRun: null,
    latestRun: null,
    lastSuccessfulFull: null,
    lastSuccessfulOrdersStocks: null,
    recentRuns: [],
    freshness: {
      productsUpdatedAt: null,
      pricesCapturedAt: null,
      stocksCapturedAt: null,
      ordersSyncedAt: null,
      salesSyncedAt: null,
      adsSyncedAt: null,
      funnelSyncedAt: null,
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

function alertRule(overrides: Partial<AlertRule> = {}): AlertRule {
  return {
    id: 'rule-1',
    type: 'oos',
    typeLabel: 'OOS (нет в наличии)',
    name: 'Контроль OOS',
    marketplace: 'wb',
    isEnabled: true,
    threshold: 1,
    windowDays: 7,
    cooldownMinutes: 60,
    chatId: null,
    lastTriggeredAt: null,
    createdBy: 'user-1',
    createdAt: '2026-12-27T09:00:00Z',
    updatedAt: '2026-12-27T09:00:00Z',
    ...overrides,
  };
}

function alertEvent(overrides: Partial<AlertEvent> = {}): AlertEvent {
  return {
    id: 'event-1',
    ruleId: 'rule-1',
    type: 'price_low',
    typeLabel: 'Цена ниже порога',
    severity: 'warning',
    marketplace: 'ozon',
    title: 'Цена ниже порога',
    message: 'Цены: 1 SKU дешевле порога 500,00 ₽',
    triggerValue: 450,
    thresholdValue: 500,
    entityKey: 'OZ-1',
    triggeredAt: '2026-12-27T10:00:00Z',
    deliveredAt: '2026-12-27T10:00:01Z',
    deliveryError: null,
    ...overrides,
  };
}

describe('SettingsPage alerts', () => {
  let http: HttpTestingController;

  beforeEach(() => {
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
      [{ workspaceId: 'ws-1', name: 'Тестовое пространство', role: 'editor' }],
      'ws-1',
    );
  });

  afterEach(() => {
    vi.restoreAllMocks();
    http.verify();
  });

  function expectEvents(limit = '20') {
    return http.expectOne(
      (request) => request.url === '/api/v1/alerts/events' && request.params.get('limit') === limit,
    );
  }

  function flushInitial(rules: AlertRule[] = [], events: AlertEvent[] = []): void {
    http
      .expectOne('/api/v1/settings/wb/token')
      .flush({ configured: false, isActive: false, updatedAt: null });
    http.expectOne('/api/v1/settings/ozon/credentials').flush({
      configured: false,
      isActive: false,
      hasPerformanceKey: false,
      updatedAt: null,
    });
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
    http.expectOne('/api/v1/alerts/rules').flush(rules);
    expectEvents().flush(events);
  }

  it('renders alert rules with switches and the events journal', async () => {
    const fixture = TestBed.createComponent(SettingsPage);
    fixture.detectChanges();
    flushInitial(
      [alertRule()],
      [
        alertEvent(),
        alertEvent({
          id: 'event-2',
          severity: 'critical',
          title: 'Ошибка синхронизации',
          deliveredAt: null,
          deliveryError: 'Telegram недоступен',
        }),
      ],
    );
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    const text = element.textContent ?? '';
    const ruleElement = element.querySelector<HTMLElement>('.alert-rule')!;
    const ruleSwitch = ruleElement.querySelector<HTMLButtonElement>('.alert-switch')!;

    expect(text).toContain('Контроль OOS');
    expect(text).toContain('OOS (нет в наличии)');
    expect(text).toContain('OOS-дней ≥ 1 дн.');
    expect(text).toContain('Порог (дн.): OOS-дней ≥');
    expect(text).toContain('период наблюдения 7 дн.');
    expect(text).toContain('интервал между повторами 60 мин.');
    expect(ruleSwitch.getAttribute('role')).toBe('switch');
    expect(ruleSwitch.getAttribute('aria-checked')).toBe('true');
    expect(ruleSwitch.getAttribute('aria-label')).toContain('Выключить правило');
    expect(text).toContain('Цена ниже порога');
    expect(text).toContain('Предупреждение');
    expect(text).toContain('Критично');
    expect(text).toContain('Не доставлен: Telegram недоступен');
    expect(text).toContain('Доставлен 27.12.2026 13:00');
  });

  it('validates and creates an alert rule', async () => {
    const fixture = TestBed.createComponent(SettingsPage);
    fixture.detectChanges();
    flushInitial([], []);
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    const typeSelect = element.querySelector<HTMLSelectElement>('select[name="alertType"]')!;
    const nameInput = element.querySelector<HTMLInputElement>('input[name="alertName"]')!;
    const marketplaceSelect = element.querySelector<HTMLSelectElement>(
      'select[name="alertMarketplace"]',
    )!;
    const thresholdInput = element.querySelector<HTMLInputElement>('input[name="alertThreshold"]')!;
    const windowInput = element.querySelector<HTMLInputElement>('input[name="alertWindowDays"]')!;
    const cooldownInput = element.querySelector<HTMLInputElement>(
      'input[name="alertCooldownMinutes"]',
    )!;
    const chatInput = element.querySelector<HTMLInputElement>('input[name="alertChatId"]')!;
    const createButton = element.querySelector<HTMLButtonElement>(
      '.alerts-form-card mat-card-actions button',
    )!;

    typeSelect.value = 'drr_high';
    typeSelect.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    expect(thresholdInput.value).toBe('25');

    thresholdInput.value = '25.555';
    thresholdInput.dispatchEvent(new Event('input'));
    createButton.click();
    fixture.detectChanges();
    expect(element.textContent).toContain('Укажите корректный порог');
    expect(thresholdInput.getAttribute('aria-invalid')).toBe('true');
    expect(thresholdInput.getAttribute('aria-describedby')).toBe('alert-threshold-error');
    http.expectNone('/api/v1/alerts/rules');

    thresholdInput.value = '28';
    thresholdInput.dispatchEvent(new Event('input'));
    windowInput.value = '0';
    windowInput.dispatchEvent(new Event('input'));
    createButton.click();
    fixture.detectChanges();
    expect(element.textContent).toContain('Период наблюдения должен быть от 1 до 90 дней');
    expect(windowInput.getAttribute('aria-describedby')).toBe('alert-window-days-error');

    windowInput.value = '14';
    windowInput.dispatchEvent(new Event('input'));
    cooldownInput.value = '30';
    cooldownInput.dispatchEvent(new Event('input'));
    chatInput.value = 'abc';
    chatInput.dispatchEvent(new Event('input'));
    createButton.click();
    fixture.detectChanges();
    expect(element.textContent).toContain('Некорректный ID чата получателя');
    expect(chatInput.getAttribute('aria-describedby')).toBe('alert-chat-id-error');

    nameInput.value = 'ДРР контроль';
    nameInput.dispatchEvent(new Event('input'));
    marketplaceSelect.value = 'ozon';
    marketplaceSelect.dispatchEvent(new Event('change'));
    chatInput.value = '123456';
    chatInput.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    createButton.click();
    const createRequest = http.expectOne('/api/v1/alerts/rules');
    expect(createRequest.request.method).toBe('POST');
    expect(createRequest.request.body).toEqual({
      type: 'drr_high',
      name: 'ДРР контроль',
      marketplace: 'ozon',
      isEnabled: true,
      threshold: 28,
      windowDays: 14,
      cooldownMinutes: 30,
      chatId: 123456,
    });
    const created = alertRule({
      id: 'rule-2',
      type: 'drr_high',
      typeLabel: 'Высокий ДРР',
      name: 'ДРР контроль',
      marketplace: 'ozon',
      threshold: 28,
      windowDays: 14,
      cooldownMinutes: 30,
      chatId: 123456,
    });
    createRequest.flush(created);
    http.expectOne('/api/v1/alerts/rules').flush([created]);
    fixture.detectChanges();
    await fixture.whenStable();
    expect(element.textContent).toContain('Правило создано');
    expect(element.textContent).toContain('ДРР контроль');
    expect(thresholdInput.value).toBe('1');
  });

  it('toggles, edits and deletes an alert rule', async () => {
    const fixture = TestBed.createComponent(SettingsPage);
    fixture.detectChanges();
    flushInitial([alertRule()], []);
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    (element.querySelector('.alert-switch') as HTMLButtonElement).click();
    const toggleRequest = http.expectOne('/api/v1/alerts/rules/rule-1');
    expect(toggleRequest.request.method).toBe('PUT');
    expect(toggleRequest.request.body).toEqual({
      type: 'oos',
      name: 'Контроль OOS',
      marketplace: 'wb',
      isEnabled: false,
      threshold: 1,
      windowDays: 7,
      cooldownMinutes: 60,
      chatId: null,
    });
    toggleRequest.flush(alertRule({ isEnabled: false }));
    fixture.detectChanges();
    expect(element.querySelector('.alert-switch')?.textContent).toContain('Выкл');

    const editButton = Array.from(
      element.querySelectorAll<HTMLButtonElement>('.alert-rule-actions button'),
    ).find((button) => button.textContent?.trim() === 'Изменить')!;
    editButton.click();
    fixture.detectChanges();
    await fixture.whenStable();
    expect(element.textContent).toContain('Редактирование правила');
    const typeSelect = element.querySelector<HTMLSelectElement>('select[name="alertType"]')!;
    expect(document.activeElement).toBe(typeSelect);
    const thresholdInput = element.querySelector<HTMLInputElement>('input[name="alertThreshold"]')!;
    expect(thresholdInput.value).toBe('1');
    thresholdInput.value = '2.5';
    thresholdInput.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    const saveButton = element.querySelector<HTMLButtonElement>(
      '.alerts-form-card mat-card-actions button',
    )!;
    saveButton.click();
    const updateRequest = http.expectOne('/api/v1/alerts/rules/rule-1');
    expect(updateRequest.request.method).toBe('PUT');
    expect(updateRequest.request.body).toMatchObject({
      type: 'oos',
      name: 'Контроль OOS',
      marketplace: 'wb',
      isEnabled: false,
      threshold: 2.5,
    });
    updateRequest.flush(alertRule({ isEnabled: false, threshold: 2.5 }));
    http.expectOne('/api/v1/alerts/rules').flush([alertRule({ isEnabled: false, threshold: 2.5 })]);
    fixture.detectChanges();
    await fixture.whenStable();
    expect(element.textContent).toContain('Правило обновлено');

    const deleteButton = Array.from(
      element.querySelectorAll<HTMLButtonElement>('.alert-rule-actions button'),
    ).find((button) => button.textContent?.trim() === 'Удалить')!;
    deleteButton.click();
    fixture.detectChanges();
    const confirmButton = Array.from(
      element.querySelectorAll<HTMLButtonElement>('.alert-rule-actions button'),
    ).find((button) => button.textContent?.trim() === 'Подтвердить')!;
    confirmButton.click();
    const deleteRequest = http.expectOne('/api/v1/alerts/rules/rule-1');
    expect(deleteRequest.request.method).toBe('DELETE');
    deleteRequest.flush(null);
    expectEvents().flush([]);
    fixture.detectChanges();
    await fixture.whenStable();
    expect(element.textContent).toContain('Правило удалено');
    expect(element.querySelector('.alert-rule')).toBeNull();
  });

  it('moves focus to delete confirmation and restores it on cancel', async () => {
    const fixture = TestBed.createComponent(SettingsPage);
    fixture.detectChanges();
    flushInitial([alertRule()], []);
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    const actionButton = (label: string) =>
      Array.from(element.querySelectorAll<HTMLButtonElement>('.alert-rule-actions button')).find(
        (button) => button.textContent?.trim() === label,
      );

    actionButton('Удалить')!.click();
    fixture.detectChanges();
    await fixture.whenStable();
    const confirmButton = actionButton('Подтвердить')!;
    expect(document.activeElement).toBe(confirmButton);

    actionButton('Отмена')!.click();
    fixture.detectChanges();
    await fixture.whenStable();
    expect(document.activeElement).toBe(actionButton('Удалить'));
  });

  it('ignores stale alert rules and events responses', async () => {
    const fixture = TestBed.createComponent(SettingsPage);
    fixture.detectChanges();
    http
      .expectOne('/api/v1/settings/wb/token')
      .flush({ configured: false, isActive: false, updatedAt: null });
    http.expectOne('/api/v1/settings/ozon/credentials').flush({
      configured: false,
      isActive: false,
      hasPerformanceKey: false,
      updatedAt: null,
    });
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
    const staleRules = http.expectOne('/api/v1/alerts/rules');
    const staleEvents = expectEvents();
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;

    (element.querySelector('.alerts-card mat-card-actions button') as HTMLButtonElement).click();
    http.expectOne('/api/v1/alerts/check').flush({
      rulesChecked: 1,
      triggered: 0,
      delivered: 0,
      skipped: 0,
      errors: 0,
      checkedAt: '2026-12-27T10:00:00Z',
      events: [],
    });
    const freshRules = http.expectOne('/api/v1/alerts/rules');
    const freshEvents = expectEvents();
    freshRules.flush([alertRule({ name: 'Свежее правило' })]);
    freshEvents.flush([alertEvent({ title: 'Свежее событие' })]);
    staleRules.flush([alertRule({ id: 'old', name: 'Устаревшее правило' })]);
    staleEvents.flush([alertEvent({ id: 'old', title: 'Устаревшее событие' })]);
    fixture.detectChanges();
    await fixture.whenStable();

    expect(element.textContent).toContain('Свежее правило');
    expect(element.textContent).not.toContain('Устаревшее правило');
    expect(element.textContent).toContain('Свежее событие');
    expect(element.textContent).not.toContain('Устаревшее событие');
  });

  it('runs a check, reloads rules and events and shows conflict errors', async () => {
    const fixture = TestBed.createComponent(SettingsPage);
    fixture.detectChanges();
    flushInitial([alertRule()], []);
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    const checkButton = element.querySelector<HTMLButtonElement>(
      '.alerts-card mat-card-actions button',
    )!;

    checkButton.click();
    const checkRequest = http.expectOne('/api/v1/alerts/check');
    expect(checkRequest.request.method).toBe('POST');
    checkRequest.flush({
      rulesChecked: 1,
      triggered: 1,
      delivered: 1,
      skipped: 0,
      errors: 0,
      checkedAt: '2026-12-27T10:00:00Z',
      events: [alertEvent()],
    });
    http
      .expectOne('/api/v1/alerts/rules')
      .flush([alertRule({ lastTriggeredAt: '2026-12-27T10:00:00Z' })]);
    expectEvents().flush([alertEvent()]);
    fixture.detectChanges();
    await fixture.whenStable();
    expect(element.textContent).toContain(
      'Проверка завершена: правил 1, сработало 1, доставлено 1, пропущено 0, ошибок 0.',
    );
    expect(element.textContent).toContain('срабатывало 27.12.2026 13:00');
    expect(element.textContent).toContain('Цена ниже порога');

    checkButton.click();
    http
      .expectOne('/api/v1/alerts/check')
      .flush(
        { title: 'Проверка алертов уже выполняется' },
        { status: 409, statusText: 'Conflict' },
      );
    fixture.detectChanges();
    expect(element.textContent).toContain('Проверка алертов уже выполняется');
  });
});
