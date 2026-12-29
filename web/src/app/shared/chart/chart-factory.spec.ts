import { TestBed } from '@angular/core/testing';
import { vi } from 'vitest';
import {
  CHART_CONSTRUCTOR,
  ChartFactory,
  type ChartInstanceLike,
  type ChartTheme,
  type LineChartDatasetInput,
} from './chart-factory';

interface FakeChartConfig {
  type: string;
  data: { labels: unknown; datasets: Record<string, unknown>[] };
  options: Record<string, unknown>;
}

interface ChartOptionsShape {
  plugins: {
    legend: { labels: { color: string } };
    tooltip: {
      backgroundColor: string;
      titleColor: string;
      bodyColor: string;
      borderColor: string;
      callbacks: {
        label(context: {
          dataset: { label?: string; format?: string };
          parsed: { y: number | null };
        }): string;
      };
    };
  };
  scales: {
    x: {
      ticks: { color: string; maxTicksLimit: number; autoSkipPadding: number };
      grid: { color: string };
      border: { color: string };
    };
    y: {
      ticks: { color: string; callback(value: number): string };
      grid: { color: string };
      border: { color: string };
    };
  };
}

class FakeChart implements ChartInstanceLike {
  readonly destroy = vi.fn();
  readonly update = vi.fn();
  readonly data: FakeChartConfig['data'];
  readonly options: unknown;

  constructor(
    readonly canvas: HTMLCanvasElement,
    readonly config: FakeChartConfig,
  ) {
    this.data = config.data;
    this.options = config.options;
    FakeChart.instances.push(this);
  }

  static readonly instances: FakeChart[] = [];
}

const LIGHT_THEME: ChartTheme = {
  textColor: '#111111',
  mutedColor: '#222222',
  gridColor: '#333333',
  tooltipBackground: '#444444',
  tooltipText: '#555555',
};

