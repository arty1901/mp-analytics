import { Injectable, InjectionToken, inject } from '@angular/core';
import {
  CategoryScale,
  Chart,
  Filler,
  Legend,
  LineController,
  LineElement,
  LinearScale,
  PointElement,
  Tooltip,
  type ChartConfiguration,
  type ChartDataset,
} from 'chart.js';

export interface LineChartDatasetInput {
  label: string;
  data: number[];
  color: string;
}

export interface LineChartConfig {
  labels: string[];
  datasets: LineChartDatasetInput[];
}

export interface ChartLike {
  destroy(): void;
  update(): void;
  setData(labels: string[], datasets: LineChartDatasetInput[]): void;
}

export interface ChartInstanceLike {
  data: { labels: unknown; datasets: unknown[] };
  destroy(): void;
  update(): void;
}

export type ChartConstructor = new (
  canvas: HTMLCanvasElement,
  config: ChartConfiguration<'line'>,
) => ChartInstanceLike;

export const CHART_CONSTRUCTOR = new InjectionToken<ChartConstructor>('CHART_CONSTRUCTOR', {
  providedIn: 'root',
  factory: () => Chart as unknown as ChartConstructor,
});

@Injectable({ providedIn: 'root' })
export class ChartFactory {
  private readonly chartConstructor = inject(CHART_CONSTRUCTOR);

  constructor() {
    Chart.register(
      LineController,
      LineElement,
      PointElement,
      LinearScale,
      CategoryScale,
      Tooltip,
      Legend,
      Filler,
    );
  }

  create(canvas: HTMLCanvasElement, config: LineChartConfig): ChartLike {
    const chartConfig: ChartConfiguration<'line'> = {
      type: 'line',
      data: {
        labels: [...config.labels],
        datasets: toDatasets(config.datasets),
      },
      options: {
        responsive: true,
        maintainAspectRatio: false,
        animation: false,
        interaction: { mode: 'index', intersect: false },
        plugins: {
          legend: { position: 'bottom' },
        },
        scales: {
          y: { beginAtZero: true },
        },
      },
    };
    const chart = new this.chartConstructor(canvas, chartConfig);
    return {
      destroy: () => chart.destroy(),
      update: () => chart.update(),
      setData: (labels, datasets) => {
        chart.data.labels = [...labels];
        chart.data.datasets = toDatasets(datasets);
        chart.update();
      },
    };
  }
}

function toDatasets(datasets: LineChartDatasetInput[]): ChartDataset<'line', number[]>[] {
  return datasets.map((dataset) => ({
    label: dataset.label,
    data: [...dataset.data],
    borderColor: dataset.color,
    backgroundColor: dataset.color,
    pointBackgroundColor: dataset.color,
    tension: 0.3,
    fill: false,
    borderWidth: 2,
    pointRadius: 2,
    pointHoverRadius: 4,
  }));
}
