import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  input,
  model,
  signal,
} from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import {
  millisecondsUntilNextMoscowMidnight,
  moscowToday,
  periodForPreset,
  periodValidationError,
  type PeriodPreset,
  type PeriodRange,
} from '../format/period';

interface PresetOption {
  days: PeriodPreset;
  label: string;
}

@Component({
  selector: 'app-period-selector',
  imports: [MatButtonModule],
  templateUrl: './period-selector.html',
  styleUrl: './period-selector.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '[class.period-selector-stacked]': 'stacked()' },
})
export class PeriodSelector {
  readonly period = model.required<PeriodRange>();
  readonly stacked = input(false);

  protected readonly presetOptions: readonly PresetOption[] = [
    { days: 7, label: '7 дней' },
    { days: 30, label: '30 дней' },
    { days: 90, label: '90 дней' },
  ];
  protected readonly validationError = computed(() => periodValidationError(this.period()));
  protected readonly valid = computed(() => this.validationError() === null);
  protected readonly maxDate = signal(moscowToday());
  private midnightTimer: ReturnType<typeof setTimeout> | null = null;

  constructor() {
    this.scheduleMidnightRefresh();
    inject(DestroyRef).onDestroy(() => this.clearMidnightTimer());
  }

  protected refreshMaxDate(): void {
    this.maxDate.set(moscowToday());
  }

  protected selectPreset(days: PeriodPreset): void {
    this.refreshMaxDate();
    this.period.set(periodForPreset(days));
  }

  protected onFromChange(event: Event): void {
    this.refreshMaxDate();
    const from = (event.target as HTMLInputElement).value;
    this.period.set({ from, to: this.period().to, preset: null });
  }

  protected onToChange(event: Event): void {
    this.refreshMaxDate();
    const to = (event.target as HTMLInputElement).value;
    this.period.set({ from: this.period().from, to, preset: null });
  }

  private scheduleMidnightRefresh(): void {
    this.clearMidnightTimer();
    this.midnightTimer = setTimeout(() => {
      this.midnightTimer = null;
      this.refreshMaxDate();
      this.scheduleMidnightRefresh();
    }, millisecondsUntilNextMoscowMidnight());
  }

  private clearMidnightTimer(): void {
    if (this.midnightTimer !== null) {
      clearTimeout(this.midnightTimer);
      this.midnightTimer = null;
    }
  }
}
