import { niceCountScale, niceScale, shortDate } from './chart-scale';

describe('chart-scale', () => {
  it.each([
    [0, 1, [0, 1]],
    [1, 1, [0, 1]],
    [3, 3, [0, 1, 2, 3]],
    [5, 5, [0, 1, 2, 3, 4, 5]],
    [6, 6, [0, 2, 4, 6]],
    [7, 8, [0, 2, 4, 6, 8]],
    [23, 25, [0, 5, 10, 15, 20, 25]],
    [101, 150, [0, 50, 100, 150]],
  ])('niceCountScale(%d) has a whole-number step and tops out at %d', (max, top, ticks) => {
    const scale = niceCountScale(max);
    expect(scale.top).toBe(top);
    expect(scale.ticks).toEqual(ticks);
    expect(scale.ticks.every(Number.isInteger)).toBe(true);
  });

  it('niceCountScale rounds a fractional maximum up and ignores a negative one', () => {
    expect(niceCountScale(2.2).top).toBe(3);
    expect(niceCountScale(-4)).toEqual({ top: 1, ticks: [0, 1] });
  });

  it('niceScale is unchanged: a clean top on a 1, 2 or 5 step', () => {
    expect(niceScale(0).top).toBe(1);
    expect(niceScale(87).top).toBe(100);
    expect(niceScale(87).ticks).toEqual([0, 50, 100]);
  });

  it('shortDate formats a calendar day without shifting it by the time zone', () => {
    expect(shortDate('2026-03-05')).toBe('5 Mar');
    expect(shortDate('2026-12-31')).toBe('31 Dec');
    expect(shortDate('not a date')).toBe('not a date');
  });
});
