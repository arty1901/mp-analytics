import { PercentPipe, SignedPercentPipe, formatPercent, formatSignedPercent } from './percent.pipe';

const NBSP = '\u00A0';
const MINUS = '\u2212';

describe('percent formatting', () => {
  it('formats percentages with a comma and non-breaking space', () => {
    expect(formatPercent(60)).toBe(`60,00${NBSP}%`);
    expect(formatPercent(60.4)).toBe(`60,40${NBSP}%`);
    expect(formatPercent(-5.5)).toBe(`${MINUS}5,50${NBSP}%`);
    expect(formatPercent(-0.001)).toBe(`0,00${NBSP}%`);
    expect(formatPercent(null)).toBe('—');
  });

  it('formats signed changes with a typographic minus', () => {
    expect(formatSignedPercent(12.34)).toBe(`+12,3${NBSP}%`);
    expect(formatSignedPercent(-5)).toBe(`${MINUS}5,0${NBSP}%`);
    expect(formatSignedPercent(0)).toBe(`0,0${NBSP}%`);
    expect(formatSignedPercent(-0.04)).toBe(`0,0${NBSP}%`);
    expect(formatSignedPercent(null)).toBe('—');
  });

  it('works through the pipes', () => {
    expect(new PercentPipe().transform(48.96)).toBe(`48,96${NBSP}%`);
    expect(new SignedPercentPipe().transform(12.34)).toBe(`+12,3${NBSP}%`);
  });
});
