import { Pipe, PipeTransform } from '@angular/core';

const NBSP = '\u00A0';
const MINUS = '\u2212';

export function formatPercent(value: number | null | undefined): string {
  if (value === null || value === undefined || !Number.isFinite(value)) {
    return '—';
  }

  const fixed = Math.abs(value).toFixed(2);
  const sign = value < 0 && Number(fixed) !== 0 ? MINUS : '';
  return `${sign}${fixed.replace('.', ',')}${NBSP}%`;
}

export function formatSignedPercent(value: number | null | undefined): string {
  if (value === null || value === undefined || !Number.isFinite(value)) {
    return '—';
  }

  const rounded = Number(value.toFixed(1));
  if (rounded === 0) {
    return `0,0${NBSP}%`;
  }

  const sign = rounded > 0 ? '+' : MINUS;
  return `${sign}${Math.abs(rounded).toFixed(1).replace('.', ',')}${NBSP}%`;
}

@Pipe({ name: 'appPercent' })
export class PercentPipe implements PipeTransform {
  transform(value: number | null | undefined): string {
    return formatPercent(value);
  }
}

@Pipe({ name: 'appSignedPercent' })
export class SignedPercentPipe implements PipeTransform {
  transform(value: number | null | undefined): string {
    return formatSignedPercent(value);
  }
}
