import { Inject, Optional, Pipe, type PipeTransform } from '@angular/core';
import { PreferencesService } from '../../core/preferences/preferences.service';
import { NBSP, MINUS, decimalSeparator, type NumberFormatOptions } from './format-options';

export function formatPercent(
  value: number | null | undefined,
  options?: NumberFormatOptions,
): string {
  if (value === null || value === undefined || !Number.isFinite(value)) {
    return '—';
  }

  const fixed = Math.abs(value).toFixed(2);
  const sign = value < 0 && Number(fixed) !== 0 ? MINUS : '';
  return `${sign}${fixed.replace('.', decimalSeparator(options))}${NBSP}%`;
}

export function formatSignedPercent(
  value: number | null | undefined,
  options?: NumberFormatOptions,
): string {
  if (value === null || value === undefined || !Number.isFinite(value)) {
    return '—';
  }

  const rounded = Number(value.toFixed(1));
  if (rounded === 0) {
    return `0,0${NBSP}%`;
  }

  const sign = rounded > 0 ? '+' : MINUS;
  return `${sign}${Math.abs(rounded).toFixed(1).replace('.', decimalSeparator(options))}${NBSP}%`;
}

@Pipe({ name: 'appPercent', pure: false })
export class PercentPipe implements PipeTransform {
  constructor(
    // eslint-disable-next-line @angular-eslint/prefer-inject -- direct pipe construction in tests
    @Optional()
    @Inject(PreferencesService)
    private readonly preferences?: PreferencesService,
  ) {}

  transform(value: number | null | undefined): string {
    return formatPercent(value, { numberFormat: this.preferences?.numberFormat() });
  }
}

@Pipe({ name: 'appSignedPercent', pure: false })
export class SignedPercentPipe implements PipeTransform {
  constructor(
    // eslint-disable-next-line @angular-eslint/prefer-inject -- direct pipe construction in tests
    @Optional()
    @Inject(PreferencesService)
    private readonly preferences?: PreferencesService,
  ) {}

  transform(value: number | null | undefined): string {
    return formatSignedPercent(value, { numberFormat: this.preferences?.numberFormat() });
  }
}
