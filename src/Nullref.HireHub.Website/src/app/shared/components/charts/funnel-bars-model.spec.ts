import {
  FUNNEL_MARGIN,
  FUNNEL_WIDTH,
  FunnelRowInput,
  FunnelStep,
  MIN_BAR_WIDTH,
  ROW_GAP,
  STEP_BAR_GAP,
  STEP_BAR_HEIGHT,
  groupHeight,
  layoutFunnelBars,
} from './funnel-bars-model';

const steps: FunnelStep[] = [
  { key: 'a', label: 'Submittals', slot: 1, pattern: 'solid' },
  { key: 'b', label: 'Interviews', slot: 2, pattern: 'stripes' },
  { key: 'c', label: 'Offers', slot: 4, pattern: 'dots' },
  { key: 'd', label: 'Starts', slot: 3, pattern: 'cross' },
];
const row = (key: string, counts: number[] | null, over: Partial<FunnelRowInput> = {}): FunnelRowInput => ({
  key,
  label: key,
  counts,
  endText: '40% to interview',
  ariaLabel: `Row ${key}`,
  ...over,
});

const plotWidth = FUNNEL_WIDTH - FUNNEL_MARGIN.left - FUNNEL_MARGIN.right;

describe('layoutFunnelBars', () => {
  it('is empty without rows', () => {
    const layout = layoutFunnelBars(steps, []);
    expect(layout.isEmpty).toBe(true);
    expect(layout.rows).toEqual([]);
  });

  it('scales every bar of every row on one axis: the largest count fills the plot', () => {
    // 10 -> axis 0..10, so 10 spans the plot and the others are in proportion.
    const layout = layoutFunnelBars(steps, [row('ann', [10, 4, 2, 1]), row('ben', [5, 5, 0, 0])]);

    expect(layout.rows[0].bars.map((b) => Math.round(b.width))).toEqual([plotWidth, Math.round(plotWidth * 0.4), Math.round(plotWidth * 0.2), Math.round(plotWidth * 0.1)]);
    expect(layout.rows[1].bars.map((b) => Math.round(b.width))).toEqual([Math.round(plotWidth * 0.5), Math.round(plotWidth * 0.5), 0, 0]);
    expect(layout.ticks[0]).toEqual({ v: 0, x: FUNNEL_MARGIN.left });
    expect(layout.ticks[layout.ticks.length - 1].v).toBe(10);
  });

  it('stacks a row\'s bars top to bottom in step order, all starting at the same x, and prints each count after its bar', () => {
    const [first] = layoutFunnelBars(steps, [row('ann', [10, 4, 2, 1])]).rows;

    expect(first.bars.map((b) => b.stepIndex)).toEqual([0, 1, 2, 3]);
    expect(new Set(first.bars.map((b) => b.x)).size).toBe(1);
    expect(first.bars.map((b) => b.y)).toEqual([0, 1, 2, 3].map((i) => first.y + i * (STEP_BAR_HEIGHT + STEP_BAR_GAP)));
    expect(first.bars.map((b) => b.value)).toEqual([10, 4, 2, 1]);
    for (const bar of first.bars) {
      expect(bar.labelX).toBeCloseTo(bar.x + bar.width + 5, 5);
    }
  });

  it('draws a count of zero as no bar (its 0 is still printed) and a count of one at least a few units wide', () => {
    const layout = layoutFunnelBars(steps, [row('ann', [1000, 1, 0, 0])]);

    const bars = layout.rows[0].bars;
    expect(bars[1].width).toBe(MIN_BAR_WIDTH);
    expect(bars[2].width).toBe(0);
    expect(bars[2].value).toBe(0);
    expect(bars[2].labelX).toBe(layout.plotLeft + 5);
  });

  it('draws a withheld row as its note only, and a withheld row does not stretch the axis', () => {
    const layout = layoutFunnelBars(steps, [row('ann', [10, 4, 2, 1]), row('ben', null, { note: '4 submittals: too few to compare', endText: 'withheld' })]);

    const ben = layout.rows[1];
    expect(ben.bars).toEqual([]);
    expect(ben.note).toBe('4 submittals: too few to compare');
    expect(ben.endText).toBe('withheld');
    expect(layout.ticks[layout.ticks.length - 1].v).toBe(10);
  });

  it('ignores a note on a row that has counts', () => {
    expect(layoutFunnelBars(steps, [row('ann', [10, 4, 2, 1], { note: 'ignored' })]).rows[0].note).toBeNull();
  });

  it('spaces the rows evenly and sizes the chart to fit them', () => {
    const layout = layoutFunnelBars(steps, [row('a', [1, 1, 1, 1]), row('b', [1, 1, 1, 1]), row('c', [1, 1, 1, 1])]);
    const g = groupHeight(steps.length);

    expect(g).toBe(4 * STEP_BAR_HEIGHT + 3 * STEP_BAR_GAP);
    expect(layout.rows.map((r) => r.y)).toEqual([0, 1, 2].map((i) => FUNNEL_MARGIN.top + i * (g + ROW_GAP)));
    expect(layout.rows.map((r) => r.index)).toEqual([0, 1, 2]);
    expect(layout.rows[0].centerY).toBe(layout.rows[0].y + g / 2);
    expect(layout.height).toBe(FUNNEL_MARGIN.top + 3 * g + 2 * ROW_GAP + FUNNEL_MARGIN.bottom);
    expect(layout.width).toBe(FUNNEL_WIDTH);
  });

  it('still gives an all-zero chart a usable axis', () => {
    const layout = layoutFunnelBars(steps, [row('ann', [0, 0, 0, 0])]);

    expect(layout.isEmpty).toBe(false);
    expect(layout.ticks.length).toBeGreaterThan(1);
    expect(layout.rows[0].bars.every((b) => b.width === 0)).toBe(true);
  });

  it('carries the label and aria-label of each row through unchanged', () => {
    const layout = layoutFunnelBars(steps, [row('ann', [1, 1, 1, 1], { label: 'Ann Recruiter', ariaLabel: 'Ann Recruiter: 1 submittals.' })]);

    expect(layout.rows[0].label).toBe('Ann Recruiter');
    expect(layout.rows[0].ariaLabel).toBe('Ann Recruiter: 1 submittals.');
  });

  describe('goals (Chunk 62c)', () => {
    const goals = (a: number | null, b: number | null = null) => [a === null ? null : { value: a, label: `target ${a}` }, b === null ? null : { value: b, label: `target ${b}` }, null, null];

    it('draws no tick and prints the plain count when no step has a target', () => {
      const layout = layoutFunnelBars(steps, [row('ann', [10, 4, 2, 1])]);
      expect(layout.hasGoals).toBe(false);
      expect(layout.rows[0].bars.every((b) => b.goal === null)).toBe(true);
      expect(layout.rows[0].bars.map((b) => b.labelText)).toEqual(['10', '4', '2', '1']);
    });

    it('draws a vertical tick at the target on its own step and prints the target in words with the count', () => {
      const layout = layoutFunnelBars(steps, [row('ann', [10, 4, 2, 1], { goals: goals(8, 6) })]);
      const [submittals, interviews, offers] = layout.rows[0].bars;
      expect(layout.hasGoals).toBe(true);
      expect(submittals.goal).toMatchObject({ orientation: 'vertical', showLabel: false });
      expect(submittals.goal!.x1).toBeLessThan(layout.plotRight);
      expect(submittals.goal!.y1).toBeLessThan(submittals.y);
      expect(submittals.goal!.y2).toBeGreaterThan(submittals.y + submittals.height);
      expect(interviews.goal!.x1).toBeGreaterThan(interviews.x + interviews.width); // target 6 is beyond the bar of 4
      expect(offers.goal).toBeNull();
      expect(submittals.labelText).toBe('10, target 8');
      expect(interviews.labelText).toBe('4, target 6');
      expect(offers.labelText).toBe('2');
    });

    it('prints the words after the farther of the bar and the tick, so the count never sits on the tick', () => {
      const [first] = layoutFunnelBars(steps, [row('ann', [10, 4, 2, 1], { goals: goals(8, 6) })]).rows[0].bars;
      expect(first.labelX).toBe(first.x + first.width + 5); // bar (10) is longer than its tick (8)
      const [, second] = layoutFunnelBars(steps, [row('ann', [10, 4, 2, 1], { goals: goals(8, 6) })]).rows[0].bars;
      expect(second.labelX).toBe(second.goal!.x1 + 5); // tick (6) is beyond the bar (4)
    });

    it('widens the scale to hold a target above every bar, with room for the words', () => {
      const without = layoutFunnelBars(steps, [row('ann', [10, 4, 2, 1])]);
      const layout = layoutFunnelBars(steps, [row('ann', [10, 4, 2, 1], { goals: goals(40) })]);
      expect(layout.ticks[layout.ticks.length - 1].v).toBeGreaterThanOrEqual(40);
      expect(layout.rows[0].bars[0].width).toBeLessThan(without.rows[0].bars[0].width);
      expect(layout.rows[0].bars[0].goal!.x1).toBeLessThanOrEqual(layout.plotRight);
    });

    it('draws a tick on a step with a target of a step that has no count yet (zero bar)', () => {
      const bar = layoutFunnelBars(steps, [row('ann', [10, 0, 0, 0], { goals: goals(null, 3) })]).rows[0].bars[1];
      expect(bar.width).toBe(0);
      expect(bar.goal).not.toBeNull();
      expect(bar.labelText).toBe('0, target 3');
    });

    it('draws no ticks for a withheld row', () => {
      const layout = layoutFunnelBars(steps, [row('cy', null, { note: 'too few', goals: goals(8) })]);
      expect(layout.rows[0].bars).toEqual([]);
      expect(layout.hasGoals).toBe(false);
    });
  });
});
