import { TestBed } from '@angular/core/testing';
import {
  PreferencesService,
  PREFERENCES_STORAGE_KEY,
} from '../../core/preferences/preferences.service';
import { CountPipe, formatCount } from './count.pipe';
import { DecimalPipe, formatDecimal } from './decimal.pipe';
import { MoneyPipe, formatCompactMoney, formatMoney } from './money.pipe';
import { MskDatePipe, MskDateTimePipe, formatMskDate, formatMskDateTime } from './msk-date.pipe';
import { PercentPipe, SignedPercentPipe, formatPercent, formatSignedPercent } from './percent.pipe';

const NBSP = '\u00A0';
const MINUS = '\u2212';

describe('format preferences', () => {
  beforeEach(() => {
    localStorage.clear();
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({});
  });

  afterEach(() => {
    localStorage.clear();
    delete document.documentElement.dataset['theme'];
    delete document.documentElement.dataset['density'];
    document.documentElement.style.removeProperty('color-scheme');
  });

  it('switches number separators to the en format', () => {
    expect(formatCount(1234567, { numberFormat: 'en' })).toBe('1,234,567');
    expect(formatCount(-1500, { numberFormat: 'en' })).toBe(`${MINUS}1,500`);
    expect(formatMoney(1234.5, { numberFormat: 'en' })).toBe(`1,234.50${NBSP}₽`);
    expect(formatDecimal(1234.5, { numberFormat: 'en' })).toBe('1,234.50');
    expect(formatCompactMoney(1500, { numberFormat: 'en' })).toBe(`1.5${NBSP}тыс.${NBSP}₽`);
    expect(formatPercent(60.4, { numberFormat: 'en' })).toBe(`60.40${NBSP}%`);
    expect(formatSignedPercent(12.34, { numberFormat: 'en' })).toBe(`+12.3${NBSP}%`);
  });

  it('keeps the existing ru format by default', () => {
    expect(formatCount(1234567)).toBe(`1${NBSP}234${NBSP}567`);
    expect(formatMoney(1234.5)).toBe(`1${NBSP}234,50${NBSP}₽`);
    expect(formatPercent(60.4)).toBe(`60,40${NBSP}%`);
  });

  it('formats dates as ISO when requested', () => {
    expect(formatMskDate('2026-12-27', { dateFormat: 'yyyy-MM-dd' })).toBe('2026-12-27');
    expect(formatMskDate('2026-12-27T22:30:00Z', { dateFormat: 'yyyy-MM-dd' })).toBe('2026-12-28');
    expect(formatMskDateTime('2026-12-27T22:30:00Z', { dateFormat: 'yyyy-MM-dd' })).toBe(
      '2026-12-28 01:30',
    );
    expect(formatMskDate(null, { dateFormat: 'yyyy-MM-dd' })).toBe('—');
  });

  it('pipes react to PreferencesService updates', () => {
    const preferences = TestBed.inject(PreferencesService);
    const count = new CountPipe(preferences);
    const money = new MoneyPipe(preferences);
    const decimal = new DecimalPipe(preferences);
    const percent = new PercentPipe(preferences);
    const signed = new SignedPercentPipe(preferences);
    const date = new MskDatePipe(preferences);
    const dateTime = new MskDateTimePipe(preferences);

    expect(count.transform(1234567)).toBe(`1${NBSP}234${NBSP}567`);
    expect(date.transform('2026-12-27')).toBe('27.12.2026');

    preferences.update({ numberFormat: 'en', dateFormat: 'yyyy-MM-dd' });

    expect(count.transform(1234567)).toBe('1,234,567');
    expect(money.transform(1234.5)).toBe(`1,234.50${NBSP}₽`);
    expect(decimal.transform(1234.5)).toBe('1,234.50');
    expect(percent.transform(60.4)).toBe(`60.40${NBSP}%`);
    expect(signed.transform(12.34)).toBe(`+12.3${NBSP}%`);
    expect(date.transform('2026-12-27')).toBe('2026-12-27');
    expect(dateTime.transform('2026-12-27T22:30:00Z')).toBe('2026-12-28 01:30');
  });

  it('reads stored preferences on service construction', () => {
    localStorage.setItem(
      PREFERENCES_STORAGE_KEY,
      JSON.stringify({ numberFormat: 'en', dateFormat: 'yyyy-MM-dd' }),
    );
    const preferences = TestBed.inject(PreferencesService);

    expect(new MoneyPipe(preferences).transform(1000)).toBe(`1,000.00${NBSP}₽`);
    expect(new MskDatePipe(preferences).transform('2026-12-27')).toBe('2026-12-27');
  });
});
