import { Injectable, InjectionToken, inject } from '@angular/core';
import {
  BarController,
  BarElement,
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
import { formatCompactCount, formatCount } from '../format/count.pipe';
import { formatDecimal } from '../format/decimal.pipe';
import { formatCompactMoney, formatMoney } from '../format/money.pipe';
import { formatPercent } from '../format/percent.pipe';

export type ChartValueFormat = 'money' | 'count' | 'number' | 'percent';
export type ChartAxisSide = 'left' | 'right';

export interface LineChartDatasetInput {
  label: string;
  data: (number | null)[];
  color: string;
  format?: ChartValueFormat;
  axis?: ChartAxisSide;
  fill?: boolean;
  borderDash?: number[];
}

type LineDataset = ChartDataset<'line', (number | null)[]> & {
  format: ChartValueFormat;
  yAxisID: 'y' | 'y1';
};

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

export interface BarChartConfig {
  labels: string[];
  datasets: LineChartDatasetInput[];
  horizontal?: boolean;
  stacked?: boolean;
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

interface DatasetAxes {
  primaryFormat: ChartValueFormat;
  secondaryFormat: ChartValueFormat | null;
  sides: ChartAxisSide[];
}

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
      BarController,
      BarElement,
      Tooltip,
      Legend,
      Filler,
    );
  }

  create(canvas: HTMLCanvasElement, config: LineChartConfig): ChartLike {
    const theme = config.theme ?? LIGHT_CHART_THEME;
    let currentTheme = theme;
    let axes = resolveDatasetAxes(config.datasets);
    const chartConfig: ChartConfiguration<'line'> = {
      type: 'line',
      data: {
        labels: [...config.labels],
        datasets: toDatasets(config.datasets, axes),
      },
      options: buildOptions(theme, () => axes),
    };
    const chart = new this.chartConstructor(canvas, chartConfig);
    return {
      destroy: () => chart.destroy(),
      update: () => chart.update(),
      setData: (labels, datasets, nextTheme) => {
        axes = resolveDatasetAxes(datasets);
        chart.data.labels = [...labels];
        chart.data.datasets = toDatasets(datasets, axes);
        const options = chart.options as MutableChartOptions | undefined;
        if (options?.scales) {
          if (options.scales.y?.ticks) {
            options.scales.y.ticks.callback = (value) =>
              formatAxisValue(Number(value), axes.primaryFormat);
          }

          if (axes.secondaryFormat !== null) {
            options.scales.y1 ??= createSecondaryScale(currentTheme, axes.secondaryFormat);
            if (options.scales.y1.ticks) {
              options.scales.y1.ticks.callback = (value) =>
                formatAxisValue(Number(value), axes.secondaryFormat ?? 'money');
            }
          } else if (options.scales.y1) {
            delete options.scales.y1;
          }
        }

        if (nextTheme) {
          currentTheme = nextTheme;
          applyTheme(chart, nextTheme);
        }

        chart.update();
      },
    };
  }

  createBar(canvas: HTMLCanvasElement, config: BarChartConfig): ChartLike {
    const theme = config.theme ?? LIGHT_CHART_THEME;
    let axes = resolveDatasetAxes(config.datasets);
    const horizontal = config.horizontal ?? false;
    const stacked = config.stacked ?? false;
    const chartConfig: ChartConfiguration<'bar'> = {
      type: 'bar',
      data: {
        labels: [...config.labels],
        datasets: toBarDatasets(
          config.datasets,
          axes,
          horizontal,
        ) as unknown as ChartConfiguration<'bar'>['data']['datasets'],
      },
      options: buildBarOptions(theme, () => axes, horizontal, stacked, config.datasets.length > 1),
    };
    const chart = new this.chartConstructor(
      canvas,
      chartConfig as unknown as ChartConfiguration<'line'>,
    );
    return {
      destroy: () => chart.destroy(),
      update: () => chart.update(),
      setData: (labels, datasets, nextTheme) => {
        axes = resolveDatasetAxes(datasets);
        chart.data.labels = [...labels];
        chart.data.datasets = toBarDatasets(datasets, axes, horizontal);
        const options = chart.options as MutableBarChartOptions | undefined;
        if (options?.scales) {
          updateBarScaleCallbacks(options.scales, axes, horizontal);
        }
        if (options?.plugins?.legend) {
          options.plugins.legend.display = datasets.length > 1;
        }
        if (nextTheme) {
          applyTheme(chart, nextTheme);
        }
        chart.update();
      },
    };
  }
}

