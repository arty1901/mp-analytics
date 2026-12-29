import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import type { AlertEvent } from '../../core/api/api.models';
import { NotificationsPanel } from './notifications-panel';

@Component({
  imports: [NotificationsPanel],
  template: `<button type="button" class="trigger" (click)="closed.set(true)">f</button
    ><app-notifications-panel (closed)="closed.set(true)" />`,
})
class Host {
  readonly closed = signal(false);
}

function alertEvent(overrides: Partial<AlertEvent> = {}): AlertEvent {
  return {
    id: 'event-1',
    ruleId: 'rule-1',
    type: 'drr_high',
    typeLabel: 'ДРР выше лимита',
    severity: 'critical',
    marketplace: 'wb',
    title: 'ДРР превысил порог',
    message: 'Кампания 701001: ДРР 28% при пороге 20%',
    triggerValue: 28,
    thresholdValue: 20,
    entityKey: 'campaign:701001',
    triggeredAt: '2026-12-29T08:15:00Z',
    deliveredAt: null,
    deliveryError: null,
    ...overrides,
  };
}

describe('NotificationsPanel', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      imports: [Host],
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  function create() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    return fixture;
  }

  function expectEvents() {
    const request = http.expectOne(
      (candidate) =>
        candidate.url === '/api/v1/alerts/events' && candidate.params.get('limit') === '8',
    );
    expect(request.request.method).toBe('GET');
    return request;
  }

  it('shows loading, then renders alert events and the settings link', () => {
    const fixture = create();
    const element = fixture.nativeElement as HTMLElement;

    expect(element.querySelector('[role="status"]')?.textContent).toContain('Загружаем');
    expectEvents().flush([alertEvent()]);
    fixture.detectChanges();

    const item = element.querySelector('.notification-item')!;
    expect(item.textContent).toContain('ДРР превысил порог');
    expect(item.textContent).toContain('28% при пороге 20%');
    expect(item.textContent).toContain('Критично');
    expect(item.getAttribute('data-severity')).toBe('critical');
    expect(element.querySelector('.notifications-settings-link')?.getAttribute('href')).toContain(
      '/settings?section=alerts',
    );
    expect(element.querySelector('.notifications-settings-link')?.textContent).toContain(
      'Настроить алерты',
    );

    element.querySelector<HTMLButtonElement>('.notifications-close')!.click();
    expect(fixture.componentInstance.closed()).toBe(true);
  });

  it('shows an empty state when there are no events', () => {
    const fixture = create();
    expectEvents().flush([]);
    fixture.detectChanges();

    expect(fixture.nativeElement.textContent).toContain('Уведомлений пока нет');
  });

  it('shows an error with retry', () => {
    const fixture = create();
    expectEvents().flush('fail', { status: 500, statusText: 'Server Error' });
    fixture.detectChanges();

    expect(fixture.nativeElement.querySelector('[role="alert"]')?.textContent).toContain(
      'Не удалось загрузить уведомления',
    );
    (fixture.nativeElement as HTMLElement)
      .querySelector<HTMLButtonElement>('.notifications-retry')!
      .click();
    expectEvents().flush([]);
    fixture.detectChanges();
    expect(fixture.nativeElement.textContent).toContain('Уведомлений пока нет');
  });
});
