import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  computed,
  effect,
  inject,
  input,
  viewChild,
} from '@angular/core';
import { TelegramService } from '../../core/telegram/telegram.service';
import { CountPipe } from '../format/count.pipe';
import { DecimalPipe } from '../format/decimal.pipe';
import { MoneyPipe } from '../format/money.pipe';
import { PercentPipe } from '../format/percent.pipe';
import type { BarChartConfig, ChartLike, LineChartDatasetInput } from './chart-factory';
import { ChartFactory } from './chart-factory';
import { resolveChartTheme, resolveSeriesColor } from './line-chart';

@Component({
  selector: 'app-bar-chart',
  imports: [CountPipe, DecimalPipe, MoneyPipe, PercentPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (hasData()) {
      <div class="bar-chart">
        <canvas #canvas [attr.aria-label]="ariaLabel()" role="img"></canvas>
        <div class="chart-data-table-wrap">
          <table class="chart-data-table">
            <caption>
              {{
                ariaLabel()
              }}
              — таблица значений
            </caption>
            <thead>
              <tr>
                <th scope="col">Категория</th>
                @for (dataset of datasets(); track dataset.label) {
                  <th scope="col">{{ dataset.label }}</th>
                }
              </tr>
            </thead>
            <tbody>
              @for (row of alternativeRows(); track row.key) {
                <tr>
                  <th scope="row">{{ row.label }}</th>
                  @for (cell of row.values; track cell.label) {
                    <td>
                      @if (cell.value === null) {
                        —
                      } @else if (cell.format === 'count') {
                        {{ cell.value | appCount }}
                      } @else if (cell.format === 'number') {
                        {{ cell.value | appDecimal }}
                      } @else if (cell.format === 'percent') {
                        {{ cell.value | appPercent }}
                      } @else {
                        {{ cell.value | appMoney }}
                      }
                    </td>
                  }
                </tr>
              }
            </tbody>
          </table>
        </div>
      </div>
    } @else {
      <p class="bar-chart-empty">Нет данных за период</p>
    }
  `,
  styles: `
    :host {
      display: block;
    }

    .bar-chart {
      position: relative;
      height: var(--chart-height);
    }

    .bar-chart-empty {
      margin: 0;
      padding: var(--space-6) 0;
      color: var(--chart-empty-fg);
      font: var(--type-body);
      text-align: center;
    }

    .chart-data-table-wrap {
      position: absolute;
      width: 1px;
      height: 1px;
      margin: -1px;
      padding: 0;
      overflow: hidden;
      clip: rect(0 0 0 0);
      clip-path: inset(50%);
      border: 0;
      white-space: nowrap;
    }
  `,
})
export class BarChart {
  readonly labels = input.required<string[]>();
  readonly datasets = input.required<LineChartDatasetInput[]>();
  readonly horizontal = input(false);
  readonly stacked = input(false);
  readonly ariaLabel = input('График');

  private readonly factory = inject(ChartFactory);
  private readonly telegram = inject(TelegramService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly canvasRef = viewChild<ElementRef<HTMLCanvasElement>>('canvas');
  private chart: ChartLike | null = null;
  private chartKey: string | null = null;

  protected readonly hasData = computed(
    () => this.labels().length > 0 && this.datasets().some((dataset) => dataset.data.length > 0),
  );
  protected readonly alternativeRows = computed(() =>
    this.labels().map((label, index) => ({
      key: `${index}:${label}`,
      label,
      values: this.datasets().map((dataset) => ({
        label: dataset.label,
        value: dataset.data[index] ?? null,
        format: dataset.format ?? 'money',
      })),
    })),
  );

  constructor() {
    effect(() => {
      const canvas = this.canvasRef()?.nativeElement;
      const labels = [...this.labels()];
      const datasets = this.datasets().map((dataset) => ({
        ...dataset,
        data: [...dataset.data],
        color: resolveSeriesColor(dataset.color),
      }));
      const horizontal = this.horizontal();
      const stacked = this.stacked();
      const theme = resolveChartTheme(this.telegram.colorScheme(), this.telegram.themeParams());
      const key = `${horizontal}:${stacked}`;

      if (!canvas || labels.length === 0 || datasets.length === 0) {
        this.chart?.destroy();
        this.chart = null;
        this.chartKey = null;
        return;
      }

      if (this.chart && this.chartKey === key) {
        this.chart.setData(labels, datasets, theme);
      } else {
        this.chart?.destroy();
        const config: BarChartConfig = { labels, datasets, horizontal, stacked, theme };
        this.chart = this.factory.createBar(canvas, config);
        this.chartKey = key;
      }
    });

    this.destroyRef.onDestroy(() => {
      this.chart?.destroy();
      this.chart = null;
      this.chartKey = null;
    });
  }
}
