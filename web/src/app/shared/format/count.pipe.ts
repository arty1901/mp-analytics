import { Inject, Optional, Pipe, type PipeTransform } from '@angular/core';
import { PreferencesService } from '../../core/preferences/preferences.service';
import { NBSP, MINUS, groupDigits, type NumberFormatOptions } from './format-options';

export function formatCount(
  value: number | null | undefined,
  options?: NumberFormatOptions,
): string {
  if (value === null || value === undefined || !Number.isFinite(value)) {
    return '—';
  }

  const rounded = Math.round(value);
  const sign = rounded < 0 ? MINUS : '';
  return `${sign}${groupDigits(String(Math.abs(rounded)), options)}`;
}

export function formatCompactCount(
  value: number | null | undefined,
  options?: NumberFormatOptions,
): string {
  if (value === null || value === undefined || !Number.isFinite(value)) {
    return '—';
  }

  const absolute = Math.abs(value);
  if (absolute >= 1_000_000_000) {
    return `${compactCountNumber(value / 1_000_000_000, options)}${NBSP}млрд`;
  }

  if (absolute >= 1_000_000) {
    return `${compactCountNumber(value / 1_000_000, options)}${NBSP}млн`;
  }

  if (absolute >= 1_000) {
    return `${compactCountNumber(value / 1_000, options)}${NBSP}тыс.`;
  }

  return formatCount(value, options);
}

function compactCountNumber(value: number, options?: NumberFormatOptions): string {
  const fixed = Math.abs(value).toFixed(1);
  const sign = value < 0 && Number(fixed) !== 0 ? MINUS : '';
  const separator = options?.numberFormat === 'en' ? '.' : ',';
  return `${sign}${fixed.replace('.', separator).replace(separator === '.' ? /\.0$/ : /,0$/, '')}`;
}

@Pipe({ name: 'appCount', pure: false })
export class CountPipe implements PipeTransform {
  constructor(
    // eslint-disable-next-line @angular-eslint/prefer-inject -- direct pipe construction in tests
    @Optional()
    @Inject(PreferencesService)
    private readonly preferences?: PreferencesService,
  ) {}

  transform(value: number | null | undefined): string {
    return formatCount(value, { numberFormat: this.preferences?.numberFormat() });
  }
}
