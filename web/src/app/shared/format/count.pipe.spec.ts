import { CountPipe, formatCompactCount, formatCount } from './count.pipe';

const NBSP = '\u00A0';
const MINUS = '\u2212';

describe('formatCount', () => {
  it('formats grouped integer counts and handles missing values', () => {
    expect(formatCount(1234567)).toBe(`1${NBSP}234${NBSP}567`);
    expect(formatCount(0)).toBe('0');
    expect(formatCount(-1500)).toBe(`${MINUS}1${NBSP}500`);
    expect(formatCount(null)).toBe('—');
    expect(formatCount(undefined)).toBe('—');
    expect(formatCount(Number.NaN)).toBe('—');
    expect(new CountPipe().transform(42)).toBe('42');
  });

  it('formats compact counts for chart axes', () => {
    expect(formatCompactCount(1500)).toBe(`1,5${NBSP}тыс.`);
    expect(formatCompactCount(2_000_000)).toBe(`2${NBSP}млн`);
    expect(formatCompactCount(1_250_000_000)).toBe(`1,3${NBSP}млрд`);
    expect(formatCompactCount(500)).toBe('500');
    expect(formatCompactCount(null)).toBe('—');
  });
});