describe('ChartFactory', () => {
  beforeEach(() => {
    FakeChart.instances.length = 0;
  });

  it('builds line chart configuration and wraps the chart instance', () => {
    TestBed.configureTestingModule({
      providers: [{ provide: CHART_CONSTRUCTOR, useValue: FakeChart }],
    });
    const factory = TestBed.inject(ChartFactory);
    const canvas = document.createElement('canvas');
    const datasets: LineChartDatasetInput[] = [{ label: 'GMV', data: [100], color: '#ff0000' }];

    const chart = factory.create(canvas, { labels: ['27.12'], datasets });

    const instance = FakeChart.instances[0]!;
    expect(instance.canvas).toBe(canvas);
    expect(instance.config.type).toBe('line');
    expect(instance.config.data.labels).toEqual(['27.12']);
    expect(instance.config.data.datasets[0]).toMatchObject({
      label: 'GMV',
      data: [100],
      borderColor: '#ff0000',
      backgroundColor: '#ff0000',
    });
    expect(instance.config.options).toMatchObject({
      responsive: true,
      maintainAspectRatio: false,
    });

    chart.setData(['28.12'], [{ label: 'GMV', data: [200], color: '#00ff00' }]);
    expect(instance.data.labels).toEqual(['28.12']);
    expect(instance.data.datasets[0]).toMatchObject({
      label: 'GMV',
      data: [200],
      borderColor: '#00ff00',
    });
    expect(instance.update).toHaveBeenCalledTimes(1);

    chart.update();
    expect(instance.update).toHaveBeenCalledTimes(2);
    chart.destroy();
    expect(instance.destroy).toHaveBeenCalledTimes(1);
  });

  it('applies theme colors, formatters and theme updates', () => {
    TestBed.configureTestingModule({
      providers: [{ provide: CHART_CONSTRUCTOR, useValue: FakeChart }],
    });
    const factory = TestBed.inject(ChartFactory);
    const canvas = document.createElement('canvas');
    const chart = factory.create(canvas, {
      labels: ['27.12', '28.12'],
      datasets: [{ label: 'GMV', data: [100, 200], color: '#2563eb' }],
      theme: LIGHT_THEME,
    });
    const instance = FakeChart.instances[0]!;
    const options = instance.config.options as unknown as ChartOptionsShape;

    expect(options.plugins.legend.labels.color).toBe('#111111');
    expect(options.plugins.tooltip.backgroundColor).toBe('#444444');
    expect(options.plugins.tooltip.titleColor).toBe('#555555');
    expect(options.plugins.tooltip.bodyColor).toBe('#555555');
    expect(options.plugins.tooltip.borderColor).toBe('#333333');
    expect(options.scales.x.ticks.color).toBe('#222222');
    expect(options.scales.x.ticks.maxTicksLimit).toBe(10);
    expect(options.scales.x.ticks.autoSkipPadding).toBe(8);
    expect(options.scales.x.grid.color).toBe('#333333');
    expect(options.scales.y.ticks.color).toBe('#222222');
    expect(options.scales.y.grid.color).toBe('#333333');
    expect(
      options.plugins.tooltip.callbacks.label({
        dataset: { label: 'GMV' },
        parsed: { y: 1234.5 },
      }),
    ).toBe('GMV: 1\u00A0234,50\u00A0₽');
    expect(options.scales.y.ticks.callback(1_500_000)).toBe('1,5\u00A0млн\u00A0₽');

    const darkTheme: ChartTheme = {
      textColor: '#eeeeee',
      mutedColor: '#cccccc',
      gridColor: '#999999',
      tooltipBackground: '#101010',
      tooltipText: '#fafafa',
    };
    chart.setData(['28.12'], [{ label: 'GMV', data: [300], color: '#2563eb' }], darkTheme);
    expect(options.plugins.legend.labels.color).toBe('#eeeeee');
    expect(options.plugins.tooltip.backgroundColor).toBe('#101010');
    expect(options.scales.x.ticks.color).toBe('#cccccc');
    expect(options.scales.y.grid.color).toBe('#999999');
    expect(instance.update).toHaveBeenLastCalledWith();
  });

  it('formats number and percent datasets on the axis and tooltip', () => {
    TestBed.configureTestingModule({
      providers: [{ provide: CHART_CONSTRUCTOR, useValue: FakeChart }],
    });
    const factory = TestBed.inject(ChartFactory);
    const canvas = document.createElement('canvas');
    const chart = factory.create(canvas, {
      labels: ['27.12'],
      datasets: [{ label: 'Рейтинг', data: [4.5], color: '#2563eb', format: 'number' }],
    });
    const instance = FakeChart.instances[0]!;
    const options = instance.config.options as unknown as ChartOptionsShape;

    expect(options.scales.y.ticks.callback(4.5)).toBe('4,50');
    expect(
      options.plugins.tooltip.callbacks.label({
        dataset: { label: 'Рейтинг', format: 'number' },
        parsed: { y: 4.5 },
      }),
    ).toBe('Рейтинг: 4,50');

    chart.setData(
      ['27.12'],
      [{ label: 'Конверсия', data: [12.5], color: '#047857', format: 'percent' }],
    );
    expect(options.scales.y.ticks.callback(12.5)).toBe('12,50\u00A0%');
    expect(
      options.plugins.tooltip.callbacks.label({
        dataset: { label: 'Конверсия', format: 'percent' },
        parsed: { y: 12.5 },
      }),
    ).toBe('Конверсия: 12,50\u00A0%');
  });

  it('assigns a secondary right axis for mixed formats and explicit right-axis series', () => {
    TestBed.configureTestingModule({
      providers: [{ provide: CHART_CONSTRUCTOR, useValue: FakeChart }],
    });
    const factory = TestBed.inject(ChartFactory);
    const canvas = document.createElement('canvas');
    const datasets: LineChartDatasetInput[] = [
      { label: 'GMV', data: [100000], color: '#2563eb', format: 'money' },
      { label: 'Заказы', data: [12], color: '#047857', format: 'count' },
    ];

    factory.create(canvas, { labels: ['27.12'], datasets });

    const instance = FakeChart.instances[0]!;
    expect(instance.config.data.datasets[0]).toMatchObject({ yAxisID: 'y' });
    expect(instance.config.data.datasets[1]).toMatchObject({ yAxisID: 'y1' });
    const options = instance.config.options as unknown as ChartOptionsShape & {
      scales: {
        y1?: {
          position: string;
          grid: { drawOnChartArea: boolean };
          ticks: { callback(value: number): string };
        };
      };
    };
    expect(options.scales.y1?.position).toBe('right');
    expect(options.scales.y1?.grid.drawOnChartArea).toBe(false);
    expect(options.scales.y1?.ticks.callback(12_000)).toBe('12\u00A0тыс.');
  });

  it('supports explicit right-axis datasets of the same format and removes the axis when unused', () => {
    TestBed.configureTestingModule({
      providers: [{ provide: CHART_CONSTRUCTOR, useValue: FakeChart }],
    });
    const factory = TestBed.inject(ChartFactory);
    const canvas = document.createElement('canvas');
    const chart = factory.create(canvas, {
      labels: ['27.12'],
      datasets: [
        { label: 'Просмотры', data: [10000], color: '#2563eb', format: 'count' },
        {
          label: 'Выкупы',
          data: [50],
          color: '#d97706',
          format: 'count',
          axis: 'right',
        },
      ],
    });
    const instance = FakeChart.instances[0]!;
    expect(instance.config.data.datasets[1]).toMatchObject({ yAxisID: 'y1' });
    const options = instance.config.options as unknown as {
      scales: Record<string, unknown>;
    };
    expect(options.scales['y1']).toBeDefined();

    chart.setData(
      ['27.12'],
      [{ label: 'Просмотры', data: [12000], color: '#2563eb', format: 'count' }],
    );
    expect(options.scales['y1']).toBeUndefined();
    expect(instance.data.datasets[0]).toMatchObject({ yAxisID: 'y' });
  });

  it('formats count datasets on the axis and tooltip and keeps null points', () => {
    TestBed.configureTestingModule({
      providers: [{ provide: CHART_CONSTRUCTOR, useValue: FakeChart }],
    });
    const factory = TestBed.inject(ChartFactory);
    const canvas = document.createElement('canvas');
    const chart = factory.create(canvas, {
      labels: ['27.12', '28.12'],
      datasets: [{ label: 'Остаток', data: [1500, null], color: '#2563eb', format: 'count' }],
    });
    const instance = FakeChart.instances[0]!;
    const options = instance.config.options as unknown as ChartOptionsShape;

    expect(instance.config.data.datasets[0]).toMatchObject({
      label: 'Остаток',
      data: [1500, null],
      format: 'count',
    });
    expect(options.scales.y.ticks.callback(1500)).toBe('1,5\u00A0тыс.');
    expect(
      options.plugins.tooltip.callbacks.label({
        dataset: { label: 'Остаток', format: 'count' },
        parsed: { y: 1500 },
      }),
    ).toBe('Остаток: 1\u00A0500');
    expect(
      options.plugins.tooltip.callbacks.label({
        dataset: { label: 'Остаток', format: 'count' },
        parsed: { y: null },
      }),
    ).toBe('Остаток: —');

    chart.setData(['27.12'], [{ label: 'Остаток', data: [2000], color: '#2563eb' }]);
    expect(options.scales.y.ticks.callback(1_500_000)).toBe('1,5\u00A0млн\u00A0₽');
    expect(instance.update).toHaveBeenCalledTimes(1);
  });

  it('passes fill and borderDash options through to line datasets', () => {
    TestBed.configureTestingModule({
      providers: [{ provide: CHART_CONSTRUCTOR, useValue: FakeChart }],
    });
    const factory = TestBed.inject(ChartFactory);
    const chart = factory.create(document.createElement('canvas'), {
      labels: ['27.12'],
      datasets: [
        { label: 'Текущий', data: [100], color: '#2563eb', fill: true },
        { label: 'Прошлый', data: [80], color: '#64748b', borderDash: [6, 4] },
      ],
    });
    const instance = FakeChart.instances[0]!;

    expect(instance.config.data.datasets[0]).toMatchObject({ fill: true });
    expect(instance.config.data.datasets[1]).toMatchObject({ borderDash: [6, 4] });
    expect(instance.config.data.datasets[1]).toMatchObject({ fill: false });
    chart.destroy();
  });

  it('builds vertical, horizontal and stacked bar configurations', () => {
    TestBed.configureTestingModule({
      providers: [{ provide: CHART_CONSTRUCTOR, useValue: FakeChart }],
    });
    const factory = TestBed.inject(ChartFactory);
    const datasets: LineChartDatasetInput[] = [
      { label: 'WB', data: [100, 200], color: '#2563eb' },
      { label: 'Ozon', data: [50, 70], color: '#047857' },
    ];
    const chart = factory.createBar(document.createElement('canvas'), {
      labels: ['Одежда', 'Обувь'],
      datasets,
      theme: LIGHT_THEME,
    });
    const instance = FakeChart.instances[0]!;
    expect(instance.config.type).toBe('bar');
    expect(instance.config.data.datasets[0]).toMatchObject({
      label: 'WB',
      data: [100, 200],
      backgroundColor: '#2563eb',
    });
    const options = instance.config.options as unknown as {
      indexAxis: string;
      scales: Record<string, { stacked?: boolean; ticks?: { callback?(v: number): string } }>;
      plugins: ChartOptionsShape['plugins'] & { legend: { display: boolean } };
    };
    expect(options.indexAxis).toBe('x');
    expect(options.scales['x'].stacked).toBeUndefined();
    expect(options.scales['y'].ticks?.callback?.(1500)).toBe('1,5\u00A0тыс.\u00A0₽');
    expect(
      options.plugins.tooltip.callbacks.label({
        dataset: { label: 'WB', format: 'money' },
        parsed: { y: 1234.5 },
      }),
    ).toBe('WB: 1\u00A0234,50\u00A0₽');

    chart.setData(['Одежда'], [{ label: 'WB', data: [300], color: '#2563eb' }], LIGHT_THEME);
    expect(instance.update).toHaveBeenCalledTimes(1);

    const horizontal = factory.createBar(document.createElement('canvas'), {
      labels: ['Одежда'],
      datasets: [{ label: 'WB', data: [100], color: '#2563eb' }],
      horizontal: true,
      stacked: true,
    });
    const horizontalOptions = FakeChart.instances[1]!.config.options as unknown as {
      indexAxis: string;
      scales: Record<string, { stacked?: boolean }>;
    };
    expect(horizontalOptions.indexAxis).toBe('y');
    expect(horizontalOptions.scales['x'].stacked).toBe(true);
    expect(horizontalOptions.scales['y'].stacked).toBe(true);
    horizontal.destroy();
    chart.destroy();
  });
});
