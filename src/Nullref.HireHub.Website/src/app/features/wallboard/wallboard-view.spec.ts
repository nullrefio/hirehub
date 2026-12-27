import { DeskMetricConstants } from '../../api/models/desk-metric-constants';
import { QueueKindConstants } from '../../api/models/queue-kind-constants';
import { WallboardModel } from '../../api/models/wallboard-model';
import { PlacementEndingBandConstants as Band } from '../../api/models/placement-ending-band-constants';
import { WallboardPlacementMapModel } from '../../api/models/wallboard-placement-map-model';
import { MAP_LINES, SCREENS, emptyText, eventLine, freshness, leaderViews, mapDots, mapHeadlines, mapLayout, mapLines, mapSpoken, mapUnmappedText, queueViews, screenCaption, stepScreen, totalViews } from './wallboard-view';

function model(over: Partial<WallboardModel> = {}): WallboardModel {
  return {
    generatedAt: '2026-10-09T12:00:00Z',
    today: '2026-10-09',
    weekStartsOn: '2026-10-05',
    showsNames: false,
    submittalsToday: 2,
    totals: [
      { metric: DeskMetricConstants.Starts, thisWeek: 1 },
      { metric: DeskMetricConstants.Submittals, thisWeek: 6 },
    ],
    leaderboard: [],
    starts: [],
    submittals: [],
    queues: [],
    placementMap: { totalHeads: 0, totalOpenOpenings: 0, unmappedFacilityCount: 0, facilities: [] },
    ...over,
  };
}

describe('wallboard-view', () => {
  it('steps through the screens, wrapping both ways', () => {
    expect(SCREENS).toHaveLength(5);
    expect(stepScreen(0, 1)).toBe(1);
    expect(stepScreen(4, 1)).toBe(0);
    expect(stepScreen(0, -1)).toBe(4);
  });

  it('names the screen showing in words', () => {
    expect(screenCaption(0)).toBe('Leaderboard, screen 1 of 5');
    expect(screenCaption(3)).toBe('Work queues, screen 4 of 5');
    expect(screenCaption(4)).toBe('Where our people are working, screen 5 of 5');
  });

  it('gives the four weekly numbers in the desk order, zero when the server sent none', () => {
    const totals = totalViews(model());
    expect(totals.map((t) => [t.label, t.value])).toEqual([
      ['Submittals', 6],
      ['Interviews', 0],
      ['Offers', 0],
      ['Starts', 1],
    ]);
  });

  it('writes each leader out for a screen reader, in the singular and the plural', () => {
    const [one, many] = leaderViews([
      { rank: 1, name: 'Ann Lee', starts: 1, submittals: 1, interviews: 1, offers: 1 },
      { rank: 2, name: 'Bo Kim', starts: 0, submittals: 5, interviews: 2, offers: 0 },
    ]);
    expect(one.spoken).toBe('Ann Lee, rank 1: 1 start, 1 submittal, 1 interview, 1 offer');
    expect(many.spoken).toBe('Bo Kim, rank 2: 0 starts, 5 submittals, 2 interviews, 0 offers');
  });

  it('leaves the candidate out of a line when the server sent no name', () => {
    expect(eventLine({ at: 'x', jobTitle: 'Staff Nurse', recruiterName: 'Ann Lee' })).toBe('Staff Nurse (Ann Lee)');
    expect(eventLine({ at: 'x', candidateName: 'Maria S.', jobTitle: 'Staff Nurse', recruiterName: null })).toBe('Maria S. - Staff Nurse');
  });

  it('labels the queues with the queue page words', () => {
    const [q] = queueViews([{ kind: QueueKindConstants.AwaitingClient, count: 3 }]);
    expect(q.label).toBe('Awaiting client');
    expect(q.count).toBe(3);
  });

  it('has a sentence for an empty screen', () => {
    for (const s of SCREENS) expect(emptyText(s).length).toBeGreaterThan(5);
  });

  it('says how fresh the numbers are, and when a refresh failed', () => {
    const at = '2026-10-09T12:00:00Z';
    const now = Date.parse(at);
    expect(freshness(null, now, false)).toBe('Loading');
    expect(freshness(null, now, true)).toContain('Could not load');
    expect(freshness(at, now + 20_000, false)).toBe('Updated just now');
    expect(freshness(at, now + 120_000, false)).toBe('Updated 2 minutes ago');
    expect(freshness(at, now + 60_000, true)).toBe('Updated 1 minute ago. The last refresh failed; trying again.');
  });

  describe('placement map screen (Chunk 68d)', () => {
    const fac = (name: string, heads: number, band: Band, over: Partial<WallboardPlacementMapModel['facilities'][number]> = {}) => ({
      name, state: 'OR', latitude: 45.5, longitude: -122.6, headsNow: heads, endingBand: band, openOpenings: 0, ...over,
    });
    const map = (): WallboardPlacementMapModel => ({
      totalHeads: 10,
      totalOpenOpenings: 3,
      unmappedFacilityCount: 1,
      facilities: [
        fac('Small', 1, Band.Later),
        fac('Big', 6, Band.Within14Days, { openOpenings: 1 }),
        fac('Mid', 3, Band.Within30Days),
        fac('Orders only', 0, Band.NoneOnAssignment, { openOpenings: 2, state: 'ID' }),
        fac('Mobile Clinic Unit', 2, Band.Later, { state: null, latitude: null, longitude: null }),
      ],
    });

    it('draws a non-actionable dot per mapped facility, shaped by the ending band, with the count printed', () => {
      const dots = mapDots(map());
      expect(dots).toHaveLength(4);
      expect(dots.every((d) => !d.actionable)).toBe(true);
      expect(dots.map((d) => d.shape).sort()).toEqual(['circle', 'ring', 'square', 'triangle']);
      expect(dots.find((d) => d.shape === 'square')?.mark).toBe('6 + 1 open');
      expect(dots.find((d) => d.shape === 'ring')?.mark).toBe('2 open');
    });

    it('lists the biggest facilities first as text lines, at most eight', () => {
      expect(mapLines(map())[0]).toBe('Big, OR: 6 on assignment, an assignment ends within 14 days, 1 open order');
      expect(mapLines(map())).toHaveLength(5);
      const many = { ...map(), facilities: Array.from({ length: 12 }, (_, i) => fac('F' + i, i, Band.Later)) };
      expect(mapLines(many)).toHaveLength(MAP_LINES);
    });

    it('prints the three headline numbers, names the unmapped facilities and reads the screen aloud', () => {
      expect(mapHeadlines(map()).map((h) => [h.value, h.label])).toEqual([[10, 'clinicians on assignment'], [3, 'open orders'], [1, 'facility not on the map']]);
      expect(mapUnmappedText(map())).toBe('1 facility is not on the map: Mobile Clinic Unit');
      expect(mapUnmappedText({ ...map(), unmappedFacilityCount: 0, facilities: [] })).toBe('');
      expect(mapSpoken(map())).toBe('10 clinicians on assignment, 3 open orders, 1 facility is not on the map.');
      expect(mapLayout(map()).tiles.find((t) => t.code === 'OR')?.mark).toBe('10');
    });

    it('has words for an empty map and no money in anything it prints', () => {
      expect(emptyText('map')).toContain('Nobody is on assignment');
      const text = [...mapLines(map()), mapUnmappedText(map()), mapSpoken(map()), ...mapDots(map()).map((d) => d.ariaLabel + d.mark), mapLayout(map()).summary].join(' ');
      expect(text).not.toMatch(/\$|\bGP\b|gross profit|rate/i);
    });
  });
});
