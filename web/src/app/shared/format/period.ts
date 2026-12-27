export type PeriodPreset = 7 | 30 | 90;

export interface PeriodRange {
  from: string;
  to: string;
  preset: PeriodPreset | null;
}

const MOSCOW_OFFSET_MS = 3 * 60 * 60 * 1000;
const ISO_DATE_PATTERN = /^\d{4}-\d{2}-\d{2}$/;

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

export function isPeriodRangeValid(range: Pick<PeriodRange, 'from' | 'to'>): boolean {
  return (
    ISO_DATE_PATTERN.test(range.from) && ISO_DATE_PATTERN.test(range.to) && range.from <= range.to
  );
}
