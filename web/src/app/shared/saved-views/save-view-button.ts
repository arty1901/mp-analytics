import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import {
  SavedViewsService,
  type SavedViewSection,
} from '../../core/saved-views/saved-views.service';
import { SavedViewDialog, type SavedViewFormValue } from './saved-view-dialog';

@Component({
  selector: 'app-save-view-button',
  imports: [MatButtonModule, RouterLink, SavedViewDialog],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <button mat-stroked-button type="button" class="save-view-button" (click)="open.set(true)">
      {{ label() }}
    </button>
    @if (status()) {
      <span class="save-view-status" role="status">
        {{ status() }}
        <a routerLink="/views">Открыть список</a>
      </span>
    }
    <app-saved-view-dialog
      [open]="open()"
      [title]="dialogTitle()"
      (closed)="open.set(false)"
      (submitted)="save($event)"
    />
  `,
  styles: `
    :host {
      display: inline-flex;
      flex-wrap: wrap;
      align-items: center;
      gap: var(--space-2);
    }

    .save-view-status {
      color: var(--color-success);
      font: var(--type-body-sm);
    }

    .save-view-status a {
      color: var(--link-fg);
    }
  `,
})
export class SaveViewButton {
  private readonly savedViews = inject(SavedViewsService);

  readonly section = input.required<SavedViewSection>();
  readonly route = input.required<string>();
  readonly queryParams = input<Record<string, string>>({});
  readonly dataset = input<string | undefined>(undefined);
  readonly metricIds = input<string[] | undefined>(undefined);
  readonly groupBy = input<string | undefined>(undefined);
  readonly chartType = input<string | undefined>(undefined);
  readonly label = input('Сохранить представление');
  readonly dialogTitle = input('Сохранить представление');

  protected readonly open = signal(false);
  protected readonly status = signal<string | null>(null);

  protected save(value: SavedViewFormValue): void {
    const view = this.savedViews.create({
      name: value.name,
      description: value.description || undefined,
      section: this.section(),
      route: this.route(),
      queryParams: { ...this.queryParams() },
      dataset: this.dataset(),
      metricIds: this.metricIds(),
      groupBy: this.groupBy(),
      chartType: this.chartType(),
      periodMode: value.periodMode,
      favorites: value.favorites,
    });
    this.open.set(false);
    this.status.set(`Представление «${view.name}» сохранено`);
  }
}
