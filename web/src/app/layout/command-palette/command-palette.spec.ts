import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { SavedViewsService } from '../../core/saved-views/saved-views.service';
import { periodForPreset } from '../../shared/format/period';
import { CommandPalette } from './command-palette';

@Component({ template: '' })
class StubPage {}

@Component({
  imports: [CommandPalette],
  template: `
    <button type="button" class="trigger" (click)="open.set(true)">Поиск</button>
    <app-command-palette [open]="open()" (closed)="open.set(false)" />
  `,
})
class Host {
  readonly open = signal(false);
}

describe('CommandPalette', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    localStorage.clear();
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({
      imports: [Host],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([
          { path: 'overview', component: StubPage },
          { path: 'analytics', component: StubPage },
          { path: 'reports', component: StubPage },
          { path: 'settings', component: StubPage },
          { path: 'explorer', component: StubPage },
          { path: 'views', component: StubPage },
        ]),
      ],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    http.verify();
    localStorage.clear();
    delete document.documentElement.dataset['theme'];
    delete document.documentElement.dataset['density'];
    document.documentElement.style.removeProperty('color-scheme');
  });

  async function openPalette() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const trigger = element.querySelector<HTMLButtonElement>('.trigger')!;
    trigger.focus();
    trigger.click();
    fixture.detectChanges();
    await fixture.whenStable();
    return { fixture, element, trigger };
  }

  function typeQuery(element: HTMLElement, value: string): void {
    const input = element.querySelector<HTMLInputElement>('.command-input')!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
  }

  function expectMetrics() {
    return http.expectOne('/api/v1/metrics');
  }

  it('searches metrics and navigates with the selected metric query', async () => {
    const { fixture, element, trigger } = await openPalette();
    const router = TestBed.inject(Router);
    expect(element.querySelector('[role="dialog"]')).not.toBeNull();
    expect(element.querySelectorAll('.cdk-focus-trap-anchor')).toHaveLength(2);
    expect(element.querySelector('.command-input')?.getAttribute('role')).toBe('combobox');
    expect(document.activeElement).toBe(element.querySelector('.command-input'));

    expectMetrics().flush([
      {
        code: 'gmv_bought',
        title: 'GMV выкупленный',
        formula: 'Сумма выкупленных заказов',
        source: 'orders',
        granularity: 'day',
        available: true,
        note: null,
      },
    ]);
    typeQuery(element, 'gmv');
    fixture.detectChanges();

    const item = element.querySelector<HTMLButtonElement>('.command-item')!;
    expect(item.textContent).toContain('GMV выкупленный');
    expect(item.textContent).toContain('Сумма выкупленных заказов');
    item.click();
    fixture.detectChanges();
    await fixture.whenStable();

    expect(router.url).toBe('/analytics?metric=gmv_bought');
    expect(fixture.componentInstance.open()).toBe(false);
    expect(trigger.isConnected).toBe(true);
  });

  it('supports keyboard navigation, selection and Escape', async () => {
    const { fixture, element, trigger } = await openPalette();
    const router = TestBed.inject(Router);
    expectMetrics().flush([]);
    fixture.detectChanges();

    const items = Array.from(element.querySelectorAll<HTMLButtonElement>('.command-item'));
    expect(items[0]?.textContent).toContain('Обзор');
    expect(items[1]?.textContent).toContain('Аналитика');
    expect(element.querySelector('.command-item.active')?.textContent).toContain('Обзор');

    const input = element.querySelector<HTMLInputElement>('.command-input')!;
    input.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowDown', bubbles: true }));
    fixture.detectChanges();
    expect(element.querySelector('.command-item.active')?.textContent).toContain('Аналитика');
    input.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
    fixture.detectChanges();
    await fixture.whenStable();
    expect(router.url).toBe('/analytics');
    expect(fixture.componentInstance.open()).toBe(false);

    fixture.componentInstance.open.set(true);
    fixture.detectChanges();
    await fixture.whenStable();
    expectMetrics().flush([]);
    fixture.detectChanges();
    const reopenedInput = element.querySelector<HTMLInputElement>('.command-input')!;
    reopenedInput.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    fixture.detectChanges();
    await fixture.whenStable();
    expect(fixture.componentInstance.open()).toBe(false);
    expect(element.querySelector('[role="dialog"]')).toBeNull();
    expect(document.activeElement).toBe(trigger);
  });

  it('includes saved views with their route and query params', async () => {
    const savedViews = TestBed.inject(SavedViewsService);
    savedViews.create({
      name: 'Мой обзор',
      section: 'overview',
      route: '/overview',
      queryParams: { marketplace: 'wb' },
      periodMode: 'fixed',
      favorites: true,
    });
    const { fixture, element } = await openPalette();
    const router = TestBed.inject(Router);
    expectMetrics().flush([]);
    typeQuery(element, 'мой');
    fixture.detectChanges();

    const item = element.querySelector<HTMLButtonElement>('.command-item')!;
    expect(item.textContent).toContain('Мой обзор');
    item.click();
    fixture.detectChanges();
    await fixture.whenStable();

    expect(router.url).toBe('/overview?marketplace=wb');
    expect(fixture.componentInstance.open()).toBe(false);
  });

  it('recalculates relative saved-view periods when opening from the palette', async () => {
    const savedViews = TestBed.inject(SavedViewsService);
    const expected = periodForPreset(7);
    savedViews.create({
      name: 'Недельный обзор',
      section: 'overview',
      route: '/overview',
      queryParams: { from: '2020-01-01', to: '2020-01-07' },
      periodMode: 'relative',
      favorites: false,
    });
    const { fixture, element } = await openPalette();
    const router = TestBed.inject(Router);
    expectMetrics().flush([]);
    typeQuery(element, 'недельный');
    fixture.detectChanges();

    element.querySelector<HTMLButtonElement>('.command-item')!.click();
    fixture.detectChanges();
    await fixture.whenStable();

    const url = new URL(router.url, 'http://localhost');
    expect(url.searchParams.get('from')).toBe(expected.from);
    expect(url.searchParams.get('to')).toBe(expected.to);
    expect(fixture.componentInstance.open()).toBe(false);
  });

  it('shows navigation when the metric registry fails and an empty state for no matches', async () => {
    const { fixture, element } = await openPalette();
    expectMetrics().flush('error', { status: 500, statusText: 'Server Error' });
    fixture.detectChanges();

    expect(element.querySelector('.command-item')?.textContent).toContain('Обзор');
    typeQuery(element, 'неттакого-раздела');
    fixture.detectChanges();
    expect(element.querySelector('.command-empty')?.textContent).toContain('Ничего не найдено');
  });
});
