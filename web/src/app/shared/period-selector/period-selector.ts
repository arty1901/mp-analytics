import { ChangeDetectionStrategy, Component, computed, model } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import {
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
})
export class PeriodSelector {
  readonly period = model.required<PeriodRange>();

  protected readonly presetOptions: readonly PresetOption[] = [
    { days: 7, label: '7 дней' },
    { days: 30, label: '30 дней' },
    { days: 90, label: '90 дней' },
  ];
  protected readonly validationError = computed(() => periodValidationError(this.period()));
  protected readonly valid = computed(() => this.validationError() === null);
  protected readonly maxDate = moscowToday();

  protected selectPreset(days: PeriodPreset): void {
    this.period.set(periodForPreset(days));
  }

  protected onFromChange(event: Event): void {
    const from = (event.target as HTMLInputElement).value;
    this.period.set({ from, to: this.period().to, preset: null });
  }

  protected onToChange(event: Event): void {
    const to = (event.target as HTMLInputElement).value;
    this.period.set({ from: this.period().from, to, preset: null });
  }
}
