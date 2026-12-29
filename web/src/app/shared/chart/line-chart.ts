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
import type { TelegramColorScheme } from '../../core/telegram/telegram-web-app';
import { CountPipe } from '../format/count.pipe';
import { DecimalPipe } from '../format/decimal.pipe';
import { MoneyPipe } from '../format/money.pipe';
import { PercentPipe } from '../format/percent.pipe';
import {
  DARK_CHART_THEME,
  LIGHT_CHART_THEME,
  type ChartLike,
  ChartFactory,
  type ChartTheme,
  type LineChartDatasetInput,
} from './chart-factory';

const SERIES_COLOR_TOKENS: Record<string, string> = {
  '#2563eb': '--app-chart-blue',
  '#047857': '--app-chart-green',
  '#b45309': '--app-chart-amber',
  '#7c3aed': '--app-chart-purple',
  '#d97706': '--app-chart-orange',
  '#dc2626': '--app-chart-red',
};

export function resolveSeriesColor(
  color: string,
  readVariable: (name: string) => string | null = readCssVariable,
  resolveColor: (name: string) => string | null = readCanvasColor,
): string {
  const variable = SERIES_COLOR_TOKENS[color.trim().toLowerCase()];
  if (!variable) {
    return color;
  }

  const value = readVariable(variable);
  if (!value) {
    return color;
  }

  return normalizeCssColor(value) ?? resolveColor(variable) ?? value;
}

export function normalizeCssColor(value: string): string | null {
  const trimmed = value.trim();
  if (/^#[0-9a-f]{3,8}$/i.test(trimmed) || /^rgba?\(/i.test(trimmed)) {
    return trimmed;
  }

  const srgb = trimmed.match(
    /^color\(\s*srgb\s+([\d.]+)\s+([\d.]+)\s+([\d.]+)(?:\s*\/\s*([\d.]+))?\s*\)$/i,
  );
  if (!srgb) {
    return null;
  }

  const byte = (raw: string): number => Math.max(0, Math.min(255, Math.round(Number(raw) * 255)));
  const red = byte(srgb[1]!);
  const green = byte(srgb[2]!);
  const blue = byte(srgb[3]!);
  if (srgb[4] === undefined) {
    return `rgb(${red}, ${green}, ${blue})`;
  }

  const alpha = Math.max(0, Math.min(1, Number(srgb[4])));
  return `rgba(${red}, ${green}, ${blue}, ${alpha})`;
}

@Component({
  selector: 'app-line-chart',
  imports: [CountPipe, DecimalPipe, MoneyPipe, PercentPipe],
  templateUrl: './line-chart.html',
  styleUrl: './line-chart.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LineChart {
  readonly labels = input.required<string[]>();
  readonly datasets = input.required<LineChartDatasetInput[]>();
  readonly ariaLabel = input('График');

  private readonly factory = inject(ChartFactory);
  private readonly telegram = inject(TelegramService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly canvasRef = viewChild<ElementRef<HTMLCanvasElement>>('canvas');
  private chart: ChartLike | null = null;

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
      const theme = resolveChartTheme(this.telegram.colorScheme(), this.telegram.themeParams());
      if (!canvas || labels.length === 0 || datasets.length === 0) {
        this.chart?.destroy();
        this.chart = null;
        return;
      }

      if (this.chart) {
        this.chart.setData(labels, datasets, theme);
      } else {
        this.chart = this.factory.create(canvas, { labels, datasets, theme });
      }
    });

    this.destroyRef.onDestroy(() => {
      this.chart?.destroy();
      this.chart = null;
    });
  }
}

export function resolveChartTheme(
  scheme: TelegramColorScheme,
  params: Record<string, string>,
): ChartTheme {
  const fallback = scheme === 'dark' ? DARK_CHART_THEME : LIGHT_CHART_THEME;
  return {
    textColor: readCanvasColor('--app-text') ?? params['text_color'] ?? fallback.textColor,
    mutedColor: readCanvasColor('--app-hint') ?? params['hint_color'] ?? fallback.mutedColor,
    gridColor: readCanvasColor('--app-chart-grid') ?? fallback.gridColor,
    tooltipBackground:
      readCanvasColor('--app-chart-tooltip-bg') ??
      params['secondary_bg_color'] ??
      fallback.tooltipBackground,
    tooltipText:
      readCanvasColor('--app-chart-tooltip-text') ?? params['text_color'] ?? fallback.tooltipText,
  };
}

function readCanvasColor(name: string): string | null {
  const value = readCssVariable(name);
  if (!value) {
    return null;
  }

  const direct = normalizeCssColor(value);
  if (direct) {
    return direct;
  }

  if (typeof document === 'undefined' || !document.body) {
    return null;
  }

  const probe = document.createElement('span');
  probe.style.position = 'absolute';
  probe.style.visibility = 'hidden';
  probe.style.pointerEvents = 'none';
  probe.style.color = `var(${name})`;
  document.body.appendChild(probe);
  const resolved = getComputedStyle(probe).color;
  probe.remove();
  return normalizeCssColor(resolved);
}

function readCssVariable(name: string): string | null {
  if (typeof getComputedStyle !== 'function') {
    return null;
  }

  const value = getComputedStyle(document.documentElement).getPropertyValue(name).trim();
  return value.length > 0 ? value : null;
}
