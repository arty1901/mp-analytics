import {
  addDays,
  isPeriodRangeValid,
  millisecondsUntilNextMoscowMidnight,
  moscowToday,
  periodForPreset,
  periodValidationError,
} from './period';

describe('period utils', () => {
  it('computes the current date in Moscow time', () => {
    expect(moscowToday(new Date('2026-12-27T20:59:59Z'))).toBe('2026-12-27');
    expect(moscowToday(new Date('2026-12-27T21:00:00Z'))).toBe('2026-12-28');
    expect(moscowToday(new Date('2026-12-27T22:30:00Z'))).toBe('2026-12-28');
  });

  it('builds inclusive presets', () => {
    expect(periodForPreset(7, '2026-12-28')).toEqual({
      from: '2026-12-22',
      to: '2026-12-28',
      preset: 7,
    });
    expect(periodForPreset(30, '2026-12-28')).toEqual({
      from: '2026-11-29',
      to: '2026-12-28',
      preset: 30,
    });
    expect(periodForPreset(90, '2026-12-28')).toEqual({
      from: '2026-09-30',
      to: '2026-12-28',
      preset: 90,
    });
  });

  it('adds days across month and year boundaries', () => {
    expect(addDays('2026-12-31', 1)).toBe('2027-01-01');
    expect(addDays('2026-03-01', -1)).toBe('2026-02-28');
  });

  it('validates date ranges', () => {
    expect(isPeriodRangeValid({ from: '2026-12-01', to: '2026-12-01' })).toBe(true);
    expect(isPeriodRangeValid({ from: '2026-12-01', to: '2026-12-07' })).toBe(true);
    expect(isPeriodRangeValid({ from: '2026-12-07', to: '2026-12-01' })).toBe(false);
    expect(isPeriodRangeValid({ from: '', to: '2026-12-01' })).toBe(false);
    expect(isPeriodRangeValid({ from: '01.12.2026', to: '2026-12-01' })).toBe(false);
  });

  it('rejects impossible calendar dates, future dates and periods over 366 days', () => {
    expect(periodValidationError({ from: '', to: '2026-12-02' }, '2026-12-28')).toBe(
      'Укажите даты начала и окончания периода',
    );
    expect(periodValidationError({ from: '2026-02-31', to: '2026-03-01' }, '2026-12-28')).toBe(
      'Укажите корректные даты периода',
    );
    expect(periodValidationError({ from: '2026-12-01', to: '2026-12-29' }, '2026-12-28')).toBe(
      'Дата окончания не может быть позже сегодняшнего дня',
    );
    expect(periodValidationError({ from: '2025-01-01', to: '2026-01-02' }, '2026-12-28')).toBe(
      'Период не должен превышать 366 дней',
    );
    expect(
      periodValidationError({ from: '2026-12-01', to: '2026-12-07' }, '2026-12-28'),
    ).toBeNull();
  });

  it('computes the delay until the next Moscow midnight', () => {
    expect(millisecondsUntilNextMoscowMidnight(new Date('2026-12-27T20:59:00Z'))).toBe(60_000);
    expect(millisecondsUntilNextMoscowMidnight(new Date('2026-12-27T22:30:00Z'))).toBe(81_000_000);
  });
});
