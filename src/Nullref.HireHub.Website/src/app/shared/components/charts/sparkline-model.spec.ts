import { SPARK_HEIGHT, SPARK_PAD, SPARK_WIDTH, buildSparkline, countText, describeSparkline } from './sparkline-model';

describe('sparkline-model', () => {
  it('counts with the right singular and plural', () => {
    expect(countText(1, 'submittals')).toBe('1 submittal');
    expect(countText(0, 'submittals')).toBe('0 submittals');
    expect(countText(3, 'interviews')).toBe('3 interviews');
  });

  it('lays points out left to right on a scale that starts at zero', () => {
    const m = buildSparkline([0, 2, 4], ['a', 'b', 'c'], 'offers');
    expect(m.points.map((p) => p.x)).toEqual([SPARK_PAD, SPARK_WIDTH / 2, SPARK_WIDTH - SPARK_PAD]);
    expect(m.points[0].y).toBe(m.baselineY);
    expect(m.points[2].y).toBe(SPARK_PAD);
    expect(m.max).toBe(4);
    expect(m.total).toBe(6);
    expect(m.baselineY).toBe(SPARK_HEIGHT - SPARK_PAD);
    expect(m.line.startsWith('M')).toBe(true);
    expect(m.area.endsWith('Z')).toBe(true);
    expect(m.points[1].label).toBe('b');
  });

  it('keeps a run of zeros on the baseline and has no peak', () => {
    const m = buildSparkline([0, 0, 0], [], 'starts');
    expect(m.isEmpty).toBe(true);
    expect(m.peak).toBeNull();
    expect(m.points.every((p) => p.y === m.baselineY)).toBe(true);
    expect(m.summary).toBe('No starts in the last 3 weeks.');
  });

  it('handles no values and a single value', () => {
    const none = buildSparkline([]);
    expect(none.points).toEqual([]);
    expect(none.line).toBe('');
    expect(none.area).toBe('');
    expect(none.last).toBeNull();
    expect(none.summary).toBe('No items to chart.');
    const one = buildSparkline([3]);
    expect(one.points[0].x).toBe(SPARK_WIDTH / 2);
  });

  it('marks the last point as the current one and the first highest point as the peak', () => {
    const m = buildSparkline([1, 5, 5, 2], [], 'offers');
    expect(m.last?.index).toBe(3);
    expect(m.peak?.index).toBe(1);
  });

  it('describes the line in words, naming the busiest week when labels are given', () => {
    const text = describeSparkline([1, 4, 2], ['w1', 'w2', 'w3'], 'interviews');
    expect(text).toContain('1, 4, 2');
    expect(text).toContain('The latest week, still running, has 2.');
    expect(text).toContain('Busiest week: 4 (week of w2).');
    expect(describeSparkline([1, 4, 2], [], 'interviews')).toContain('Busiest week: 4.');
  });

  describe('goal (Chunk 62c)', () => {
    const goal = { value: 10, label: 'your target 10 a week' };

    it('draws no goal and keeps the old sentence without one', () => {
      const m = buildSparkline([1, 2, 3], [], 'offers');
      expect(m.goal).toBeNull();
      expect(m.goalText).toBe('');
      expect(m.summary).not.toContain('dashed');
    });

    it('holds the goal on the scale, so a target above every week still has its line', () => {
      const without = buildSparkline([1, 2, 3], [], 'offers');
      const m = buildSparkline([1, 2, 3], [], 'offers', goal);
      expect(m.max).toBe(10);
      expect(m.goal?.y1).toBe(SPARK_PAD);
      expect(m.goal?.showLabel).toBe(false);
      expect(m.points[2].y).toBeGreaterThan(without.points[2].y);
    });

    it('puts the goal below the top when the weeks go higher', () => {
      const m = buildSparkline([0, 20], [], 'offers', goal);
      expect(m.max).toBe(20);
      expect(m.goal!.y1).toBeGreaterThan(SPARK_PAD);
      expect(m.goal!.y1).toBeLessThan(m.baselineY);
    });

    it('names the dashed line in words and says how many weeks reached it', () => {
      const m = buildSparkline([0, 10, 12], [], 'offers', goal);
      expect(m.goalText).toBe('Dashed line: your target 10 a week');
      expect(m.summary).toContain('The dashed line marks your target 10 a week; 2 of the 3 weeks reached it.');
    });

    it('still names the goal when every week is zero', () => {
      const m = buildSparkline([0, 0], [], 'offers', goal);
      expect(m.summary).toContain('No offers in the last 2 weeks.');
      expect(m.summary).toContain('0 of the 2 weeks reached it');
    });

    it('ignores a goal of zero (no target)', () => {
      const m = buildSparkline([1, 2], [], 'offers', { value: 0, label: 'target 0' });
      expect(m.goal).toBeNull();
      expect(m.summary).not.toContain('dashed');
    });
  });

  describe('withheld values (Chunk 67a)', () => {
    it('lifts the line at a withheld value and keeps the others where they were', () => {
      const m = buildSparkline([5, 6, null, 7, 8], [], 'rates', null, 'month');
      expect(m.gapCount).toBe(1);
      expect(m.points.map((p) => p.index)).toEqual([0, 1, 3, 4]);
      expect(m.line.match(/M/g)).toHaveLength(2);
      expect(m.last?.index).toBe(4);
    });

    it('draws a point between two gaps as a lone dot, and has no ring when the latest value is withheld', () => {
      const m = buildSparkline([null, 4, null, 5, null], [], 'rates', null, 'month');
      expect(m.lone.map((p) => p.index)).toEqual([1, 3]);
      expect(m.last).toBeNull();
    });

    it('names the unit and the withheld months in the sentence and never picks one as the busiest', () => {
      const text = describeSparkline([null, 3, 9, null], [], 'fall-offs', null, 'month');
      expect(text).toContain('Last 4 months');
      expect(text).toContain('withheld, 3, 9, withheld');
      expect(text).toContain('2 months are withheld');
      expect(text).toContain('Busiest month: 9');
    });
  });
});
