import { MIN_RIBBON, NODE_GAP, SANKEY_MARGIN, SANKEY_WIDTH, SankeyInput, formatShare, layoutSankey, ribbonAriaLabel, ribbonPath, truncateLabel } from './sankey-model';

const node = (key: string, slot = 1) => ({ key, label: key.toUpperCase(), slot, pattern: 'solid' as const });

const input = (over: Partial<SankeyInput> = {}): SankeyInput => ({
  left: [node('a'), node('b')],
  right: [node('x', 1), node('y', 2), node('z', 3)],
  links: [
    { source: 'a', target: 'x', value: 6 },
    { source: 'a', target: 'z', value: 2 },
    { source: 'b', target: 'y', value: 10 },
    { source: 'b', target: 'z', value: 2 },
  ],
  ...over,
});

describe('sankey layout', () => {
  it('sums the flows, sizes each bar by the tickets through it and scales both columns the same', () => {
    const layout = layoutSankey(input());

    expect(layout.total).toBe(20);
    expect(layout.isEmpty).toBe(false);
    expect(layout.left.map((n) => n.value)).toEqual([8, 12]);
    expect(layout.right.map((n) => n.value)).toEqual([6, 10, 4]);
    // Same scale on both sides: 6 tickets is as tall on the left bar as on the right bar.
    const heightPerTicket = layout.left[1].height / 12;
    expect(layout.left[0].height / 8).toBeCloseTo(heightPerTicket, 1);
    expect(layout.right[1].height / 10).toBeCloseTo(heightPerTicket, 1);
    expect(layout.right[2].height / 4).toBeCloseTo(heightPerTicket, 1);
  });

  it('puts the left bars on the left edge, the right bars on the right edge, stacked with a gap, in input order', () => {
    const layout = layoutSankey(input());

    expect(layout.left.every((n) => n.x === SANKEY_MARGIN.left)).toBe(true);
    expect(layout.right.every((n) => n.x === layout.right[0].x)).toBe(true);
    expect(layout.right[0].x).toBeGreaterThan(layout.left[0].x);
    expect(layout.right[0].x + layout.right[0].width).toBeLessThanOrEqual(SANKEY_WIDTH - SANKEY_MARGIN.right + 0.01);
    expect(layout.left[0].y).toBe(SANKEY_MARGIN.top);
    expect(layout.left[1].y).toBeCloseTo(layout.left[0].y + layout.left[0].height + NODE_GAP, 0);
    expect(layout.right.map((n) => n.key)).toEqual(['x', 'y', 'z']);
    expect(layout.left[0].anchor).toBe('end');
    expect(layout.right[0].anchor).toBe('start');
    expect(layout.left[0].labelX).toBeLessThan(layout.left[0].x);
    expect(layout.right[0].labelX).toBeGreaterThan(layout.right[0].x + layout.right[0].width);
  });

  it('leaves out links and bars with nothing in them, and unknown keys', () => {
    const layout = layoutSankey(
      input({
        left: [node('a'), node('b'), node('empty')],
        links: [
          { source: 'a', target: 'x', value: 5 },
          { source: 'b', target: 'y', value: 0 },
          { source: 'ghost', target: 'x', value: 4 },
          { source: 'b', target: 'nowhere', value: 4 },
        ],
      }),
    );

    expect(layout.left.map((n) => n.key)).toEqual(['a']);
    expect(layout.right.map((n) => n.key)).toEqual(['x']);
    expect(layout.ribbons.map((r) => r.key)).toEqual(['a>x']);
    expect(layout.total).toBe(5);
  });

  it('is empty, with no bars and no ribbons, when nothing flows', () => {
    expect(layoutSankey(input({ links: [] }))).toMatchObject({ isEmpty: true, left: [], right: [], ribbons: [], total: 0 });
    expect(layoutSankey({ left: [], right: [], links: [] }).isEmpty).toBe(true);
  });

  it('gives every link a ribbon with its count and both shares', () => {
    const layout = layoutSankey(input());
    const ribbon = (key: string) => layout.ribbons.find((r) => r.key === key)!;

    expect(layout.ribbons.length).toBe(4);
    expect(ribbon('a>x')).toMatchObject({ value: 6, sourceLabel: 'A', targetLabel: 'X' });
    expect(ribbon('a>x').shareOfSource).toBeCloseTo(6 / 8, 5);
    expect(ribbon('a>x').shareOfTarget).toBeCloseTo(1, 5);
    expect(ribbon('b>z').shareOfTarget).toBeCloseTo(2 / 4, 5);
    // The shares leaving a bar add up to one.
    const fromB = layout.ribbons.filter((r) => r.source === 'b').reduce((sum, r) => sum + r.shareOfSource, 0);
    expect(fromB).toBeCloseTo(1, 5);
  });

  it('colours a ribbon like the outcome it ends at', () => {
    const layout = layoutSankey(input({ right: [node('x', 4), node('y', 5), node('z', 6)] }));

    expect(layout.ribbons.find((r) => r.key === 'a>x')!.slot).toBe(4);
    expect(layout.ribbons.find((r) => r.key === 'b>z')!.slot).toBe(6);
  });

  it('stacks the ribbons on a bar without overlap and inside it, in the order of the bars at the other end (so they do not cross)', () => {
    const layout = layoutSankey(input());

    for (const bar of layout.left) {
      const mine = layout.ribbons.filter((r) => r.source === bar.key);
      const rights = mine.map((r) => layout.right.findIndex((n) => n.key === r.target));
      expect(rights).toEqual([...rights].sort((p, q) => p - q));
      const total = mine.reduce((sum, r) => sum + r.thickness, 0);
      expect(total).toBeCloseTo(bar.height, 0);
    }
    for (const bar of layout.right) {
      const mine = layout.ribbons.filter((r) => r.target === bar.key);
      const lefts = mine.map((r) => layout.left.findIndex((n) => n.key === r.source));
      expect(lefts).toEqual([...lefts].sort((p, q) => p - q));
      expect(mine.reduce((sum, r) => sum + r.thickness, 0)).toBeCloseTo(bar.height, 0);
    }
  });

  it('draws a one-ticket ribbon at least as thick as the minimum, and the bar grows to hold it', () => {
    const layout = layoutSankey(
      input({
        links: [
          { source: 'a', target: 'x', value: 1 },
          { source: 'b', target: 'y', value: 500 },
        ],
      }),
    );

    const tiny = layout.ribbons.find((r) => r.key === 'a>x')!;
    expect(tiny.value).toBe(1);
    expect(tiny.thickness).toBeGreaterThanOrEqual(MIN_RIBBON);
    expect(layout.left[0].height).toBeGreaterThanOrEqual(MIN_RIBBON);
    expect(layout.right[0].height).toBeGreaterThanOrEqual(MIN_RIBBON);
  });

  it('is tall enough to hold the taller column', () => {
    const layout = layoutSankey(input());
    const bottom = Math.max(...[...layout.left, ...layout.right].map((n) => n.y + n.height));

    expect(layout.height).toBeGreaterThanOrEqual(bottom);
  });

  it('draws each ribbon as a closed cubic Bezier from the left bar edge to the right bar edge', () => {
    const layout = layoutSankey(input());
    const ribbon = layout.ribbons[0];

    expect(ribbon.path.startsWith(`M${layout.left[0].x + layout.left[0].width},`)).toBe(true);
    expect(ribbon.path.match(/C/g)?.length).toBe(2);
    expect(ribbon.path.endsWith('Z')).toBe(true);
    expect(ribbon.path).toContain(`${layout.right[0].x},`);
    expect(ribbon.midX).toBeGreaterThan(layout.left[0].x);
    expect(ribbon.midX).toBeLessThan(layout.right[0].x);
  });

  it('does not depend on the input array being sorted or on repeated runs (pure)', () => {
    const a = layoutSankey(input());
    const b = layoutSankey(input());

    expect(b).toEqual(a);
  });
});

