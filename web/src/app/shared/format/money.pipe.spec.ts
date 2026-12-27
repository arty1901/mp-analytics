import { formatCompactMoney, formatMoney, MoneyPipe } from './money.pipe';

const NBSP = '\u00A0';
const MINUS = '\u2212';

describe('formatMoney', () => {
  it('formats rubles with non-breaking separators and typographic minus', () => {
    expect(formatMoney(1234567.5)).toBe(`1${NBSP}234${NBSP}567,50${NBSP}₽`);
    expect(formatMoney(0)).toBe(`0,00${NBSP}₽`);
    expect(formatMoney(-1234.5)).toBe(`${MINUS}1${NBSP}234,50${NBSP}₽`);
    expect(formatMoney(-0.004)).toBe(`0,00${NBSP}₽`);
    expect(formatMoney(999)).toBe(`999,00${NBSP}₽`);
  });

  it('returns a dash for missing values', () => {
    expect(formatMoney(null)).toBe('—');
    expect(formatMoney(undefined)).toBe('—');
    expect(formatMoney(Number.NaN)).toBe('—');
  });

  it('works through the pipe', () => {
    expect(new MoneyPipe().transform(1000)).toBe(`1${NBSP}000,00${NBSP}₽`);
  });
});

describe('formatCompactMoney', () => {
  it('formats thousands, millions and billions', () => {
    expect(formatCompactMoney(1500)).toBe(`1,5${NBSP}тыс.${NBSP}₽`);
    expect(formatCompactMoney(2_000_000)).toBe(`2${NBSP}млн${NBSP}₽`);
    expect(formatCompactMoney(1_250_000_000)).toBe(`1,3${NBSP}млрд${NBSP}₽`);
    expect(formatCompactMoney(-12_000)).toBe(`${MINUS}12${NBSP}тыс.${NBSP}₽`);
    expect(formatCompactMoney(500)).toBe(`500,00${NBSP}₽`);
    expect(formatCompactMoney(null)).toBe('—');
  });
});
