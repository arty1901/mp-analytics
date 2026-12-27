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
import { formatCompactMoney, formatMoney } from '../format/money.pipe';

export interface LineChartDatasetInput {
  label: string;
  data: number[];
  color: string;
}

export interface ChartTheme {
  textColor: string;
  mutedColor: string;
  gridColor: string;
  tooltipBackground: string;
  tooltipText: string;
}

export const LIGHT_CHART_THEME: ChartTheme = {
  textColor: '#1c1c1e',
  mutedColor: '#5f6368',
  gridColor: 'rgba(0, 0, 0, 0.12)',
  tooltipBackground: '#ffffff',
  tooltipText: '#1c1c1e',
};

export const DARK_CHART_THEME: ChartTheme = {
  textColor: '#f5f5f5',
  mutedColor: '#b2b2b6',
  gridColor: 'rgba(255, 255, 255, 0.18)',
  tooltipBackground: '#1c1c1e',
  tooltipText: '#f5f5f5',
};

export interface LineChartConfig {
  labels: string[];
  datasets: LineChartDatasetInput[];
  theme?: ChartTheme;
}

export interface ChartLike {
  destroy(): void;
  update(): void;
  setData(labels: string[], datasets: LineChartDatasetInput[], theme?: ChartTheme): void;
}

export interface ChartInstanceLike {
  data: { labels: unknown; datasets: unknown[] };
  options?: unknown;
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
    const theme = config.theme ?? LIGHT_CHART_THEME;
    const chartConfig: ChartConfiguration<'line'> = {
      type: 'line',
      data: {
        labels: [...config.labels],
        datasets: toDatasets(config.datasets),
      },
      options: buildOptions(theme),
    };
    const chart = new this.chartConstructor(canvas, chartConfig);
    return {
      destroy: () => chart.destroy(),
      update: () => chart.update(),
      setData: (labels, datasets, nextTheme) => {
        chart.data.labels = [...labels];
        chart.data.datasets = toDatasets(datasets);
        if (nextTheme) {
          applyTheme(chart, nextTheme);
        }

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

function buildOptions(theme: ChartTheme): NonNullable<ChartConfiguration<'line'>['options']> {
  return {
    responsive: true,
    maintainAspectRatio: false,
    animation: false,
    interaction: { mode: 'index', intersect: false },
    plugins: {
      legend: {
        position: 'bottom',
        labels: {
          color: theme.textColor,
          boxWidth: 12,
          usePointStyle: true,
        },
      },
      tooltip: {
        backgroundColor: theme.tooltipBackground,
        titleColor: theme.tooltipText,
        bodyColor: theme.tooltipText,
        borderColor: theme.gridColor,
        borderWidth: 1,
        callbacks: {
          label: (context) => {
            const label = context.dataset.label ? `${context.dataset.label}: ` : '';
            const value = context.parsed.y;
            return `${label}${formatMoney(typeof value === 'number' ? value : null)}`;
          },
        },
      },
    },
    scales: {
      x: {
        ticks: {
          color: theme.mutedColor,
          maxTicksLimit: 10,
          maxRotation: 0,
          autoSkip: true,
        },
        grid: { color: theme.gridColor },
        border: { color: theme.gridColor },
      },
      y: {
        beginAtZero: true,
        ticks: {
          color: theme.mutedColor,
          callback: (value) => formatCompactMoney(Number(value)),
        },
        grid: { color: theme.gridColor },
        border: { color: theme.gridColor },
      },
    },
  };
}

interface MutableChartOptions {
  plugins?: {
    legend?: { labels?: { color?: string } };
    tooltip?: {
      backgroundColor?: string;
      titleColor?: string;
      bodyColor?: string;
      borderColor?: string;
    };
  };
  scales?: {
    x?: {
      ticks?: { color?: string };
      grid?: { color?: string };
      border?: { color?: string };
    };
    y?: {
      ticks?: { color?: string };
      grid?: { color?: string };
      border?: { color?: string };
    };
  };
}

function applyTheme(chart: ChartInstanceLike, theme: ChartTheme): void {
  const options = chart.options as MutableChartOptions | undefined;
  if (!options) {
    return;
  }

  const legendLabels = options.plugins?.legend?.labels;
  if (legendLabels) {
    legendLabels.color = theme.textColor;
  }

  const tooltip = options.plugins?.tooltip;
  if (tooltip) {
    tooltip.backgroundColor = theme.tooltipBackground;
    tooltip.titleColor = theme.tooltipText;
    tooltip.bodyColor = theme.tooltipText;
    tooltip.borderColor = theme.gridColor;
  }

  for (const scale of [options.scales?.x, options.scales?.y]) {
    if (!scale) {
      continue;
    }

    if (scale.ticks) {
      scale.ticks.color = theme.mutedColor;
    }

    if (scale.grid) {
      scale.grid.color = theme.gridColor;
    }

    if (scale.border) {
      scale.border.color = theme.gridColor;
    }
  }
}
