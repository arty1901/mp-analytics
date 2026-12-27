import { TestBed } from '@angular/core/testing';
import { vi } from 'vitest';
import {
  CHART_CONSTRUCTOR,
  ChartFactory,
  type ChartInstanceLike,
  type LineChartDatasetInput,
} from './chart-factory';

interface FakeChartConfig {
  type: string;
  data: { labels: unknown; datasets: Record<string, unknown>[] };
  options: Record<string, unknown>;
}

class FakeChart implements ChartInstanceLike {
  readonly destroy = vi.fn();
  readonly update = vi.fn();
  readonly data: FakeChartConfig['data'];

  constructor(
    readonly canvas: HTMLCanvasElement,
    readonly config: FakeChartConfig,
  ) {
    this.data = config.data;
    FakeChart.instances.push(this);
  }

  static readonly instances: FakeChart[] = [];
}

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
});
