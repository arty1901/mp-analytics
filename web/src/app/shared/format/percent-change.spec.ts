import { percentChange } from './percent-change';

describe('percentChange', () => {
  it('calculates change relative to the previous value', () => {
    expect(percentChange(120, 100)).toBeCloseTo(20);
    expect(percentChange(80, 100)).toBeCloseTo(-20);
    expect(percentChange(0, 100)).toBeCloseTo(-100);
  });

  it('returns null when there is no positive base', () => {
    expect(percentChange(100, 0)).toBeNull();
    expect(percentChange(100, -5)).toBeNull();
    expect(percentChange(Number.NaN, 100)).toBeNull();
  });
});
