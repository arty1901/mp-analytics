import { ChangeDetectionStrategy, Component, OnInit, inject, output, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { catchError, of } from 'rxjs';
import type { AlertEvent } from '../../core/api/api.models';
import { AlertsApi } from '../../core/api/alerts-api.service';
import { MskDateTimePipe } from '../../shared/format/msk-date.pipe';

@Component({
  selector: 'app-notifications-panel',
  imports: [MskDateTimePipe, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="notifications-panel" aria-label="Уведомления">
      <header class="notifications-head">
        <h2>Уведомления</h2>
        <button
          type="button"
          class="notifications-close"
          aria-label="Закрыть уведомления"
          (click)="closed.emit()"
        >
          ×
        </button>
      </header>
      @if (loading()) {
        <p class="notifications-state" role="status">Загружаем уведомления…</p>
      } @else if (error()) {
        <div class="notifications-error" role="alert">
          <p>{{ error() }}</p>
          <button type="button" class="notifications-retry" (click)="load()">Повторить</button>
        </div>
      } @else if (events().length === 0) {
        <p class="notifications-state notifications-empty">Событий пока нет</p>
      } @else {
        <ul class="notifications-list">
          @for (event of events(); track event.id) {
            <li class="notification-item" [attr.data-severity]="event.severity">
              <div class="notification-meta">
                <span class="notification-severity">{{ severityLabel(event.severity) }}</span>
                <time class="notification-time">{{ event.triggeredAt | appMskDateTime }}</time>
              </div>
              <p class="notification-title">{{ event.title }}</p>
              <p class="notification-message">{{ event.message }}</p>
            </li>
          }
        </ul>
      }
      <footer class="notifications-footer">
        <a
          class="notifications-settings-link"
          routerLink="/settings"
          [queryParams]="{ section: 'alerts' }"
          (click)="closed.emit()"
          >Все алерты в настройках</a
        >
      </footer>
    </section>
  `,
  styles: `
    :host {
      position: absolute;
      top: calc(100% + var(--space-2));
      right: 0;
      z-index: var(--z-dropdown);
      display: block;
      width: min(22rem, calc(100vw - var(--space-8)));
    }

    .notifications-panel {
      display: flex;
      flex-direction: column;
      max-height: min(26rem, 70dvh);
      overflow: hidden;
      border: 1px solid var(--popover-border);
      border-radius: var(--popover-radius);
      background: var(--popover-bg);
      box-shadow: var(--popover-shadow);
      color: var(--popover-fg);
    }

    .notifications-head {
      display: flex;
      align-items: center;
      justify-content: space-between;
      gap: var(--space-2);
      padding: var(--space-3) var(--space-4);
      border-bottom: 1px solid var(--color-border-subtle);
    }

    .notifications-head h2 {
      margin: 0;
      font: var(--type-card-title);
    }

    .notifications-close,
    .notifications-retry {
      min-height: var(--size-touch-target);
      padding: 0 var(--space-2);
      border: 1px solid transparent;
      border-radius: var(--primitive-radius-sm);
      background: transparent;
      color: var(--color-text-muted);
      font: var(--type-button);
      cursor: pointer;
    }

    .notifications-close {
      min-width: var(--size-touch-target);
      font-size: var(--primitive-font-size-xl);
      line-height: 1;
    }

    .notifications-close:hover,
    .notifications-retry:hover {
      background: var(--button-ghost-hover-bg);
      color: var(--color-text);
    }

    .notifications-state {
      margin: 0;
      padding: var(--space-4);
      color: var(--color-text-muted);
      font: var(--type-body);
    }

    .notifications-error {
      display: flex;
      flex-direction: column;
      gap: var(--space-2);
      padding: var(--space-4);
      color: var(--color-danger);
      font: var(--type-body-sm);
    }

    .notifications-error p {
      margin: 0;
    }

    .notifications-retry {
      align-self: flex-start;
      border-color: var(--button-outline-border);
      color: var(--button-outline-fg);
    }

    .notifications-list {
      margin: 0;
      padding: 0;
      overflow-y: auto;
      list-style: none;
    }

    .notification-item {
      display: flex;
      flex-direction: column;
      gap: var(--space-1);
      padding: var(--space-3) var(--space-4);
      border-bottom: 1px solid var(--color-border-subtle);
    }

    .notification-meta {
      display: flex;
      align-items: center;
      justify-content: space-between;
      gap: var(--space-2);
    }

    .notification-severity {
      padding: var(--space-0-5) var(--space-2);
      border-radius: var(--badge-radius);
      background: var(--badge-warning-bg);
      color: var(--badge-warning-fg);
      font: var(--type-badge);
    }

    .notification-item[data-severity='critical'] .notification-severity {
      background: var(--badge-danger-bg);
      color: var(--badge-danger-fg);
    }

    .notification-time {
      color: var(--color-text-muted);
      font: var(--type-body-sm);
    }

    .notification-title {
      margin: 0;
      font: var(--type-subtitle);
    }

    .notification-message {
      margin: 0;
      color: var(--color-text-muted);
      font: var(--type-body-sm);
    }

    .notifications-footer {
      padding: var(--space-2) var(--space-4) var(--space-3);
      border-top: 1px solid var(--color-border-subtle);
    }

    .notifications-settings-link {
      display: inline-flex;
      min-height: var(--size-touch-target);
      align-items: center;
      color: var(--link-fg);
      font: var(--type-label);
    }
  `,
})
export class NotificationsPanel implements OnInit {
  private readonly alertsApi = inject(AlertsApi);

  readonly closed = output<void>();
  protected readonly events = signal<AlertEvent[]>([]);
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);

  ngOnInit(): void {
    this.load();
  }

  protected load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.alertsApi
      .listEvents(8)
      .pipe(
        catchError(() => {
          this.error.set('Не удалось загрузить уведомления');
          return of([]);
        }),
      )
      .subscribe((events) => {
        this.events.set(events);
        this.loading.set(false);
      });
  }

  protected severityLabel(severity: string): string {
    if (severity === 'critical') {
      return 'Критично';
    }
    if (severity === 'warning') {
      return 'Предупреждение';
    }
    return severity;
  }
}
