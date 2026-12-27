import { AGE_MARGIN, FLOW_MARGIN, FLOW_WIDTH, FlowPointInput, gapAreas, layoutOpenAge, layoutOpeningsFlow, nearestWeekIndex, spreadLabels, weekReadout, weekTickIndexes, xForIndex } from './openings-flow-chart-model';

const week = (label: string, opened: number, filled: number, backlog: number, partial = false): FlowPointInput => ({ label, opened, filled, backlog, partial });

const weeks = (): FlowPointInput[] => [
  week('2026-03-02', 3, 1, 10),
  week('2026-03-09', 4, 2, 12),
  week('2026-03-16', 2, 5, 9),
  week('2026-03-23', 3, 3, 9),
];

describe('layoutOpeningsFlow', () => {
  it('is empty with no weeks', () => {
    const layout = layoutOpeningsFlow([]);

    expect(layout.isEmpty).toBe(true);
    expect(layout.points).toEqual([]);
    expect(layout.labels).toEqual([]);
    expect(layout.openedPath).toBe('');
    expect(layout.gaps).toEqual([]);
  });

  it('puts the first week on the left edge and the last on the right edge of the plot', () => {
    const layout = layoutOpeningsFlow(weeks());

    expect(layout.points[0].x).toBe(FLOW_MARGIN.left);
    expect(layout.points[3].x).toBe(layout.plotRight);
    expect(layout.points[1].x).toBeCloseTo(xForIndex(1, 4), 5);
  });

  it('uses one left axis for opened and filled and a separate right axis for the backlog', () => {
    const layout = layoutOpeningsFlow(weeks());

    // Left axis tops out above 5 (the largest weekly count); right axis above 12 (the largest backlog).
    expect(layout.leftTicks[layout.leftTicks.length - 1].value).toBeGreaterThanOrEqual(5);
    expect(layout.rightTicks[layout.rightTicks.length - 1].value).toBeGreaterThanOrEqual(12);
    expect(layout.leftTicks[0].value).toBe(0);
    expect(layout.rightTicks[0].value).toBe(0);
    // Whole-number ticks only: these are counts of openings.
    for (const t of [...layout.leftTicks, ...layout.rightTicks]) expect(Number.isInteger(t.value)).toBe(true);
    // The top tick of each axis sits at the top of the plot, zero at the bottom.
    expect(layout.leftTicks[0].y).toBeCloseTo(layout.plotBottom, 5);
    expect(layout.leftTicks[layout.leftTicks.length - 1].y).toBeCloseTo(layout.plotTop, 5);
    expect(layout.rightTicks[layout.rightTicks.length - 1].y).toBeCloseTo(layout.plotTop, 5);
  });

  it('draws a higher value higher on the chart', () => {
    const [a, b] = layoutOpeningsFlow(weeks()).points;

    expect(b.yOpened).toBeLessThan(a.yOpened); // 4 > 3
    expect(a.yOpened).toBeLessThan(a.yFilled); // 3 > 1 (smaller y is higher)
  });

  it('gives each series its own path', () => {
    const layout = layoutOpeningsFlow(weeks());

    for (const path of [layout.openedPath, layout.filledPath, layout.backlogPath]) {
      expect(path.startsWith('M')).toBe(true);
      expect(path.split('L').length).toBe(4);
    }
    expect(layout.openedPath).not.toBe(layout.filledPath);
  });

  it('draws a single week as a short flat stroke, not nothing', () => {
    const layout = layoutOpeningsFlow([week('2026-03-02', 2, 1, 5)]);

    expect(layout.isEmpty).toBe(false);
    expect(layout.openedPath).toContain('L');
    expect(layout.points[0].x).toBeCloseTo(FLOW_MARGIN.left + (FLOW_WIDTH - FLOW_MARGIN.left - FLOW_MARGIN.right) / 2, 5);
    expect(layout.gaps).toEqual([]);
    expect(layout.xTicks.length).toBe(1);
  });

  it('labels each series at its last value, in words, without overlapping', () => {
    const layout = layoutOpeningsFlow([week('2026-03-02', 3, 3, 3), week('2026-03-09', 3, 3, 3)]);

    expect(layout.labels.map((l) => l.text)).toEqual(['Opened 3', 'Filled 3', 'Open backlog 3']);
    const ys = layout.labels.map((l) => l.y).sort((a, b) => a - b);
    expect(ys[1] - ys[0]).toBeGreaterThanOrEqual(15 - 0.001);
    expect(ys[2] - ys[1]).toBeGreaterThanOrEqual(15 - 0.001);
  });

  it('puts about six dates on the x axis, first and last included, in the short form', () => {
    const many = Array.from({ length: 26 }, (_, i) => week(`2026-03-${String(2 + (i % 20)).padStart(2, '0')}`, 1, 1, 1));
    const layout = layoutOpeningsFlow(many);

    expect(layout.xTicks.length).toBe(6);
    expect(layout.xTicks[0].index).toBe(0);
    expect(layout.xTicks[5].index).toBe(25);
    expect(layout.xTicks[0].text).toMatch(/2/);
  });

  it('marks every point for up to 27 weeks and fewer markers for a long range', () => {
    expect(layoutOpeningsFlow(Array.from({ length: 26 }, () => week('2026-03-02', 1, 1, 1))).markerEvery).toBe(1);
    expect(layoutOpeningsFlow(Array.from({ length: 52 }, () => week('2026-03-02', 1, 1, 1))).markerEvery).toBe(4);
  });

  it('copes with all zeros (an axis from 0 to 1, no division by zero)', () => {
    const layout = layoutOpeningsFlow([week('2026-03-02', 0, 0, 0), week('2026-03-09', 0, 0, 0)]);

    expect(layout.leftTicks[layout.leftTicks.length - 1].value).toBe(1);
    for (const p of layout.points) expect(Number.isFinite(p.yOpened + p.yFilled + p.yBacklog)).toBe(true);
    expect(layout.gaps).toEqual([]);
  });
});

