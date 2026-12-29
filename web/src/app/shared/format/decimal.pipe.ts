import { Inject, Optional, Pipe, type PipeTransform } from '@angular/core';
import { PreferencesService } from '../../core/preferences/preferences.service';
import { MINUS, decimalSeparator, groupDigits, type NumberFormatOptions } from './format-options';

export function formatDecimal(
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
  return `${sign}${grouped}${decimalSeparator(options)}${fraction}`;
}

@Pipe({ name: 'appDecimal', pure: false })
export class DecimalPipe implements PipeTransform {
  constructor(
    // eslint-disable-next-line @angular-eslint/prefer-inject -- direct pipe construction in tests
    @Optional()
    @Inject(PreferencesService)
    private readonly preferences?: PreferencesService,
  ) {}

  transform(value: number | null | undefined): string {
    return formatDecimal(value, { numberFormat: this.preferences?.numberFormat() });
  }
}