function resolveDatasetAxes(datasets: LineChartDatasetInput[]): DatasetAxes {
  const referenceFormat = datasets[0]?.format ?? 'money';
  const sides: ChartAxisSide[] = datasets.map((dataset, index) => {
    if (dataset.axis === 'left' || dataset.axis === 'right') {
      return dataset.axis;
    }

    const format = dataset.format ?? 'money';
    return index > 0 && format !== referenceFormat ? 'right' : 'left';
  });

  const primaryIndex = sides.indexOf('left');
  const primaryFormat = datasets[primaryIndex]?.format ?? referenceFormat;
  const secondaryIndex = sides.indexOf('right');
  const secondaryFormat =
    secondaryIndex >= 0 ? (datasets[secondaryIndex]?.format ?? 'money') : null;
  return { primaryFormat, secondaryFormat, sides };
}

function toDatasets(datasets: LineChartDatasetInput[], axes: DatasetAxes): LineDataset[] {
  return datasets.map((dataset, index) => ({
    label: dataset.label,
    data: [...dataset.data],
    borderColor: dataset.color,
    backgroundColor: dataset.fill ? withFillAlpha(dataset.color) : dataset.color,
    pointBackgroundColor: dataset.color,
    tension: 0.3,
    fill: dataset.fill ?? false,
    borderDash: dataset.borderDash ?? [],
    borderWidth: 2,
    pointRadius: 2,
    pointHoverRadius: 4,
    format: dataset.format ?? 'money',
    yAxisID: axes.sides[index] === 'right' ? 'y1' : 'y',
  }));
}

function toBarDatasets(
  datasets: LineChartDatasetInput[],
  axes: DatasetAxes,
  horizontal: boolean,
): Record<string, unknown>[] {
  return datasets.map((dataset, index) => {
    const side = axes.sides[index];
    return {
      label: dataset.label,
      data: [...dataset.data],
      backgroundColor: dataset.color,
      borderColor: dataset.color,
      borderWidth: 0,
      borderRadius: 3,
      barPercentage: 0.72,
      categoryPercentage: 0.72,
      format: dataset.format ?? 'money',
      xAxisID: horizontal && side === 'right' ? 'x1' : 'x',
      yAxisID: !horizontal && side === 'right' ? 'y1' : 'y',
    };
  });
}

function withFillAlpha(color: string): string {
  const hex = color.trim().match(/^#([0-9a-f]{6})$/i);
  if (hex) {
    const value = Number.parseInt(hex[1]!, 16);
    const red = (value >> 16) & 255;
    const green = (value >> 8) & 255;
    const blue = value & 255;
    return `rgba(${red}, ${green}, ${blue}, 0.16)`;
  }

  const rgb = color.trim().match(/^rgb\(\s*(\d+)\s*,\s*(\d+)\s*,\s*(\d+)\s*\)$/i);
  if (rgb) {
    return `rgba(${rgb[1]}, ${rgb[2]}, ${rgb[3]}, 0.16)`;
  }

  return color;
}

function formatAxisValue(value: number, format: ChartValueFormat): string {
  switch (format) {
    case 'count':
      return formatCompactCount(value);
    case 'number':
      return formatDecimal(value);
    case 'percent':
      return formatPercent(value);
    default:
      return formatCompactMoney(value);
  }
}

function formatChartValue(value: number | null, format: ChartValueFormat): string {
  switch (format) {
    case 'count':
      return formatCount(value);
    case 'number':
      return formatDecimal(value);
    case 'percent':
      return formatPercent(value);
    default:
      return formatMoney(value);
  }
}

function buildOptions(
  theme: ChartTheme,
  getAxes: () => DatasetAxes,
): NonNullable<ChartConfiguration<'line'>['options']> {
  const scales: Record<string, unknown> = {
    x: {
      ticks: {
        color: theme.mutedColor,
        maxTicksLimit: 10,
        maxRotation: 0,
        autoSkip: true,
        autoSkipPadding: 8,
      },
      grid: { color: theme.gridColor },
      border: { color: theme.gridColor },
    },
    y: {
      beginAtZero: true,
      ticks: {
        color: theme.mutedColor,
        callback: (value: number | string) =>
          formatAxisValue(Number(value), getAxes().primaryFormat),
      },
      grid: { color: theme.gridColor },
      border: { color: theme.gridColor },
    },
  };

  if (getAxes().secondaryFormat !== null) {
    scales['y1'] = createSecondaryScale(theme, getAxes().secondaryFormat ?? 'money');
  }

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
            const format =
              (context.dataset as LineDataset | undefined)?.format ?? getAxes().primaryFormat;
            return `${label}${formatChartValue(typeof value === 'number' ? value : null, format)}`;
          },
        },
      },
    },
    scales: scales as NonNullable<ChartConfiguration<'line'>['options']>['scales'],
  };
}

interface MutableAxisScale {
  position?: string;
  beginAtZero?: boolean;
  stacked?: boolean;
  ticks?: { color?: string; callback?: (value: number | string) => string };
  grid?: { color?: string; drawOnChartArea?: boolean; display?: boolean };
  border?: { color?: string };
}

