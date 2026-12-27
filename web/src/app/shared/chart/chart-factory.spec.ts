import { vi } from 'vitest';
import { ChartFactory } from './chart-factory';

interface FakeChartData {
  labels: unknown;
  datasets: Record<string, unknown>[];
}

interface FakeChartInstance {
  canvas: unknown;
  config: { type: string; data: FakeChartData; options: Record<string, unknown> };
  data: FakeChartData;
  options: Record<string, unknown>;
  destroy: ReturnType<typeof vi.fn>;
  update: ReturnType<typeof vi.fn>;
}

const chartMocks = vi.hoisted(() => {
  const instances: FakeChartInstance[] = [];
  const register = vi.fn();

  class FakeChart {
    data: FakeChartData;
    options: Record<string, unknown>;
    destroy = vi.fn();
    update = vi.fn();

    constructor(
      canvas: unknown,
      config: { type: string; data: FakeChartData; options: Record<string, unknown> },
    ) {
      this.data = config.data;
      this.options = config.options;
      instances.push({
        canvas,
        config,
        data: this.data,
        options: this.options,
        destroy: this.destroy,
        update: this.update,
      });
    }

    static register = register;
  }

  return { instances, register, FakeChart };
});

vi.mock('chart.js', () => ({
  Chart: chartMocks.FakeChart,
  LineController: {},
  LineElement: {},
  PointElement: {},
  LinearScale: {},
  CategoryScale: {},
  Tooltip: {},
  Legend: {},
  Filler: {},
}));

describe('ChartFactory', () => {
  beforeEach(() => {
    chartMocks.instances.length = 0;
    chartMocks.register.mockClear();
  });

  it('registers Chart.js components and builds line chart configuration', () => {
    const factory = new ChartFactory();
    expect(chartMocks.register).toHaveBeenCalledTimes(1);

    const canvas = document.createElement('canvas');
    const chart = factory.create(canvas, {
      labels: ['27.12'],
      datasets: [{ label: 'GMV', data: [100], color: '#ff0000' }],
    });

    expect(chartMocks.instances).toHaveLength(1);
    const instance = chartMocks.instances[0]!;
    expect(instance.canvas).toBe(canvas);
    expect(instance.config.type).toBe('line');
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
