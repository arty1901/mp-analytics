import { Pipe, PipeTransform } from '@angular/core';

const NBSP = '\u00A0';
const MINUS = '\u2212';

export function formatMoney(value: number | null | undefined): string {
  if (value === null || value === undefined || !Number.isFinite(value)) {
    return '—';
  }

  const fixed = Math.abs(value).toFixed(2);
  const [whole = '0', fraction = '00'] = fixed.split('.');
  const grouped = whole.replace(/\B(?=(\d{3})+(?!\d))/g, NBSP);
  const sign = value < 0 && Number(fixed) !== 0 ? MINUS : '';
  return `${sign}${grouped},${fraction}${NBSP}₽`;
}

export function formatCompactMoney(value: number | null | undefined): string {
  if (value === null || value === undefined || !Number.isFinite(value)) {
    return '—';
  }

  const absolute = Math.abs(value);
  if (absolute >= 1_000_000_000) {
    return `${compactNumber(value / 1_000_000_000)}${NBSP}млрд${NBSP}₽`;
  }

  if (absolute >= 1_000_000) {
    return `${compactNumber(value / 1_000_000)}${NBSP}млн${NBSP}₽`;
  }

  if (absolute >= 1_000) {
    return `${compactNumber(value / 1_000)}${NBSP}тыс.${NBSP}₽`;
  }

  return formatMoney(value);
}

function compactNumber(value: number): string {
  const fixed = Math.abs(value).toFixed(1);
  const sign = value < 0 && Number(fixed) !== 0 ? MINUS : '';
  return `${sign}${fixed.replace('.', ',').replace(/,0$/, '')}`;
}

@Pipe({ name: 'appMoney' })
export class MoneyPipe implements PipeTransform {
  transform(value: number | null | undefined): string {
    return formatMoney(value);
  }
}
