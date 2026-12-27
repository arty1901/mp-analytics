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
import { type ChartLike, ChartFactory, type LineChartDatasetInput } from './chart-factory';

@Component({
  selector: 'app-line-chart',
  templateUrl: './line-chart.html',
  styleUrl: './line-chart.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LineChart {
  readonly labels = input.required<string[]>();
  readonly datasets = input.required<LineChartDatasetInput[]>();
  readonly ariaLabel = input('График');

  private readonly factory = inject(ChartFactory);
  private readonly destroyRef = inject(DestroyRef);
  private readonly canvasRef = viewChild<ElementRef<HTMLCanvasElement>>('canvas');
  private chart: ChartLike | null = null;

  protected readonly hasData = computed(
    () => this.labels().length > 0 && this.datasets().some((dataset) => dataset.data.length > 0),
  );

  constructor() {
    effect(() => {
      const canvas = this.canvasRef()?.nativeElement;
      const labels = [...this.labels()];
      const datasets = this.datasets().map((dataset) => ({
        ...dataset,
        data: [...dataset.data],
      }));
      if (!canvas || labels.length === 0 || datasets.length === 0) {
        this.chart?.destroy();
        this.chart = null;
        return;
      }

      if (this.chart) {
        this.chart.setData(labels, datasets);
      } else {
        this.chart = this.factory.create(canvas, { labels, datasets });
      }
    });

    this.destroyRef.onDestroy(() => {
      this.chart?.destroy();
      this.chart = null;
    });
  }
}
