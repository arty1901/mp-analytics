import { Pipe, PipeTransform } from '@angular/core';

const MOSCOW_OFFSET_MS = 3 * 60 * 60 * 1000;
const ISO_DATE_PATTERN = /^(\d{4})-(\d{2})-(\d{2})$/;

function pad(value: number): string {
  return String(value).padStart(2, '0');
}

export function formatMskDate(value: string | null | undefined): string {
  if (!value) {
    return '—';
  }

  const dateOnly = ISO_DATE_PATTERN.exec(value);
  if (dateOnly) {
    return `${dateOnly[3]}.${dateOnly[2]}.${dateOnly[1]}`;
  }

  const parsed = new Date(value);
  if (Number.isNaN(parsed.getTime())) {
    return '—';
  }

  const msk = new Date(parsed.getTime() + MOSCOW_OFFSET_MS);
  return `${pad(msk.getUTCDate())}.${pad(msk.getUTCMonth() + 1)}.${msk.getUTCFullYear()}`;
}

export function formatMskDateTime(value: string | null | undefined): string {
  if (!value) {
    return '—';
  }

  const parsed = new Date(value);
  if (Number.isNaN(parsed.getTime())) {
    return '—';
  }

  const msk = new Date(parsed.getTime() + MOSCOW_OFFSET_MS);
  return `${pad(msk.getUTCDate())}.${pad(msk.getUTCMonth() + 1)}.${msk.getUTCFullYear()} ${pad(
    msk.getUTCHours(),
  )}:${pad(msk.getUTCMinutes())}`;
}

@Pipe({ name: 'appMskDate' })
export class MskDatePipe implements PipeTransform {
  transform(value: string | null | undefined): string {
    return formatMskDate(value);
  }
}

@Pipe({ name: 'appMskDateTime' })
export class MskDateTimePipe implements PipeTransform {
  transform(value: string | null | undefined): string {
    return formatMskDateTime(value);
  }
}
