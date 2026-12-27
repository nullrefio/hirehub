import { ClientScorecardFigureConstants as F } from '../../../../api/models/client-scorecard-figure-constants';
import { client, listReport } from '../../../clients/client-scorecard/client-scorecard-fixtures';
import { buildQuadrant, describeQuadrant, leftOutText, quadrantNames } from './client-quadrant-model';

/** A client with chosen effort (submittals per start), GP per start, starts and heads. */
const c = (name: string, id: string | null, x: number | null, y: number | null, starts = 5, heads = 3, extra: Record<string, unknown> = {}) =>
  client(name, id, { [F.SubmittalsPerStart]: { value: x, isSuppressed: x === null && extra['xSuppressed'] === true }, [F.GpPerStart]: { value: y, isSuppressed: y === null && extra['ySuppressed'] === true } }, { startCount: starts, activeHeads: heads });
const list = (clients: ReturnType<typeof c>[], over = {}) => listReport({ clients, ...over });

describe('client quadrant model (Chunk 65b, Decision 12)', () => {
  it('names the quadrants, and swaps Fix the rates for Win more orders in volume mode', () => {
    expect(quadrantNames(false)).toEqual({ topLeft: 'Grow', topRight: 'Fix the process', bottomLeft: 'Fix the rates', bottomRight: 'Rethink' });
    expect(quadrantNames(true).bottomLeft).toBe('Win more orders');
  });

  it('places four clients in the four quadrants around the medians', () => {
    const q = buildQuadrant(list([c('A', 'a', 1, 3000), c('B', 'b', 5, 3000), c('C', 'c', 1, 1000), c('D', 'd', 5, 1000)]), true);
    expect(q.plottedCount).toBe(4);
    expect(q.xMedian).toBe(3);
    expect(q.yMedian).toBe(2000);
    expect(q.rows.map((r) => [r.name, r.quadrant])).toEqual([['A', 'Grow'], ['B', 'Fix the process'], ['C', 'Fix the rates'], ['D', 'Rethink']]);
    expect(q.rows[0].effort).toBe('1 per start');
    expect(q.rows[0].reward).toBe('$3,000');
  });

  it('puts the middle of three clients on both dividers, high on both axes (value equal to the median is high)', () => {
    const q = buildQuadrant(list([c('A', 'a', 1, 1000), c('B', 'b', 3, 2000), c('C', 'c', 5, 3000)]), true);
    expect(q.xMedian).toBe(3);
    expect(q.rows.find((r) => r.name === 'B')?.quadrant).toBe('Fix the process');
    expect(q.rows.find((r) => r.name === 'A')?.quadrant).toBe('Fix the rates');
    expect(q.rows.find((r) => r.name === 'C')?.quadrant).toBe('Fix the process');
    expect(describeQuadrant(q)).toContain('at or above the median');
  });

  it('sizes bubbles by active heads and links each to the client page', () => {
    const q = buildQuadrant(list([c('A', 'a', 1, 1000, 5, 1), c('B', 'b', 2, 2000, 5, 9)]), true);
    const [a, b] = q.layout.bubbles;
    expect(b.r).toBeGreaterThan(a.r);
    expect(q.layout.bubbles.map((x) => x.href)).toEqual(['/clients/a', '/clients/b']);
    expect(q.layout.bubbles[0].readout).toContain('1 person working now');
  });

  it('in volume mode (no ViewRates) plots starts and uses the volume names', () => {
    const q = buildQuadrant(list([c('A', 'a', 1, null, 2), c('B', 'b', 5, null, 8)]), false);
    expect(q.volume).toBe(true);
    expect(q.plottedCount).toBe(2);
    expect(q.yMedian).toBe(5);
    expect(q.rows.map((r) => r.reward)).toEqual(['2 starts', '8 starts']);
    expect(q.rows[0].quadrant).toBe('Win more orders');
    expect(q.rows[1].quadrant).toBe('Fix the process');
    expect(q.yTitle).toContain('Starts');
    expect(describeQuadrant(q)).toContain('starts');
  });

  it('is volume mode too when the server says the viewer cannot see rates', () => {
    expect(buildQuadrant(list([c('A', 'a', 1, 1000)], { canViewRates: false }), true).volume).toBe(true);
  });

  it('lists clients left out in words with the reason: no starts, withheld x, withheld y, missing, and the No client row', () => {
    const q = buildQuadrant(
      list([
        c('Plotted', 'p', 2, 2000),
        c('Idle', 'i', null, null, 0),
        c('Thin x', 'x', null, 1000, 3, 3, { xSuppressed: true }),
        c('Thin y', 'y', 2, null, 3, 3, { ySuppressed: true }),
        c('Blank', 'b', null, null, 2),
        c('No client', null, 3, 1000),
      ]),
      true,
    );
    expect(q.plottedCount).toBe(1);
    expect(q.clientCount).toBe(5);
    const text = Object.fromEntries(q.leftOut.map((l) => [l.name, leftOutText(l)]));
    expect(text['Idle']).toBe('Idle: no starts in this range.');
    expect(text['Thin x']).toContain('submittals per start is withheld (built on fewer than 5 cases)');
    expect(text['Thin y']).toContain('GP per start is withheld');
    expect(text['Blank']).toContain('no submittals per start figure and no GP per start figure');
    expect(q.leftOut.find((l) => l.isUnassigned)?.name).toBe('No client');
    expect(describeQuadrant(q)).toContain('plots 1 of 5 clients');
  });

  it('says so when no client can be plotted, with an empty layout', () => {
    const q = buildQuadrant(list([c('Idle', 'i', null, null, 0)]), true);
    expect(q.layout.isEmpty).toBe(true);
    expect(q.xMedian).toBeNull();
    expect(describeQuadrant(q)).toContain('None of the 1 client can be plotted');
    expect(describeQuadrant(buildQuadrant(list([]), true))).toContain('No clients had work');
  });
});
