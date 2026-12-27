import { formatMoney, MoneyPipe } from './money.pipe';

describe('formatMoney', () => {
  it('formats rubles with Russian separators', () => {
    expect(formatMoney(1234567.5)).toBe('1 234 567,50 ₽');
    expect(formatMoney(0)).toBe('0,00 ₽');
    expect(formatMoney(-1234.5)).toBe('-1 234,50 ₽');
    expect(formatMoney(-0.004)).toBe('0,00 ₽');
    expect(formatMoney(999)).toBe('999,00 ₽');
  });

  it('returns a dash for missing values', () => {
    expect(formatMoney(null)).toBe('—');
    expect(formatMoney(undefined)).toBe('—');
    expect(formatMoney(Number.NaN)).toBe('—');
  });

  it('works through the pipe', () => {
    expect(new MoneyPipe().transform(1000)).toBe('1 000,00 ₽');
  });
});
