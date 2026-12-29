import { Inject, Optional, Pipe, type PipeTransform } from '@angular/core';
import { PreferencesService } from '../../core/preferences/preferences.service';
import {
  NBSP,
  MINUS,
  decimalSeparator,
  groupDigits,
  type NumberFormatOptions,
} from './format-options';

export function formatMoney(
  value: number | null | undefined,
  options?: NumberFormatOptions,
): string {
  if (value === null || value === undefined || !Number.isFinite(value)) {
    return '—';
  }

  const fixed = Math.abs(value).toFixed(2);
  const [whole = '0', fraction = '00'] = fixed.split('.');
  const grouped = groupDigits(whole, options);
  const sign = value < 0 && Number(fixed) !== 0 ? MINUS : '';
  return `${sign}${grouped}${decimalSeparator(options)}${fraction}${NBSP}₽`;
}

export function formatCompactMoney(
  value: number | null | undefined,
  options?: NumberFormatOptions,
): string {
  if (value === null || value === undefined || !Number.isFinite(value)) {
    return '—';
  }

  const absolute = Math.abs(value);
  if (absolute >= 1_000_000_000) {
    return `${compactNumber(value / 1_000_000_000, options)}${NBSP}млрд${NBSP}₽`;
  }

  if (absolute >= 1_000_000) {
    return `${compactNumber(value / 1_000_000, options)}${NBSP}млн${NBSP}₽`;
  }

  if (absolute >= 1_000) {
    return `${compactNumber(value / 1_000, options)}${NBSP}тыс.${NBSP}₽`;
  }

  return formatMoney(value, options);
}

function compactNumber(value: number, options?: NumberFormatOptions): string {
  const fixed = Math.abs(value).toFixed(1);
  const sign = value < 0 && Number(fixed) !== 0 ? MINUS : '';
  const separator = decimalSeparator(options);
  return `${sign}${fixed.replace('.', separator).replace(separator === '.' ? /\.0$/ : /,0$/, '')}`;
}

@Pipe({ name: 'appMoney', pure: false })
export class MoneyPipe implements PipeTransform {
  constructor(
    // eslint-disable-next-line @angular-eslint/prefer-inject -- direct pipe construction in tests
    @Optional()
    @Inject(PreferencesService)
    private readonly preferences?: PreferencesService,
  ) {}

  transform(value: number | null | undefined): string {
    return formatMoney(value, { numberFormat: this.preferences?.numberFormat() });
  }
}
