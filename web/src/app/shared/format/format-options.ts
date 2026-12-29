import type {
  DateFormatPreference,
  NumberFormatPreference,
} from '../../core/preferences/preferences.service';

export interface NumberFormatOptions {
  numberFormat?: NumberFormatPreference;
}

export interface DateFormatOptions {
  dateFormat?: DateFormatPreference;
}

export const NBSP = '\u00A0';
export const MINUS = '\u2212';

export function groupSeparator(options?: NumberFormatOptions): string {
  return options?.numberFormat === 'en' ? ',' : NBSP;
}

export function decimalSeparator(options?: NumberFormatOptions): string {
  return options?.numberFormat === 'en' ? '.' : ',';
}

export function groupDigits(whole: string, options?: NumberFormatOptions): string {
  return whole.replace(/\B(?=(\d{3})+(?!\d))/g, groupSeparator(options));
}
