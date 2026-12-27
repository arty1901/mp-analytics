import { Pipe, PipeTransform } from '@angular/core';

const NBSP = '\u00A0';
const MINUS = '\u2212';

export function formatCount(value: number | null | undefined): string {
  if (value === null || value === undefined || !Number.isFinite(value)) {
    return '—';
  }

  const rounded = Math.round(value);
  const sign = rounded < 0 ? MINUS : '';
  const grouped = String(Math.abs(rounded)).replace(/\B(?=(\d{3})+(?!\d))/g, NBSP);
  return `${sign}${grouped}`;
}

export function formatCompactCount(value: number | null | undefined): string {
  if (value === null || value === undefined || !Number.isFinite(value)) {
    return '—';
  }

  const absolute = Math.abs(value);
  if (absolute >= 1_000_000_000) {
    return `${compactCountNumber(value / 1_000_000_000)}${NBSP}млрд`;
  }

  if (absolute >= 1_000_000) {
    return `${compactCountNumber(value / 1_000_000)}${NBSP}млн`;
  }

  if (absolute >= 1_000) {
    return `${compactCountNumber(value / 1_000)}${NBSP}тыс.`;
  }

  return formatCount(value);
}

function compactCountNumber(value: number): string {
  const fixed = Math.abs(value).toFixed(1);
  const sign = value < 0 && Number(fixed) !== 0 ? MINUS : '';
  return `${sign}${fixed.replace('.', ',').replace(/,0$/, '')}`;
}

@Pipe({ name: 'appCount' })
export class CountPipe implements PipeTransform {
  transform(value: number | null | undefined): string {
    return formatCount(value);
  }
}
