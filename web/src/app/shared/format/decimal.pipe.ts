import { Pipe, PipeTransform } from '@angular/core';

const NBSP = '\u00A0';
const MINUS = '\u2212';

export function formatDecimal(value: number | null | undefined): string {
  if (value === null || value === undefined || !Number.isFinite(value)) {
    return '—';
  }

  const fixed = Math.abs(value).toFixed(2);
  const [whole = '0', fraction = '00'] = fixed.split('.');
  const grouped = whole.replace(/\B(?=(\d{3})+(?!\d))/g, NBSP);
  const sign = value < 0 && Number(fixed) !== 0 ? MINUS : '';
  return `${sign}${grouped},${fraction}`;
}

@Pipe({ name: 'appDecimal' })
export class DecimalPipe implements PipeTransform {
  transform(value: number | null | undefined): string {
    return formatDecimal(value);
  }
}
