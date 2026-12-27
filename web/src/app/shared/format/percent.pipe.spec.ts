import { PercentPipe, SignedPercentPipe, formatPercent, formatSignedPercent } from './percent.pipe';

describe('percent formatting', () => {
  it('formats percentages with a comma', () => {
    expect(formatPercent(60)).toBe('60,00%');
    expect(formatPercent(60.4)).toBe('60,40%');
    expect(formatPercent(null)).toBe('—');
  });

  it('formats signed changes', () => {
    expect(formatSignedPercent(12.34)).toBe('+12,3%');
    expect(formatSignedPercent(-5)).toBe('-5,0%');
    expect(formatSignedPercent(0)).toBe('0,0%');
    expect(formatSignedPercent(-0.04)).toBe('0,0%');
    expect(formatSignedPercent(null)).toBe('—');
  });

  it('works through the pipes', () => {
    expect(new PercentPipe().transform(48.96)).toBe('48,96%');
    expect(new SignedPercentPipe().transform(12.34)).toBe('+12,3%');
  });
});
