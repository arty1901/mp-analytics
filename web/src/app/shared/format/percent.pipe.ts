import { Pipe, PipeTransform } from '@angular/core';

export function formatPercent(value: number | null | undefined): string {
  if (value === null || value === undefined || !Number.isFinite(value)) {
    return '—';
  }

  return `${value.toFixed(2).replace('.', ',')}%`;
}

export function formatSignedPercent(value: number | null | undefined): string {
  if (value === null || value === undefined || !Number.isFinite(value)) {
    return '—';
  }

  const fixed = value.toFixed(1);
  if (Number(fixed) === 0) {
    return '0,0%';
  }

  const sign = value > 0 ? '+' : '-';
  return `${sign}${Math.abs(Number(fixed)).toFixed(1).replace('.', ',')}%`;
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
