import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { vi } from 'vitest';
import {
  type ChartLike,
  ChartFactory,
  type LineChartConfig,
  type LineChartDatasetInput,
} from './chart-factory';
import { LineChart } from './line-chart';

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
    );

    fixture.destroy();
    expect(destroy).toHaveBeenCalledTimes(1);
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
