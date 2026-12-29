import { Inject, Optional, Pipe, type PipeTransform } from '@angular/core';
import { PreferencesService } from '../../core/preferences/preferences.service';
import type { DateFormatOptions } from './format-options';

const MOSCOW_OFFSET_MS = 3 * 60 * 60 * 1000;
const ISO_DATE_PATTERN = /^(\d{4})-(\d{2})-(\d{2})$/;

function pad(value: number): string {
  return String(value).padStart(2, '0');
}

function renderDate(year: string, month: string, day: string, options?: DateFormatOptions): string {
  return options?.dateFormat === 'yyyy-MM-dd'
    ? `${year}-${month}-${day}`
    : `${day}.${month}.${year}`;
}

export function formatMskDate(
  value: string | null | undefined,
  options?: DateFormatOptions,
): string {
  if (!value) {
    return '—';
  }

  const dateOnly = ISO_DATE_PATTERN.exec(value);
  if (dateOnly) {
    return renderDate(dateOnly[1]!, dateOnly[2]!, dateOnly[3]!, options);
  }

  const parsed = new Date(value);
  if (Number.isNaN(parsed.getTime())) {
    return '—';
  }

  const msk = new Date(parsed.getTime() + MOSCOW_OFFSET_MS);
  return renderDate(
    String(msk.getUTCFullYear()),
    pad(msk.getUTCMonth() + 1),
    pad(msk.getUTCDate()),
    options,
  );
}

export function formatMskDateTime(
  value: string | null | undefined,
  options?: DateFormatOptions,
): string {
  if (!value) {
    return '—';
  }

  const parsed = new Date(value);
  if (Number.isNaN(parsed.getTime())) {
    return '—';
  }

  const msk = new Date(parsed.getTime() + MOSCOW_OFFSET_MS);
  const date = renderDate(
    String(msk.getUTCFullYear()),
    pad(msk.getUTCMonth() + 1),
    pad(msk.getUTCDate()),
    options,
  );
  return `${date} ${pad(msk.getUTCHours())}:${pad(msk.getUTCMinutes())}`;
}

@Pipe({ name: 'appMskDate', pure: false })
export class MskDatePipe implements PipeTransform {
  constructor(
    // eslint-disable-next-line @angular-eslint/prefer-inject -- direct pipe construction in tests
    @Optional()
    @Inject(PreferencesService)
    private readonly preferences?: PreferencesService,
  ) {}

  transform(value: string | null | undefined): string {
    return formatMskDate(value, { dateFormat: this.preferences?.dateFormat() });
  }
}

@Pipe({ name: 'appMskDateTime', pure: false })
export class MskDateTimePipe implements PipeTransform {
  constructor(
    // eslint-disable-next-line @angular-eslint/prefer-inject -- direct pipe construction in tests
    @Optional()
    @Inject(PreferencesService)
    private readonly preferences?: PreferencesService,
  ) {}

  transform(value: string | null | undefined): string {
    return formatMskDateTime(value, { dateFormat: this.preferences?.dateFormat() });
  }
}
