import {
  ChangeDetectionStrategy,
  Component,
  computed,
  input,
  output,
  signal,
  type WritableSignal,
} from '@angular/core';
import { MatButtonModule } from '@angular/material/button';

export const TABLE_PAGE_SIZE = 20;

export interface TablePager {
  readonly shown: WritableSignal<number>;
  readonly step: number;
  readonly showMore: () => void;
  readonly reset: () => void;
  readonly slice: <T>(rows: readonly T[]) => T[];
}

export function createTablePager(step: number = TABLE_PAGE_SIZE): TablePager {
  const shown = signal(step);
  return {
    shown,
    step,
    showMore: () => shown.update((value) => value + step),
    reset: () => shown.set(step),
    slice: <T>(rows: readonly T[]) => rows.slice(0, shown()),
  };
}

@Component({
  selector: 'app-show-more',
  imports: [MatButtonModule],
  templateUrl: './show-more.html',
  styleUrl: './show-more.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ShowMore {
  readonly shown = input.required<number>();
  readonly total = input.required<number>();
  readonly step = input(TABLE_PAGE_SIZE);

  readonly showMore = output<void>();

  protected readonly isLimited = computed(() => this.total() > this.step());
  protected readonly visible = computed(() => Math.min(this.shown(), this.total()));
  protected readonly hasMore = computed(() => this.visible() < this.total());
  protected readonly nextCount = computed(() =>
    Math.min(this.step(), this.total() - this.visible()),
  );
}
