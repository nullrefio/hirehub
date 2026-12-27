import { MIN_SHARE_TOTAL, buildDonut, donutSummary, ringSlice } from './donut-model';

describe('buildDonut', () => {
  it('drops zero-valued inputs and totals the rest', () => {
    const model = buildDonut([
      { key: 'a', label: 'Screen', value: 3 },
      { key: 'b', label: 'Interview', value: 0 },
      { key: 'c', label: 'Offer', value: 4 },
    ]);
    expect(model.segments.map((s) => s.key)).toEqual(['a', 'c']);
    expect(model.total).toBe(7);
    expect(model.isEmpty).toBe(false);
  });

  it('is empty when there is nothing', () => {
    expect(buildDonut([]).isEmpty).toBe(true);
    expect(buildDonut([{ key: 'a', label: 'A', value: 0 }]).isEmpty).toBe(true);
  });

  it('shows shares from five items up and counts only below, at the edge', () => {
    const four = buildDonut([{ key: 'a', label: 'A', value: 3 }, { key: 'b', label: 'B', value: 1 }]);
    expect(four.total).toBe(MIN_SHARE_TOTAL - 1);
    expect(four.showShare).toBe(false);
    expect(four.segments.every((s) => s.percent === null)).toBe(true);

    const five = buildDonut([{ key: 'a', label: 'A', value: 3 }, { key: 'b', label: 'B', value: 2 }]);
    expect(five.showShare).toBe(true);
    expect(five.segments.map((s) => s.percent)).toEqual([60, 40]);
  });

  it('gives neighbours a different colour slot and cycles the patterns', () => {
    const model = buildDonut(Array.from({ length: 10 }, (_, i) => ({ key: `k${i}`, label: `L${i}`, value: 1 })));
    for (let i = 1; i < model.segments.length; i++) {
      expect(model.segments[i].slot).not.toBe(model.segments[i - 1].slot);
      expect(model.segments[i].pattern).not.toBe(model.segments[i - 1].pattern);
    }
    expect(model.segments[8].slot).toBe(1);
  });

  it('draws one path per segment, and a single segment as a full ring', () => {
    const one = buildDonut([{ key: 'a', label: 'A', value: 9 }]);
    expect(one.segments[0].path.match(/M /g)?.length).toBe(2);
    const two = buildDonut([{ key: 'a', label: 'A', value: 1 }, { key: 'b', label: 'B', value: 1 }]);
    expect(two.segments.every((s) => s.path.startsWith('M '))).toBe(true);
  });
});

describe('ringSlice', () => {
  it('uses the large-arc flag past half a turn', () => {
    expect(ringSlice(0, 90)).toContain(' 0 0 1 ');
    expect(ringSlice(0, 270)).toContain(' 0 1 1 ');
  });
});

describe('donutSummary', () => {
  it('says there is nothing when empty', () => {
    expect(donutSummary(buildDonut([]), 'candidates', 'in open jobs')).toBe('No candidates in open jobs.');
  });

  it('names the largest group with its share only when shares are shown', () => {
    const big = buildDonut([{ key: 'a', label: 'Screen', value: 6 }, { key: 'b', label: 'Offer', value: 2 }]);
    expect(donutSummary(big, 'candidates', 'in open jobs')).toBe('8 candidates in open jobs, in 2 groups. Screen is the largest group with 6 (75%).');
    const small = buildDonut([{ key: 'a', label: 'Screen', value: 1 }]);
    expect(donutSummary(small, 'candidates', 'in open jobs')).toBe('1 candidate in open jobs, in 1 group. Screen has 1.');
  });
});
