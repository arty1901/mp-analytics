import { Component, type Type } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { vi } from 'vitest';
import { ScrollHintDirective } from './scroll-hint.directive';

class ResizeObserverStub implements ResizeObserver {
  static instances: ResizeObserverStub[] = [];
  readonly observed: Element[] = [];
  disconnected = false;
  private readonly callback: ResizeObserverCallback;

  constructor(callback: ResizeObserverCallback) {
    this.callback = callback;
    ResizeObserverStub.instances.push(this);
  }

  observe(target: Element): void {
    if (!this.observed.includes(target)) {
      this.observed.push(target);
    }
  }

  unobserve(target: Element): void {
    const index = this.observed.indexOf(target);
    if (index >= 0) {
      this.observed.splice(index, 1);
    }
  }

  disconnect(): void {
    this.observed.length = 0;
    this.disconnected = true;
  }

  trigger(): void {
    this.callback([], this);
  }
}

@Component({
  imports: [ScrollHintDirective],
  template: `
    <p class="dashboard-table-hint">Прокрутите таблицу вбок, чтобы увидеть все колонки.</p>
    <div class="dashboard-table-scroll" appScrollHint>
      <table>
        <tbody>
          <tr>
            <td>SKU</td>
          </tr>
        </tbody>
      </table>
    </div>
  `,
})
class DashboardTableHost {}

@Component({
  imports: [ScrollHintDirective],
  template: `
    <p class="table-scroll-hint">Прокрутите таблицу вбок, чтобы увидеть все колонки.</p>
    <div class="table-scroll" appScrollHint>
      <table>
        <tbody>
          <tr>
            <td>SKU</td>
          </tr>
        </tbody>
      </table>
    </div>
  `,
})
class SummaryTableHost {}

function setWidths(element: HTMLElement, scrollWidth: number, clientWidth: number): void {
  Object.defineProperty(element, 'scrollWidth', { configurable: true, value: scrollWidth });
  Object.defineProperty(element, 'clientWidth', { configurable: true, value: clientWidth });
}

function create<T>(component: Type<T>) {
  const fixture = TestBed.createComponent(component);
  fixture.detectChanges();
  const root = fixture.nativeElement as HTMLElement;
  return { fixture, root };
}

describe('ScrollHintDirective', () => {
  beforeEach(() => {
    ResizeObserverStub.instances = [];
    vi.stubGlobal('ResizeObserver', ResizeObserverStub);
  });

  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it('shows the dashboard table hint only while the table overflows', () => {
    const { root } = create(DashboardTableHost);
    const scroll = root.querySelector<HTMLElement>('.dashboard-table-scroll')!;
    const hint = root.querySelector<HTMLElement>('.dashboard-table-hint')!;
    const observer = ResizeObserverStub.instances[0]!;

    expect(hint.classList.contains('is-visible')).toBe(false);

    setWidths(scroll, 800, 600);
    observer.trigger();
    expect(hint.classList.contains('is-visible')).toBe(true);

    setWidths(scroll, 600, 600);
    observer.trigger();
    expect(hint.classList.contains('is-visible')).toBe(false);

    setWidths(scroll, 601, 600);
    observer.trigger();
    expect(hint.classList.contains('is-visible')).toBe(false);

    setWidths(scroll, 602, 600);
    observer.trigger();
    expect(hint.classList.contains('is-visible')).toBe(true);
  });

  it('supports the summary table hint class', () => {
    const { root } = create(SummaryTableHost);
    const scroll = root.querySelector<HTMLElement>('.table-scroll')!;
    const hint = root.querySelector<HTMLElement>('.table-scroll-hint')!;
    const observer = ResizeObserverStub.instances[0]!;

    setWidths(scroll, 900, 700);
    observer.trigger();

    expect(hint.classList.contains('is-visible')).toBe(true);
  });

  it('observes the scroll container and its table, then cleans up on destroy', () => {
    const { fixture, root } = create(DashboardTableHost);
    const scroll = root.querySelector<HTMLElement>('.dashboard-table-scroll')!;
    const hint = root.querySelector<HTMLElement>('.dashboard-table-hint')!;
    const table = root.querySelector<HTMLTableElement>('table')!;
    const observer = ResizeObserverStub.instances[0]!;

    expect(observer.observed).toEqual(expect.arrayContaining([scroll, table]));
    setWidths(scroll, 900, 700);
    observer.trigger();
    expect(hint.classList.contains('is-visible')).toBe(true);

    fixture.destroy();

    expect(hint.classList.contains('is-visible')).toBe(false);
    expect(observer.disconnected).toBe(true);
  });
});
