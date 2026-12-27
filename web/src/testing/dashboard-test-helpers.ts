import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import type { Type } from '@angular/core';
import { vi } from 'vitest';
import {
  ChartFactory,
  type ChartLike,
  type LineChartConfig,
} from '../app/shared/chart/chart-factory';

export type ChartCreateMock = ReturnType<
  typeof vi.fn<(canvas: HTMLCanvasElement, config: LineChartConfig) => ChartLike>
>;

export interface DashboardTestContext {
  http: HttpTestingController;
  createChart: ChartCreateMock;
  navigateSpy: ReturnType<typeof vi.spyOn>;
}

export function configureDashboardTest<T>(component: Type<T>): DashboardTestContext {
  vi.useFakeTimers({ toFake: ['Date'] });
  vi.setSystemTime(new Date('2026-12-27T22:30:00Z'));
  const chart: ChartLike = { destroy: vi.fn(), update: vi.fn(), setData: vi.fn() };
  const createChart = vi.fn(() => chart);
  TestBed.configureTestingModule({
    imports: [component],
    providers: [
      provideHttpClient(),
      provideHttpClientTesting(),
      provideRouter([]),
      { provide: ChartFactory, useValue: { create: createChart } },
    ],
  });
  return {
    http: TestBed.inject(HttpTestingController),
    createChart,
    navigateSpy: vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true),
  };
}

export async function renderDashboardPage<T>(component: Type<T>) {
  const fixture = TestBed.createComponent(component);
  fixture.detectChanges();
  await fixture.whenStable();
  return fixture;
}

export function expectDashboardTableAccessibility(
  element: HTMLElement,
  expectedTables: number,
): void {
  const regions = Array.from(element.querySelectorAll<HTMLElement>('.dashboard-table-scroll'));
  expect(regions).toHaveLength(expectedTables);
  for (const region of regions) {
    expect(region.getAttribute('tabindex')).toBe('0');
    expect(region.getAttribute('role')).toBe('region');
    expect(region.getAttribute('aria-label')).toBeTruthy();
  }

  expect(element.querySelectorAll('.dashboard-table caption')).toHaveLength(expectedTables);
  const headers = Array.from(element.querySelectorAll<HTMLTableCellElement>('.dashboard-table th'));
  expect(headers.every((header) => header.getAttribute('scope') !== null)).toBe(true);
}

export function readAskAiUrl(element: HTMLElement, context: string): URL {
  const url = new URL(
    element.querySelector<HTMLAnchorElement>('app-ask-ai-button a.ask-ai-button')?.href ?? '',
  );
  expect(url.pathname).toBe('/ai');
  expect(url.searchParams.get('context')).toBe(context);
  return url;
}