describe('gapAreas', () => {
  const pts = (input: FlowPointInput[]) => layoutOpeningsFlow(input).points;

  it('shades "growing" where more opened than were filled', () => {
    const gaps = gapAreas(pts([week('2026-03-02', 4, 1, 3), week('2026-03-09', 5, 2, 6)]));

    expect(gaps.map((g) => g.kind)).toEqual(['growing']);
    expect(gaps[0].path.startsWith('M')).toBe(true);
    expect(gaps[0].path.endsWith('Z')).toBe(true);
  });

  it('shades "shrinking" where more were filled', () => {
    expect(gapAreas(pts([week('2026-03-02', 1, 4, 3), week('2026-03-09', 2, 5, 1)])).map((g) => g.kind)).toEqual(['shrinking']);
  });

  it('splits at a crossing into one piece of each kind', () => {
    const gaps = gapAreas(pts([week('2026-03-02', 4, 1, 3), week('2026-03-09', 1, 4, 0)]));

    expect(gaps.map((g) => g.kind).sort()).toEqual(['growing', 'shrinking']);
    // Each side is a triangle: three corners.
    for (const g of gaps) expect(g.path.split('L').length).toBe(3);
  });

  it('shades nothing where the lines are equal, and touches the lines where they meet', () => {
    expect(gapAreas(pts([week('2026-03-02', 2, 2, 0), week('2026-03-09', 3, 3, 0)]))).toEqual([]);
    // Equal at one end, apart at the other: a single triangle-like piece.
    const gaps = gapAreas(pts([week('2026-03-02', 2, 2, 0), week('2026-03-09', 5, 2, 3)]));
    expect(gaps.map((g) => g.kind)).toEqual(['growing']);
  });

  it('is empty for fewer than two weeks', () => {
    expect(gapAreas([])).toEqual([]);
    expect(gapAreas(pts([week('2026-03-02', 4, 1, 3)]))).toEqual([]);
  });
});

describe('spreadLabels', () => {
  it('leaves labels that already have room', () => {
    expect(spreadLabels([20, 60, 100], 15, 0, 200)).toEqual([20, 60, 100]);
  });

  it('pushes crowded labels apart, keeping their order and returning them in the input order', () => {
    const out = spreadLabels([100, 100, 100], 15, 0, 200);

    expect(out).toEqual([100, 115, 130]);
    const mixed = spreadLabels([110, 100, 105], 15, 0, 200);
    expect(mixed[1]).toBeLessThan(mixed[2]);
    expect(mixed[2]).toBeLessThan(mixed[0]);
    expect(mixed[0] - mixed[2]).toBeGreaterThanOrEqual(15);
  });

  it('pulls a stack that would run off the bottom back up', () => {
    const out = spreadLabels([195, 196, 197], 15, 0, 200);

    expect(Math.max(...out)).toBeLessThanOrEqual(200);
    const sorted = [...out].sort((a, b) => a - b);
    expect(sorted[1] - sorted[0]).toBeGreaterThanOrEqual(15);
    expect(sorted[2] - sorted[1]).toBeGreaterThanOrEqual(15);
  });
});

