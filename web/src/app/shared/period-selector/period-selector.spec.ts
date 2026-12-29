import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { vi } from 'vitest';
import { periodForPreset, type PeriodRange } from '../format/period';
import { PeriodSelector } from './period-selector';

@Component({
  imports: [PeriodSelector],
  template: `<app-period-selector [(period)]="period" [stacked]="stacked()" />`,
})
class Host {
  readonly period = signal<PeriodRange>(periodForPreset(30));
  readonly stacked = signal(false);
}

describe('PeriodSelector', () => {
  beforeEach(() => {
    vi.useFakeTimers({ toFake: ['Date'] });
    vi.setSystemTime(new Date('2026-12-27T22:30:00Z'));
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  async function create() {
    await TestBed.configureTestingModule({ imports: [Host] }).compileComponents();
    const fixture = TestBed.createComponent(Host);
    await fixture.whenStable();
    return fixture;
  }

  it('selects presets relative to today in Moscow time', async () => {
    const fixture = await create();
    const element = fixture.nativeElement as HTMLElement;

    expect(fixture.componentInstance.period()).toEqual({
      from: '2026-11-29',
      to: '2026-12-28',
      preset: 30,
    });

    (element.querySelectorAll('.preset-button')[0] as HTMLButtonElement).click();
    fixture.detectChanges();

    expect(fixture.componentInstance.period()).toEqual({
      from: '2026-12-22',
      to: '2026-12-28',
      preset: 7,
    });
    expect(element.querySelectorAll('.preset-button')[0]?.getAttribute('aria-pressed')).toBe(
      'true',
    );
  });

  it('accepts manual dates, clears the preset and validates the range', async () => {
    const fixture = await create();
    const element = fixture.nativeElement as HTMLElement;
    const inputs = element.querySelectorAll<HTMLInputElement>('input[type="date"]');
    const [fromInput, toInput] = [inputs[0]!, inputs[1]!];

    fromInput.value = '2026-12-01';
    fromInput.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    expect(fixture.componentInstance.period()).toEqual({
      from: '2026-12-01',
      to: '2026-12-28',
      preset: null,
    });

    toInput.value = '2026-11-01';
    toInput.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    expect(element.textContent).toContain('Дата начала должна быть не позже даты окончания');
    const error = element.querySelector<HTMLElement>('.period-error');
    expect(error?.id).toBe('period-error');
    expect(error?.getAttribute('role')).toBe('alert');
    expect(fromInput.getAttribute('aria-describedby')).toBe('period-error');
    expect(toInput.getAttribute('aria-describedby')).toBe('period-error');

    toInput.value = '2026-12-28';
    toInput.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    expect(element.textContent).not.toContain('Дата начала должна быть не позже даты окончания');
    expect(fromInput.getAttribute('aria-describedby')).toBeNull();
    expect(toInput.getAttribute('aria-describedby')).toBeNull();
    expect(fixture.componentInstance.period().to).toBe('2026-12-28');

    toInput.value = '2026-12-31';
    toInput.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    expect(element.textContent).toContain('Дата окончания не может быть позже сегодняшнего дня');
  });

  it('shows a message when a date input is empty or invalid', async () => {
    const fixture = await create();
    const element = fixture.nativeElement as HTMLElement;
    const fromInput = element.querySelectorAll<HTMLInputElement>('input[type="date"]')[0]!;

    fromInput.value = '2026-02-31';
    fromInput.dispatchEvent(new Event('change'));
    fixture.detectChanges();

    expect(element.textContent).toContain('Укажите даты начала и окончания периода');
  });

  it('refreshes the maximum date after Moscow midnight', () => {
    vi.useFakeTimers({ toFake: ['Date', 'setTimeout', 'clearTimeout'] });
    vi.setSystemTime(new Date('2026-12-27T20:59:30Z'));
    TestBed.configureTestingModule({ imports: [Host] });
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const dateInput = element.querySelector<HTMLInputElement>('input[type="date"]')!;

    expect(dateInput.getAttribute('max')).toBe('2026-12-27');

    vi.advanceTimersByTime(31_000);
    fixture.detectChanges();

    expect(dateInput.getAttribute('max')).toBe('2026-12-28');
    fixture.destroy();
  });

  it('gives date inputs descriptive accessible names', async () => {
    const fixture = await create();
    const element = fixture.nativeElement as HTMLElement;
    const inputs = element.querySelectorAll<HTMLInputElement>('input[type="date"]');

    expect(inputs[0]?.getAttribute('aria-label')).toBe('Дата начала');
    expect(inputs[1]?.getAttribute('aria-label')).toBe('Дата окончания');
  });

  it('applies stacked layout class when requested for narrow containers', async () => {
    const fixture = await create();
    const element = fixture.nativeElement as HTMLElement;
    const selector = element.querySelector<HTMLElement>('app-period-selector')!;

    expect(selector.classList.contains('period-selector-stacked')).toBe(false);

    fixture.componentInstance.stacked.set(true);
    fixture.detectChanges();

    expect(selector.classList.contains('period-selector-stacked')).toBe(true);
  });
});
