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
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import type { SavedViewPeriodMode } from '../../core/saved-views/saved-views.service';

export interface SavedViewFormValue {
  name: string;
  description: string;
  favorites: boolean;
  periodMode: SavedViewPeriodMode;
}

@Component({
  selector: 'app-saved-view-dialog',
  imports: [A11yModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (open()) {
      <div class="dialog-layer">
        <div class="dialog-backdrop" aria-hidden="true" (click)="close()"></div>
        <section
          class="dialog-panel"
          role="dialog"
          aria-modal="true"
          [attr.aria-labelledby]="titleId"
          cdkTrapFocus
        >
          <h2 [id]="titleId">{{ title() }}</h2>
          <form class="saved-view-form" novalidate (submit)="submit($event)">
            <label class="field">
              <span>Название</span>
              <input
                #nameInput
                class="saved-view-name"
                name="name"
                type="text"
                autocomplete="off"
                [value]="nameDraft()"
                [attr.aria-invalid]="error() ? 'true' : null"
                [attr.aria-describedby]="error() ? 'saved-view-name-error' : null"
                (input)="onNameInput($event)"
              />
            </label>
            @if (error()) {
              <p id="saved-view-name-error" class="field-error" role="alert">{{ error() }}</p>
            }
            <label class="field">
              <span>Описание</span>
              <textarea
                class="saved-view-description"
                name="description"
                rows="2"
                [value]="descriptionDraft()"
                (input)="onDescriptionInput($event)"
              ></textarea>
            </label>
            @if (showPeriodMode()) {
              <label class="field">
                <span>Период при открытии</span>
                <select
                  class="saved-view-period-mode"
                  name="periodMode"
                  [value]="periodModeDraft()"
                  (change)="onPeriodModeChange($event)"
                >
                  <option value="relative" [selected]="periodModeDraft() === 'relative'">
                    Относительный (пересчитывается при открытии)
                  </option>
                  <option value="fixed" [selected]="periodModeDraft() === 'fixed'">
                    Фиксированные даты
                  </option>
                </select>
              </label>
            }
            <label class="checkbox-field">
              <input
                class="saved-view-favorite"
                type="checkbox"
                name="favorites"
                [checked]="favoriteDraft()"
                (change)="onFavoriteChange($event)"
              />
              <span>Добавить в избранное</span>
            </label>
            <div class="dialog-actions">
              <button type="button" class="saved-view-cancel dialog-button" (click)="close()">
                Отмена
              </button>
              <button type="submit" class="saved-view-submit dialog-button primary">
                {{ submitLabel() }}
              </button>
            </div>
          </form>
        </section>
      </div>
    }
  `,
  styles: `
    .dialog-layer {
      position: fixed;
      inset: 0;
      z-index: var(--z-dialog);
      display: grid;
      padding: var(--space-4);
      place-items: center;
    }

    .dialog-backdrop {
      position: absolute;
      inset: 0;
      background: var(--color-overlay);
    }

    .dialog-panel {
      position: relative;
      width: min(100%, var(--dialog-width));
      max-height: calc(100dvh - 2 * var(--space-4));
      overflow-y: auto;
      padding: var(--dialog-padding);
      border: 1px solid var(--popover-border);
      border-radius: var(--dialog-radius);
      background: var(--dialog-bg);
      box-shadow: var(--dialog-shadow);
      color: var(--color-text);
    }

    .dialog-panel h2 {
      margin: 0 0 var(--space-4);
      font: var(--type-section-title);
    }

    .saved-view-form {
      display: flex;
      flex-direction: column;
      gap: var(--space-3);
    }

    .field {
      display: flex;
      flex-direction: column;
      gap: var(--space-1);
      color: var(--input-label-fg);
      font: var(--type-label-sm);
    }

    .field input,
    .field textarea,
    .field select {
      box-sizing: border-box;
      width: 100%;
      min-height: var(--input-min-height);
      padding: var(--input-padding-y) var(--input-padding-x);
      border: 1px solid var(--input-border);
      border-radius: var(--input-radius);
      background: var(--input-bg);
      color: var(--input-fg);
      font: var(--type-body-lg);
    }

    .field textarea {
      resize: vertical;
    }

    .field input:focus-visible,
    .field textarea:focus-visible,
    .field select:focus-visible {
      border-color: var(--input-focus-border);
    }

    .field input[aria-invalid='true'] {
      border-color: var(--input-error-border);
    }

    .checkbox-field {
      display: inline-flex;
      min-height: var(--size-touch-target);
      align-items: center;
      gap: var(--space-2);
      color: var(--color-text);
      font: var(--type-body);
      cursor: pointer;
    }

    .checkbox-field input {
      width: 1.125rem;
      height: 1.125rem;
      accent-color: var(--color-accent);
    }

    .dialog-actions {
      display: flex;
      flex-wrap: wrap;
      justify-content: flex-end;
      gap: var(--space-2);
      margin-top: var(--space-1);
    }

    .dialog-button {
      min-height: var(--button-min-height);
      padding: var(--space-2) var(--space-4);
      border-radius: var(--button-radius);
      font: var(--button-font);
      cursor: pointer;
    }

    .dialog-button:not(.primary) {
      border: 1px solid var(--button-outline-border);
      background: transparent;
      color: var(--button-outline-fg);
    }

    .dialog-button.primary {
      border: 1px solid var(--button-primary-bg);
      background: var(--button-primary-bg);
      color: var(--button-primary-fg);
    }
  `,
})
export class SavedViewDialog {
  readonly open = input(false);
  readonly title = input('Сохранить представление');
  readonly initialName = input('');
  readonly initialDescription = input('');
  readonly initialFavorite = input(false);
  readonly initialPeriodMode = input<SavedViewPeriodMode>('relative');
  readonly showPeriodMode = input(true);
  readonly submitLabel = input('Сохранить');

  readonly closed = output<void>();
  readonly submitted = output<SavedViewFormValue>();

  protected readonly titleId = 'saved-view-dialog-title';
  protected readonly nameDraft = signal('');
  protected readonly descriptionDraft = signal('');
  protected readonly favoriteDraft = signal(false);
  protected readonly periodModeDraft = signal<SavedViewPeriodMode>('relative');
  protected readonly error = signal<string | null>(null);
  private readonly nameInput = viewChild<ElementRef<HTMLInputElement>>('nameInput');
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
        untracked(() => {
          this.nameDraft.set(this.initialName());
          this.descriptionDraft.set(this.initialDescription());
          this.favoriteDraft.set(this.initialFavorite());
          this.periodModeDraft.set(this.initialPeriodMode());
          this.error.set(null);
          this.previouslyFocused =
            document.activeElement instanceof HTMLElement ? document.activeElement : null;
          document.addEventListener('keydown', this.handleKeydown);
          queueMicrotask(() => this.nameInput()?.nativeElement.focus());
        });
      } else {
        document.removeEventListener('keydown', this.handleKeydown);
        this.restoreFocus();
      }
    });

    inject(DestroyRef).onDestroy(() => {
      document.removeEventListener('keydown', this.handleKeydown);
    });
  }

  protected onNameInput(event: Event): void {
    this.nameDraft.set((event.target as HTMLInputElement).value);
    if (this.error()) {
      this.error.set(null);
    }
  }

  protected onDescriptionInput(event: Event): void {
    this.descriptionDraft.set((event.target as HTMLTextAreaElement).value);
  }

  protected onFavoriteChange(event: Event): void {
    this.favoriteDraft.set((event.target as HTMLInputElement).checked);
  }

  protected onPeriodModeChange(event: Event): void {
    const value = (event.target as HTMLSelectElement).value;
    this.periodModeDraft.set(value === 'fixed' ? 'fixed' : 'relative');
  }

  protected submit(event: Event): void {
    event.preventDefault();
    const name = this.nameDraft().trim();
    if (!name) {
      this.error.set('Укажите название представления');
      this.nameInput()?.nativeElement.focus();
      return;
    }

    this.submitted.emit({
      name,
      description: this.descriptionDraft().trim(),
      favorites: this.favoriteDraft(),
      periodMode: this.periodModeDraft(),
    });
  }

  protected close(): void {
    this.closed.emit();
    this.restoreFocus();
  }

  private restoreFocus(): void {
    const target = this.previouslyFocused;
    this.previouslyFocused = null;
    if (target?.isConnected) {
      target.focus();
    }
  }
}