describe('helpers', () => {
  it('weekTickIndexes spreads ticks and always includes the ends', () => {
    expect(weekTickIndexes(0)).toEqual([]);
    expect(weekTickIndexes(1)).toEqual([0]);
    expect(weekTickIndexes(2)).toEqual([0, 1]);
    expect(weekTickIndexes(26)).toEqual([0, 5, 10, 15, 20, 25]);
  });

  it('nearestWeekIndex maps an x position to a week and clamps outside the plot', () => {
    expect(nearestWeekIndex(FLOW_MARGIN.left, 26)).toBe(0);
    expect(nearestWeekIndex(FLOW_WIDTH - FLOW_MARGIN.right, 26)).toBe(25);
    expect(nearestWeekIndex(-50, 26)).toBe(0);
    expect(nearestWeekIndex(5000, 26)).toBe(25);
    expect(nearestWeekIndex(300, 1)).toBe(0);
  });

  it('weekReadout says every number in words, and warns for a week that is not over', () => {
    const text = weekReadout(week('2026-03-02', 3, 1, 10));
    expect(text).toContain('3 opened');
    expect(text).toContain('1 filled');
    expect(text).toContain('10 open at the end of the week');
    expect(text).not.toContain('not over');
    expect(weekReadout(week('2026-03-02', 3, 1, 10, true))).toContain('not over yet');
  });
});

describe('layoutOpenAge', () => {
  const aged = (label: string, meanAge: number | null): FlowPointInput => ({ label, opened: 1, filled: 0, backlog: 1, partial: false, meanAge });

  it('has no data when no week has a mean age', () => {
    const layout = layoutOpenAge([aged('2026-03-02', null), aged('2026-03-09', null)]);

    expect(layout.hasData).toBe(false);
    expect(layout.path).toBe('');
    expect(layout.label).toBeNull();
  });

  it('shares the main chart x positions and ends with a labelled value', () => {
    const layout = layoutOpenAge([aged('2026-03-02', 4), aged('2026-03-09', 8), aged('2026-03-16', 6)]);

    expect(layout.hasData).toBe(true);
    expect(layout.points[0].x).toBe(AGE_MARGIN.left);
    expect(layout.points[2].x).toBe(layout.plotRight);
    expect(layout.points[1].y!).toBeLessThan(layout.points[0].y!);
    expect(layout.label?.text).toBe('Mean age 6 days');
    expect(layout.ticks[layout.ticks.length - 1].value).toBeGreaterThanOrEqual(8);
  });

  it('breaks the line where nothing was open instead of dropping to zero', () => {
    const layout = layoutOpenAge([aged('2026-03-02', 4), aged('2026-03-09', null), aged('2026-03-16', 6), aged('2026-03-23', 7)]);

    expect(layout.path.match(/M/g)?.length).toBe(2);
    expect(layout.points[1].y).toBeNull();
  });

  it('draws a lone week as a short tick so it still shows', () => {
    const layout = layoutOpenAge([aged('2026-03-02', null), aged('2026-03-09', 5)]);

    expect(layout.path.startsWith('M')).toBe(true);
    expect(layout.path).toContain('L');
  });
});

describe('weekReadout with the gap and mean age', () => {
  it('says which way the gap went and how old the open openings were', () => {
    expect(weekReadout({ label: '2026-03-02', opened: 5, filled: 2, backlog: 9, partial: false, meanAge: 12.5 })).toContain('(3 more opened than filled)');
    expect(weekReadout({ label: '2026-03-02', opened: 1, filled: 2, backlog: 9, partial: false, meanAge: 12.5 })).toContain('(1 more filled than opened)');
    expect(weekReadout({ label: '2026-03-02', opened: 2, filled: 2, backlog: 9, partial: false, meanAge: 12.5 })).toContain('Open openings averaged 12.5 days old.');
    expect(weekReadout({ label: '2026-03-02', opened: 2, filled: 2, backlog: 0, partial: false, meanAge: null })).not.toContain('averaged');
  });
});
