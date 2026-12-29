import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { vi } from 'vitest';
import { TelegramService } from '../../core/telegram/telegram.service';
import {
  type BarChartConfig,
  type ChartLike,
  ChartFactory,
  type LineChartDatasetInput,
} from './chart-factory';
import { BarChart } from './bar-chart';

@Component({
  imports: [BarChart],
  template: `<app-bar-chart
    [labels]="labels()"
    [datasets]="datasets()"
    [horizontal]="horizontal()"
    [stacked]="stacked()"
    ariaLabel="Продажи по категориям"
  />`,
})
class Host {
  readonly labels = signal<string[]>(['Одежда', 'Обувь']);
  readonly datasets = signal<LineChartDatasetInput[]>([
    { label: 'GMV', data: [100, 200], color: '#123456' },
  ]);
  readonly horizontal = signal(false);
  readonly stacked = signal(false);
}

describe('BarChart', () => {
  it('creates, updates and destroys the bar chart with fallback table', async () => {
    const chart: ChartLike = { destroy: vi.fn(), update: vi.fn(), setData: vi.fn() };
    const createBar = vi.fn((canvas: HTMLCanvasElement, config: BarChartConfig) => {
      void canvas;
      void config;
      return chart;
    });
    await TestBed.configureTestingModule({
      imports: [Host],
      providers: [{ provide: ChartFactory, useValue: { createBar } }],
    }).compileComponents();
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    await fixture.whenStable();

    expect(createBar).toHaveBeenCalledTimes(1);
    const [, config] = createBar.mock.calls[0]!;
    expect(config.labels).toEqual(['Одежда', 'Обувь']);
    expect(config.horizontal).toBe(false);
    expect(config.stacked).toBe(false);
    expect(config.theme).toMatchObject({ textColor: expect.any(String) });
    const element = fixture.nativeElement as HTMLElement;
    expect(element.querySelector('table.chart-data-table')?.textContent).toContain('Одежда');
    expect(element.querySelector('table.chart-data-table td')?.textContent).toContain('100');

    fixture.componentInstance.labels.set(['Одежда']);
    fixture.componentInstance.datasets.set([{ label: 'GMV', data: [150], color: '#123456' }]);
    fixture.componentInstance.horizontal.set(true);
    fixture.componentInstance.stacked.set(true);
    fixture.detectChanges();
    await fixture.whenStable();

    expect(chart.destroy).toHaveBeenCalledTimes(1);
    expect(createBar).toHaveBeenCalledTimes(2);
    expect(createBar.mock.calls[1]![1]).toMatchObject({
      labels: ['Одежда'],
      datasets: [{ label: 'GMV', data: [150], color: '#123456' }],
      horizontal: true,
      stacked: true,
    });
    expect(chart.setData).not.toHaveBeenCalled();

    fixture.destroy();
    expect(chart.destroy).toHaveBeenCalledTimes(2);
  });

  it('uses the Telegram theme for chart colors', async () => {
    const scheme = signal<'light' | 'dark'>('dark');
    const params = signal<Record<string, string>>({
      text_color: '#f5f5f5',
      hint_color: '#aaaaaa',
      secondary_bg_color: '#202020',
    });
    const chart: ChartLike = { destroy: vi.fn(), update: vi.fn(), setData: vi.fn() };
    const createBar = vi.fn((canvas: HTMLCanvasElement, config: BarChartConfig) => {
      void canvas;
      void config;
      return chart;
    });
    await TestBed.configureTestingModule({
      imports: [Host],
      providers: [
        { provide: ChartFactory, useValue: { createBar } },
        { provide: TelegramService, useValue: { colorScheme: scheme, themeParams: params } },
      ],
    }).compileComponents();
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    await fixture.whenStable();

    expect(createBar.mock.calls[0]![1].theme).toMatchObject({
      textColor: '#f5f5f5',
      mutedColor: '#aaaaaa',
      tooltipBackground: '#202020',
    });
  });

  it('shows an empty state when no data exists', async () => {
    const createBar = vi.fn();
    await TestBed.configureTestingModule({
      imports: [Host],
      providers: [{ provide: ChartFactory, useValue: { createBar } }],
    }).compileComponents();
    const fixture = TestBed.createComponent(Host);
    fixture.componentInstance.labels.set([]);
    fixture.detectChanges();

    expect(fixture.nativeElement.textContent).toContain('Нет данных за период');
    expect(createBar).not.toHaveBeenCalled();
  });
});