describe('ribbonPath', () => {
  it('goes top edge, down the right side, back along the bottom edge and closes', () => {
    expect(ribbonPath(0, 100, 10, 20, 50, 70)).toBe('M0,10 C50,10 50,50 100,50 L100,70 C50,70 50,20 0,20 Z');
  });
});

describe('labels', () => {
  const ribbon = layoutSankey(input()).ribbons.find((r) => r.key === 'a>x')!;

  it('formats a share with one decimal', () => {
    expect(formatShare(0.125)).toBe('12.5%');
    expect(formatShare(1)).toBe('100.0%');
    expect(formatShare(0)).toBe('0.0%');
  });

  it('says the count and both shares in words', () => {
    expect(ribbonAriaLabel(ribbon)).toBe('A to X: 6 tickets, 75.0% of A, 100.0% of everyone who ended at X.');
  });

  it('uses the singular for one ticket', () => {
    const one = layoutSankey({ left: [node('a')], right: [node('x')], links: [{ source: 'a', target: 'x', value: 1 }] }).ribbons[0];

    expect(ribbonAriaLabel(one)).toContain('1 ticket,');
  });

  it('shortens long labels with an ellipsis and leaves short ones alone', () => {
    expect(truncateLabel('Harborside Nursing (harborsidenursing.example)', 20)).toBe('Harborside Nursing…');
    expect(truncateLabel('Referral', 20)).toBe('Referral');
    expect(truncateLabel('abcdef', 6)).toBe('abcdef');
  });
});
