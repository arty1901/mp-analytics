import { MskDatePipe, MskDateTimePipe, formatMskDate, formatMskDateTime } from './msk-date.pipe';

describe('MSK date formatting', () => {
  it('formats date-only values and dates crossing midnight UTC', () => {
    expect(formatMskDate('2026-12-27')).toBe('27.12.2026');
    expect(formatMskDate('2026-12-27T22:30:00Z')).toBe('28.12.2026');
    expect(formatMskDate(null)).toBe('—');
    expect(formatMskDate('not-a-date')).toBe('—');
  });

  it('formats timestamps in Moscow time', () => {
    expect(formatMskDateTime('2026-12-27T22:30:00Z')).toBe('28.12.2026 01:30');
    expect(formatMskDateTime('2026-12-27T10:05:00Z')).toBe('27.12.2026 13:05');
    expect(formatMskDateTime(null)).toBe('—');
  });

  it('works through the pipes', () => {
    expect(new MskDatePipe().transform('2026-12-27')).toBe('27.12.2026');
    expect(new MskDateTimePipe().transform('2026-12-27T10:05:00Z')).toBe('27.12.2026 13:05');
  });
});
