import { progressView, targetNumber, tileAriaLabel, trendView } from './kpi-tile-model';

describe('kpi-tile-model', () => {
  it('words every trend, with a different arrow shape for each', () => {
    const up = trendView('up', 4, 2);
    const down = trendView('down', 1, 3);
    const level = trendView('level', 2, 2);
    expect(up.text).toBe('Up 2 on last week at this point');
    expect(down.text).toBe('Down 2 on last week at this point');
    expect(level.text).toBe('Level with last week at this point');
    expect(new Set([up.arrow, down.arrow, level.arrow]).size).toBe(3);
    expect([up.word, down.word, level.word]).toEqual(['Up', 'Down', 'Level']);
  });

  it('lets the caller finish the comparison sentence', () => {
    expect(trendView('up', 5, 4, 'last month').text).toBe('Up 1 on last month');
  });

  it('reads a whole tile out in one name', () => {
    expect(tileAriaLabel('Interviews', 4, 'this week', trendView('up', 4, 3), '3 in all of last week')).toBe(
      'Interviews: 4 this week. Up 1 on last week at this point. 3 in all of last week.',
    );
    expect(tileAriaLabel('Expiring credentials', 3, '', null, null)).toBe('Expiring credentials: 3.');
    expect(tileAriaLabel('X', 1, 'now', null, 'Already ends.')).toBe('X: 1 now. Already ends.');
  });

  describe('progressView (Chunk 62b)', () => {
    it('has no progress without a target, so the tile looks as it did', () => {
      expect(progressView(7, null, false)).toBeNull();
      expect(progressView(7, undefined, true)).toBeNull();
      expect(progressView(7, 0, true)).toBeNull();
    });

    it('writes the figures, the percent and whose target it is', () => {
      const team = progressView(7, 10, false)!;
      expect(team.figures).toBe('7 / 10');
      expect(team.percent).toBe(70);
      expect(team.fraction).toBeCloseTo(0.7);
      expect(team.met).toBe(false);
      expect(team.text).toBe('70% of the team weekly target');
      expect(progressView(7, 10, true)!.text).toBe('70% of your weekly target');
    });

    it('says "met" in words at or over the target, and clamps the bar but not the percent', () => {
      const met = progressView(12, 10, true)!;
      expect(met.met).toBe(true);
      expect(met.percent).toBe(120);
      expect(met.fraction).toBe(1);
      expect(met.text).toBe('120% of your weekly target, met');
      expect(progressView(10, 10, true)!.met).toBe(true);
      expect(progressView(0, 10, true)!.fraction).toBe(0);
    });

    it('formats the figures with the given writer (money) and halves of a count', () => {
      expect(progressView(5240, 4500, true, (n) => `$${n.toLocaleString('en-US')}`)!.figures).toBe('$5,240 / $4,500');
      expect(progressView(2, 2.5, false)!.figures).toBe('2 / 2.5');
      expect(targetNumber(2.5)).toBe('2.5');
      expect(targetNumber(10)).toBe('10');
      expect(targetNumber(3.456)).toBe('3.46');
    });

    it('adds the progress to the tile name', () => {
      expect(tileAriaLabel('Submittals', 7, 'this week', trendView('up', 7, 6), null, progressView(7, 10, true))).toBe(
        'Submittals: 7 this week. 7 / 10, 70% of your weekly target. Up 1 on last week at this point.',
      );
    });
  });
});
