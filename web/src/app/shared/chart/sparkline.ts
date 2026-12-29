import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

const VIEW_WIDTH = 100;
const VIEW_HEIGHT = 32;
const PADDING = 2;

@Component({
  selector: 'app-sparkline',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (hasData()) {
      <svg
        class="sparkline"
        [class.tone-accent]="tone() === 'accent'"
        [class.tone-positive]="tone() === 'positive'"
        [class.tone-negative]="tone() === 'negative'"
        [attr.viewBox]="'0 0 ' + viewWidth + ' ' + viewHeight"
        preserveAspectRatio="none"
        focusable="false"
        [attr.role]="ariaLabel() ? 'img' : null"
        [attr.aria-label]="ariaLabel() || null"
        [attr.aria-hidden]="ariaLabel() ? null : 'true'"
      >
        <polyline
          fill="none"
          stroke="currentColor"
          stroke-width="1.5"
          vector-effect="non-scaling-stroke"
          stroke-linejoin="round"
          stroke-linecap="round"
          [attr.points]="points()"
        />
      </svg>
    } @else {
      <span class="sparkline-empty" aria-hidden="true">—</span>
    }
  `,
  styles: `
    :host {
      display: block;
      width: 100%;
      height: var(--kpi-sparkline-height);
    }

    .sparkline {
      display: block;
      width: 100%;
      height: 100%;
      overflow: visible;
      color: var(--color-accent);
    }

    .tone-positive {
      color: var(--color-success);
    }

    .tone-negative {
      color: var(--color-danger);
    }

    .sparkline-empty {
      display: flex;
      align-items: center;
      height: 100%;
      color: var(--color-text-muted);
      font: var(--type-body-sm);
    }
  `,
})
export class Sparkline {
  readonly values = input<(number | null)[]>([]);
  readonly tone = input<'accent' | 'positive' | 'negative'>('accent');
  readonly ariaLabel = input('');

  protected readonly viewWidth = VIEW_WIDTH;
  protected readonly viewHeight = VIEW_HEIGHT;
  private readonly finiteValues = computed(() =>
    this.values().filter((value): value is number => value !== null && Number.isFinite(value)),
  );
  protected readonly hasData = computed(() => this.finiteValues().length > 0);
  protected readonly points = computed(() => {
    const values = this.finiteValues();
    if (values.length === 0) {
      return '';
    }

    const min = Math.min(...values);
    const max = Math.max(...values);
    const range = max - min;
    const innerWidth = VIEW_WIDTH - PADDING * 2;
    const innerHeight = VIEW_HEIGHT - PADDING * 2;

    return values
      .map((value, index) => {
        const x =
          values.length === 1
            ? VIEW_WIDTH / 2
            : PADDING + (index / (values.length - 1)) * innerWidth;
        const ratio = range === 0 ? 0.5 : (value - min) / range;
        const y = PADDING + (1 - ratio) * innerHeight;
        return `${round(x)},${round(y)}`;
      })
      .join(' ');
  });
}

function round(value: number): number {
  return Math.round(value * 100) / 100;
}