interface MutableChartOptions {
  plugins?: {
    legend?: { display?: boolean; labels?: { color?: string } };
    tooltip?: {
      backgroundColor?: string;
      titleColor?: string;
      bodyColor?: string;
      borderColor?: string;
    };
  };
  scales?: {
    x?: MutableAxisScale;
    x1?: MutableAxisScale;
    y?: MutableAxisScale;
    y1?: MutableAxisScale;
  };
}

interface MutableBarChartOptions {
  indexAxis?: 'x' | 'y';
  plugins?: {
    legend?: { display?: boolean; labels?: { color?: string } };
    tooltip?: {
      backgroundColor?: string;
      titleColor?: string;
      bodyColor?: string;
      borderColor?: string;
    };
  };
  scales?: Record<string, MutableAxisScale | undefined>;
}

function buildBarOptions(
  theme: ChartTheme,
  getAxes: () => DatasetAxes,
  horizontal: boolean,
  stacked: boolean,
  showLegend: boolean,
): NonNullable<ChartConfiguration<'bar'>['options']> {
  const categoryKey = horizontal ? 'y' : 'x';
  const valueKey = horizontal ? 'x' : 'y';
  const scales: Record<string, unknown> = {
    [categoryKey]: {
      stacked: stacked || undefined,
      ticks: { color: theme.mutedColor, maxRotation: 0, autoSkip: true, autoSkipPadding: 8 },
      grid: { display: false },
      border: { color: theme.gridColor },
    },
    [valueKey]: {
      position: horizontal ? 'bottom' : 'left',
      beginAtZero: true,
      stacked: stacked || undefined,
      ticks: {
        color: theme.mutedColor,
        callback: (value: number | string) =>
          formatAxisValue(Number(value), getAxes().primaryFormat),
      },
      grid: { color: theme.gridColor },
      border: { color: theme.gridColor },
    },
  };
  const secondary = getAxes().secondaryFormat;
  if (secondary !== null) {
    scales[horizontal ? 'x1' : 'y1'] = {
      position: horizontal ? 'top' : 'right',
      beginAtZero: true,
      stacked: stacked || undefined,
      ticks: {
        color: theme.mutedColor,
        callback: (value: number | string) => formatAxisValue(Number(value), secondary),
      },
      grid: { color: theme.gridColor, drawOnChartArea: false },
      border: { color: theme.gridColor },
    };
  }

  return {
    responsive: true,
    maintainAspectRatio: false,
    animation: false,
    indexAxis: horizontal ? 'y' : 'x',
    interaction: { mode: 'index', intersect: false },
    plugins: {
      legend: {
        display: showLegend,
        position: 'bottom',
        labels: { color: theme.textColor, boxWidth: 12, usePointStyle: true },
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
            const raw = horizontal ? context.parsed.x : context.parsed.y;
            const format =
              (context.dataset as unknown as { format?: ChartValueFormat }).format ??
              getAxes().primaryFormat;
            return `${label}${formatChartValue(typeof raw === 'number' ? raw : null, format)}`;
          },
        },
      },
    },
    scales: scales as NonNullable<ChartConfiguration<'bar'>['options']>['scales'],
  };
}

function updateBarScaleCallbacks(
  scales: Record<string, MutableAxisScale | undefined>,
  axes: DatasetAxes,
  horizontal: boolean,
): void {
  const valueKey = horizontal ? 'x' : 'y';
  const secondaryKey = horizontal ? 'x1' : 'y1';
  const valueScale = scales[valueKey];
  if (valueScale?.ticks) {
    valueScale.ticks.callback = (value) => formatAxisValue(Number(value), axes.primaryFormat);
  }

  if (axes.secondaryFormat !== null) {
    const existing = scales[secondaryKey];
    scales[secondaryKey] = {
      ...(existing ?? {
        position: horizontal ? 'top' : 'right',
        beginAtZero: true,
        grid: { drawOnChartArea: false },
      }),
      ticks: {
        ...(existing?.ticks ?? {}),
        callback: (value) => formatAxisValue(Number(value), axes.secondaryFormat ?? 'money'),
      },
    };
  } else {
    delete scales[secondaryKey];
  }
}

function createSecondaryScale(theme: ChartTheme, format: ChartValueFormat): MutableAxisScale {
  return {
    position: 'right',
    beginAtZero: true,
    ticks: {
      color: theme.mutedColor,
      callback: (value) => formatAxisValue(Number(value), format),
    },
    grid: { color: theme.gridColor, drawOnChartArea: false },
    border: { color: theme.gridColor },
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

  for (const scale of [
    options.scales?.x,
    options.scales?.x1,
    options.scales?.y,
    options.scales?.y1,
  ]) {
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
