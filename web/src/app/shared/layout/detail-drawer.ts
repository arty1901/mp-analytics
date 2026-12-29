import { A11yModule } from '@angular/cdk/a11y';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  effect,
  inject,
  input,
  output,
  viewChild,
} from '@angular/core';

@Component({
  selector: 'app-detail-drawer',
  imports: [A11yModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (open()) {
      <div class="drawer-layer">
        <div class="drawer-backdrop" aria-hidden="true" (click)="close()"></div>
        <aside
          class="detail-drawer"
          role="dialog"
          aria-modal="true"
          [attr.aria-labelledby]="titleId"
          tabindex="-1"
          cdkTrapFocus
        >
          <header class="drawer-header">
            <div class="drawer-heading">
              <h2 [id]="titleId">{{ title() }}</h2>
              @if (subtitle()) {
                <p class="drawer-subtitle">{{ subtitle() }}</p>
              }
            </div>
            <button
              #closeButton
              type="button"
              class="drawer-close"
              aria-label="Закрыть панель"
              (click)="close()"
            >
              ×
            </button>
          </header>
          <div class="drawer-body">
            <ng-content />
          </div>
        </aside>
      </div>
    }
  `,
  styles: `
    .drawer-layer {
      position: fixed;
      inset: 0;
      z-index: var(--z-drawer);
      display: flex;
      justify-content: flex-end;
    }

    .drawer-backdrop {
      position: absolute;
      inset: 0;
      background: var(--color-overlay);
    }

    .detail-drawer {
      position: relative;
      display: flex;
      flex-direction: column;
      width: min(100%, var(--drawer-width));
      height: 100%;
      border-left: 1px solid var(--drawer-border);
      background: var(--drawer-bg);
      box-shadow: var(--drawer-shadow);
      color: var(--color-text);
      outline: none;
    }

    .drawer-header {
      display: flex;
      align-items: flex-start;
      justify-content: space-between;
      gap: var(--space-3);
      padding: var(--drawer-header-padding);
      border-bottom: 1px solid var(--color-border-subtle);
    }

    .drawer-heading {
      min-width: 0;
    }

    .drawer-heading h2 {
      margin: 0;
      font: var(--type-card-title);
      overflow-wrap: anywhere;
    }

    .drawer-subtitle {
      margin: var(--space-1) 0 0;
      color: var(--color-text-muted);
      font: var(--type-body-sm);
    }

    .drawer-close {
      display: inline-flex;
      flex: none;
      align-items: center;
      justify-content: center;
      width: var(--size-touch-target);
      height: var(--size-touch-target);
      border: 1px solid transparent;
      border-radius: var(--primitive-radius-sm);
      background: transparent;
      color: var(--color-text-muted);
      font-size: var(--primitive-font-size-xl);
      line-height: 1;
      cursor: pointer;
      transition: background-color var(--motion-duration-fast) var(--motion-easing-standard);
    }

    .drawer-close:hover {
      background: var(--button-ghost-hover-bg);
      color: var(--color-text);
    }

    .drawer-body {
      flex: 1;
      padding: var(--drawer-body-padding);
      overflow-y: auto;
      overscroll-behavior: contain;
    }
  `,
})
export class DetailDrawer {
  readonly open = input(false);
  readonly title = input('');
  readonly subtitle = input('');
  readonly closed = output<void>();

  protected readonly titleId = 'detail-drawer-title';
  private readonly closeButton = viewChild<ElementRef<HTMLButtonElement>>('closeButton');
  private previouslyFocused: HTMLElement | null = null;
  private readonly handleKeydown = (event: KeyboardEvent): void => {
    if (event.key === 'Escape' && this.open()) {
      event.preventDefault();
      this.close();
    }
  };

  constructor() {
    effect(() => {
      if (this.open()) {
        this.previouslyFocused =
          document.activeElement instanceof HTMLElement ? document.activeElement : null;
        document.addEventListener('keydown', this.handleKeydown);
        queueMicrotask(() => this.closeButton()?.nativeElement.focus());
      } else {
        document.removeEventListener('keydown', this.handleKeydown);
        this.restoreFocus();
      }
    });

    inject(DestroyRef).onDestroy(() => {
      document.removeEventListener('keydown', this.handleKeydown);
    });
  }

  protected close(): void {
    this.closed.emit();
  }

  private restoreFocus(): void {
    const target = this.previouslyFocused;
    this.previouslyFocused = null;
    if (target?.isConnected) {
      target.focus();
    }
  }
}
