import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { vi } from 'vitest';
import { TelegramService } from '../../core/telegram/telegram.service';
import {
  type ChartLike,
  ChartFactory,
  type LineChartConfig,
  type LineChartDatasetInput,
} from './chart-factory';
import { LineChart, normalizeCssColor, resolveSeriesColor } from './line-chart';

@Component({
  imports: [LineChart],
  template: `<app-line-chart
    [labels]="labels()"
    [datasets]="datasets()"
    ariaLabel="График продаж"
  />`,
})
class Host {
  readonly labels = signal<string[]>(['27.12', '28.12']);
  readonly datasets = signal<LineChartDatasetInput[]>([
    { label: 'GMV', data: [10, 20], color: '#123456' },
  ]);
}

describe('LineChart', () => {
  it('creates, updates and destroys the chart', async () => {
    const destroy = vi.fn();
    const update = vi.fn();
    const setData = vi.fn();
    const chart: ChartLike = { destroy, update, setData };
    const create = vi.fn((canvas: HTMLCanvasElement, config: LineChartConfig) => {
      void canvas;
      void config;
      return chart;
    });
    await TestBed.configureTestingModule({
      imports: [Host],
      providers: [{ provide: ChartFactory, useValue: { create } }],
    }).compileComponents();
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    await fixture.whenStable();

    expect(create).toHaveBeenCalledTimes(1);
    const [canvas, config] = create.mock.calls[0]!;
    expect(canvas.tagName).toBe('CANVAS');
    expect(config.labels).toEqual(['27.12', '28.12']);
    expect(config.datasets).toEqual([{ label: 'GMV', data: [10, 20], color: '#123456' }]);
    expect(config.theme).toMatchObject({
      textColor: expect.any(String),
      mutedColor: expect.any(String),
      gridColor: expect.any(String),
    });
    const element = fixture.nativeElement as HTMLElement;
    expect(element.querySelector('.chart-data-table-wrap table.chart-data-table')).not.toBeNull();
    expect(element.querySelector('table.chart-data-table caption')?.textContent).toContain(
      'График продаж',
    );
    expect(element.querySelector('table.chart-data-table')?.textContent).toContain('27.12');
    expect(element.querySelector('table.chart-data-table')?.textContent).toContain('GMV');

    fixture.componentInstance.labels.set(['27.12', '28.12', '29.12']);
    fixture.componentInstance.datasets.set([
      { label: 'GMV', data: [10, 20, 30], color: '#123456' },
    ]);
    fixture.detectChanges();
    await fixture.whenStable();

    expect(create).toHaveBeenCalledTimes(1);
    expect(setData).toHaveBeenCalledWith(
      ['27.12', '28.12', '29.12'],
      [{ label: 'GMV', data: [10, 20, 30], color: '#123456' }],
      expect.objectContaining({ textColor: expect.any(String) }),
    );

    fixture.destroy();
    expect(destroy).toHaveBeenCalledTimes(1);
  });

  it('updates chart theme colors when the Telegram theme changes', async () => {
    const scheme = signal<'light' | 'dark'>('dark');
    const params = signal<Record<string, string>>({
      text_color: '#f5f5f5',
      hint_color: '#aaaaaa',
      secondary_bg_color: '#202020',
    });
    const chart: ChartLike = { destroy: vi.fn(), update: vi.fn(), setData: vi.fn() };
    const create = vi.fn((canvas: HTMLCanvasElement, config: LineChartConfig) => {
      void canvas;
      void config;
      return chart;
    });
    await TestBed.configureTestingModule({
      imports: [Host],
      providers: [
        { provide: ChartFactory, useValue: { create } },
        { provide: TelegramService, useValue: { colorScheme: scheme, themeParams: params } },
      ],
    }).compileComponents();
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    await fixture.whenStable();

    expect(create.mock.calls[0]![1].theme).toMatchObject({
      textColor: '#f5f5f5',
      mutedColor: '#aaaaaa',
      tooltipBackground: '#202020',
      gridColor: 'rgba(255, 255, 255, 0.18)',
    });

    params.set({
      text_color: '#111111',
      hint_color: '#555555',
      secondary_bg_color: '#ffffff',
    });
    scheme.set('light');
    fixture.detectChanges();
    await fixture.whenStable();

    expect(chart.setData).toHaveBeenLastCalledWith(
      ['27.12', '28.12'],
      [{ label: 'GMV', data: [10, 20], color: '#123456' }],
      expect.objectContaining({
        textColor: '#111111',
        mutedColor: '#555555',
        tooltipBackground: '#ffffff',
        gridColor: 'rgba(0, 0, 0, 0.12)',
      }),
    );
  });

  it('formats count datasets and null points in the accessible table', async () => {
    const chart: ChartLike = { destroy: vi.fn(), update: vi.fn(), setData: vi.fn() };
    const create = vi.fn(() => chart);
    await TestBed.configureTestingModule({
      imports: [Host],
      providers: [{ provide: ChartFactory, useValue: { create } }],
    }).compileComponents();
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    await fixture.whenStable();

    fixture.componentInstance.datasets.set([
      { label: 'Остаток', data: [1500, null], color: '#123456', format: 'count' },
    ]);
    fixture.detectChanges();
    await fixture.whenStable();

    expect(create).toHaveBeenCalledTimes(1);
    expect(chart.setData).toHaveBeenCalledWith(
      ['27.12', '28.12'],
      [{ label: 'Остаток', data: [1500, null], color: '#123456', format: 'count' }],
      expect.anything(),
    );
    const tableRows = Array.from(
      (fixture.nativeElement as HTMLElement).querySelectorAll('table.chart-data-table tbody tr'),
    );
    expect(tableRows).toHaveLength(2);
    expect(tableRows[0]?.textContent).toContain('1\u00A0500');
    expect(tableRows[1]?.textContent).toContain('—');
  });

  it('formats number and percent datasets in the accessible table', async () => {
    const chart: ChartLike = { destroy: vi.fn(), update: vi.fn(), setData: vi.fn() };
    const create = vi.fn(() => chart);
    await TestBed.configureTestingModule({
      imports: [Host],
      providers: [{ provide: ChartFactory, useValue: { create } }],
    }).compileComponents();
    const fixture = TestBed.createComponent(Host);
    fixture.componentInstance.datasets.set([
      { label: 'Рейтинг', data: [4.5, null], color: '#123456', format: 'number' },
      { label: 'Конверсия', data: [12.5, null], color: '#654321', format: 'percent' },
    ]);
    fixture.detectChanges();
    await fixture.whenStable();

    const tableText =
      (fixture.nativeElement as HTMLElement).querySelector('table.chart-data-table')?.textContent ??
      '';
    expect(tableText).toContain('4,50');
    expect(tableText).toContain('12,50\u00A0%');
  });

  it('renders all 366 rows when chart labels repeat', async () => {
    const chart: ChartLike = { destroy: vi.fn(), update: vi.fn(), setData: vi.fn() };
    const create = vi.fn((canvas: HTMLCanvasElement, config: LineChartConfig) => {
      void canvas;
      void config;
      return chart;
    });
    await TestBed.configureTestingModule({
      imports: [Host],
      providers: [{ provide: ChartFactory, useValue: { create } }],
    }).compileComponents();
    const fixture = TestBed.createComponent(Host);
    const labels = Array.from({ length: 366 }, () => '01.01');
    const data = Array.from({ length: 366 }, (_, index) => index);
    fixture.componentInstance.labels.set(labels);
    fixture.componentInstance.datasets.set([
      { label: 'GMV', data, color: '#123456', format: 'money' },
    ]);
    fixture.detectChanges();
    await fixture.whenStable();

    const rows = (fixture.nativeElement as HTMLElement).querySelectorAll(
      'table.chart-data-table tbody tr',
    );
    expect(rows).toHaveLength(366);
    expect(create).toHaveBeenCalledTimes(1);
    expect(create.mock.calls[0]?.[1].labels).toHaveLength(366);
  });

  it('normalizes computed CSS colors for canvas drawing', () => {
    expect(normalizeCssColor(' #f5f5f5 ')).toBe('#f5f5f5');
    expect(normalizeCssColor('rgb(10, 20, 30)')).toBe('rgb(10, 20, 30)');
    expect(normalizeCssColor('color(srgb 0.5 0.25 1)')).toBe('rgb(128, 64, 255)');
    expect(normalizeCssColor('color(srgb 0.5 0.25 1 / 0.5)')).toBe('rgba(128, 64, 255, 0.5)');
    expect(normalizeCssColor('light-dark(#1c1c1e, #f5f5f5)')).toBeNull();
  });

  it('maps default series colors through theme CSS variables when available', () => {
    expect(
      resolveSeriesColor('#2563eb', (name) => (name === '--app-chart-blue' ? '#60a5fa' : null)),
    ).toBe('#60a5fa');
    expect(
      resolveSeriesColor(
        '#2563eb',
        (name) => (name === '--app-chart-blue' ? 'light-dark(#2563eb, #60a5fa)' : null),
        (name) => (name === '--app-chart-blue' ? '#60a5fa' : null),
      ),
    ).toBe('#60a5fa');
    expect(resolveSeriesColor('#2563eb', () => null)).toBe('#2563eb');
    expect(resolveSeriesColor('#123456', () => '#ffffff')).toBe('#123456');
  });

  it('shows an empty state and destroys the chart when data disappears', async () => {
    const chart: ChartLike = { destroy: vi.fn(), update: vi.fn(), setData: vi.fn() };
    const create = vi.fn(() => chart);
    await TestBed.configureTestingModule({
      imports: [Host],
      providers: [{ provide: ChartFactory, useValue: { create } }],
    }).compileComponents();
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    await fixture.whenStable();
    expect(create).toHaveBeenCalledTimes(1);

    fixture.componentInstance.labels.set([]);
    fixture.detectChanges();
    await fixture.whenStable();

    expect(fixture.nativeElement.textContent).toContain('Нет данных за период');
    expect(chart.destroy).toHaveBeenCalledTimes(1);
  });
});
