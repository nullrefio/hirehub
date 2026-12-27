import { QuadrantNames, QuadrantPointInput, buildQuadrantLayout, bubbleRadius, median, quadrantOf, shapePath } from './quadrant-model';

const names: QuadrantNames = { topLeft: 'Grow', topRight: 'Fix the process', bottomLeft: 'Fix the rates', bottomRight: 'Rethink' };
const build = (points: QuadrantPointInput[], xDivider = 3, yDivider = 2000) =>
  buildQuadrantLayout({ points, xDivider, yDivider, names, xTitle: 'Effort', yTitle: 'GP', formatX: (v) => String(v), formatY: (v) => `$${v}`, xDividerLabel: 'Median x', yDividerLabel: 'Median y' });
const pt = (id: string, x: number, y: number, size = 4): QuadrantPointInput => ({ id, label: id.toUpperCase(), x, y, size, href: `/clients/${id}` });

describe('quadrant model (Chunk 65b)', () => {
  it('takes the median of an odd count, averages the middle two of an even count, and is null when empty', () => {
    expect(median([5, 1, 3])).toBe(3);
    expect(median([4, 1, 3, 2])).toBe(2.5);
    expect(median([])).toBeNull();
  });

  it('counts a value equal to a divider as high on that axis', () => {
    expect(quadrantOf(3, 2000, 3, 2000)).toBe('topRight');
    expect(quadrantOf(2.9, 2000, 3, 2000)).toBe('topLeft');
    expect(quadrantOf(3, 1999, 3, 2000)).toBe('bottomRight');
    expect(quadrantOf(1, 1, 3, 2000)).toBe('bottomLeft');
  });

  it('puts the middle of three on both dividers (high effort, high return)', () => {
    const xs = [1, 3, 5];
    const ys = [1000, 2000, 3000];
    expect(quadrantOf(3, 2000, median(xs)!, median(ys)!)).toBe('topRight');
  });

  it('returns an empty layout for no points', () => {
    expect(build([]).isEmpty).toBe(true);
  });

  it('orders bubbles by x (ties by higher y, then label) and names each by its quadrant with a shape', () => {
    const l = build([pt('c', 5, 1000), pt('a', 1, 3000), pt('b', 1, 4000), pt('d', 4, 3000)]);
    expect(l.bubbles.map((b) => b.id)).toEqual(['b', 'a', 'd', 'c']);
    expect(l.bubbles.map((b) => b.quadrantName)).toEqual(['Grow', 'Grow', 'Fix the process', 'Rethink']);
    expect(new Set(l.bubbles.map((b) => b.shape)).size).toBe(3);
    expect(l.bubbles[0].readout).toContain('B: Grow');
    expect(l.bubbles[0].readout).toContain('Press Enter to open');
    expect(l.corners.find((c) => c.key === 'topLeft')?.count).toBe(2);
  });

  it('scales from zero so a bigger value is further right and higher up, with the dividers inside the plot', () => {
    const l = build([pt('a', 1, 1000), pt('b', 5, 3000)]);
    expect(l.bubbles[1].cx).toBeGreaterThan(l.bubbles[0].cx);
    expect(l.bubbles[1].cy).toBeLessThan(l.bubbles[0].cy);
    expect(l.xDividerX).toBeGreaterThan(l.plotLeft);
    expect(l.xDividerX).toBeLessThan(l.plotRight);
    expect(l.yDividerY).toBeGreaterThan(l.plotTop);
    expect(l.yDividerY).toBeLessThan(l.plotBottom);
    expect(l.xTicks[0].text).toBe('0');
    expect(l.yTicks[0].text).toBe('$0');
  });

  it('makes bubble area proportional to size with a minimum radius', () => {
    expect(bubbleRadius(4, 16)).toBeCloseTo(bubbleRadius(16, 16) / 2, 5);
    expect(bubbleRadius(0, 16)).toBe(4);
    expect(bubbleRadius(1, 0)).toBe(4);
  });

  it('draws four distinct closed shapes', () => {
    const paths = (['circle', 'square', 'diamond', 'triangle'] as const).map((s) => shapePath(s, 10, 10, 5));
    expect(new Set(paths).size).toBe(4);
    paths.forEach((p) => expect(p.endsWith('Z')).toBe(true));
  });
});
