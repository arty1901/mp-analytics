export type PeriodPreset = 7 | 30 | 90;

export interface PeriodRange {
  from: string;
  to: string;
  preset: PeriodPreset | null;
}

export const MAX_PERIOD_DAYS = 366;

const MOSCOW_OFFSET_MS = 3 * 60 * 60 * 1000;
const ISO_DATE_PATTERN = /^\d{4}-\d{2}-\d{2}$/;
const DAY_MS = 24 * 60 * 60 * 1000;

function pad(value: number): string {
  return String(value).padStart(2, '0');
}

export function moscowToday(now: Date = new Date()): string {
  const moscow = new Date(now.getTime() + MOSCOW_OFFSET_MS);
  return `${moscow.getUTCFullYear()}-${pad(moscow.getUTCMonth() + 1)}-${pad(moscow.getUTCDate())}`;
}

export function addDays(isoDate: string, days: number): string {
  const date = new Date(`${isoDate}T00:00:00.000Z`);
  date.setUTCDate(date.getUTCDate() + days);
  return date.toISOString().slice(0, 10);
}

export function periodForPreset(preset: PeriodPreset, today: string = moscowToday()): PeriodRange {
  return {
    from: addDays(today, -(preset - 1)),
    to: today,
    preset,
  };
}

export function periodValidationError(
  range: Pick<PeriodRange, 'from' | 'to'>,
  today: string = moscowToday(),
): string | null {
  if (!range.from.trim() || !range.to.trim()) {
    return 'Укажите даты начала и окончания периода';
  }

  const fromMs = parseIsoDate(range.from);
  const toMs = parseIsoDate(range.to);
  if (fromMs === null || toMs === null) {
    return 'Укажите корректные даты периода';
  }

  if (fromMs > toMs) {
    return 'Дата начала должна быть не позже даты окончания';
  }

  const todayMs = parseIsoDate(today);
  if (todayMs !== null && toMs > todayMs) {
    return 'Дата окончания не может быть позже сегодняшнего дня';
  }

  if ((toMs - fromMs) / DAY_MS + 1 > MAX_PERIOD_DAYS) {
    return `Период не должен превышать ${MAX_PERIOD_DAYS} дней`;
  }

  return null;
}

export function isPeriodRangeValid(range: Pick<PeriodRange, 'from' | 'to'>): boolean {
  return periodValidationError(range) === null;
}

export function millisecondsUntilNextMoscowMidnight(now: Date = new Date()): number {
  const moscow = new Date(now.getTime() + MOSCOW_OFFSET_MS);
  const nextMidnightUtc =
    Date.UTC(moscow.getUTCFullYear(), moscow.getUTCMonth(), moscow.getUTCDate() + 1) -
    MOSCOW_OFFSET_MS;
  return Math.max(1_000, nextMidnightUtc - now.getTime());
}

function parseIsoDate(value: string): number | null {
  if (!ISO_DATE_PATTERN.test(value)) {
    return null;
  }

  const [year, month, day] = value.split('-').map(Number) as [number, number, number];
  const timestamp = Date.UTC(year, month - 1, day);
  const date = new Date(timestamp);
  if (
    date.getUTCFullYear() !== year ||
    date.getUTCMonth() !== month - 1 ||
    date.getUTCDate() !== day
  ) {
    return null;
  }

  return timestamp;
}
