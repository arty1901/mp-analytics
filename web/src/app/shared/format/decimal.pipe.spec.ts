import { DecimalPipe, formatDecimal } from './decimal.pipe';

const NBSP = '\u00A0';
const MINUS = '\u2212';

describe('formatDecimal', () => {
  it('formats decimal values with grouped thousands and comma fraction', () => {
    expect(formatDecimal(1234.5)).toBe(`1${NBSP}234,50`);
    expect(formatDecimal(0)).toBe('0,00');
    expect(formatDecimal(-12.345)).toBe(`${MINUS}12,35`);
    expect(formatDecimal(-0.001)).toBe('0,00');
    expect(new DecimalPipe().transform(3.14159)).toBe('3,14');
  });

  it('returns a dash for missing values', () => {
    expect(formatDecimal(null)).toBe('—');
    expect(formatDecimal(undefined)).toBe('—');
    expect(formatDecimal(Number.POSITIVE_INFINITY)).toBe('—');
  });
});
