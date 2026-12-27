import { PlacementEndingBandConstants as Band } from '../../../../api/models/placement-ending-band-constants';
import { placementFlows, placementMapReport } from '../owner-fixtures';
import {
  PLACEMENT_LEGEND,
  bandShape,
  bandText,
  buildPlacementRows,
  byHeads,
  describePlacementMap,
  dotMark,
  facilityText,
  flowArcs,
  flowNotes,
  flowRows,
  flowsUnavailableText,
  gpCell,
  placementDots,
  placementNotes,
  placementStateMap,
  sortFacilities,
  unmappedFacilities,
} from './placement-map-model';

describe('placement-map-model (Chunk 68d)', () => {
  const report = placementMapReport();

  it('gives each ending band its own shape and words, and the legend names every shape', () => {
    expect(bandShape(Band.Within14Days)).toBe('square');
    expect(bandShape(Band.Within30Days)).toBe('triangle');
    expect(bandShape(Band.Later)).toBe('circle');
    expect(bandShape(Band.NoneOnAssignment)).toBe('ring');
    expect(bandText(Band.Within14Days)).toBe('Ending within 14 days');
    expect(new Set(PLACEMENT_LEGEND.map((l) => l.shape)).size).toBe(4);
  });

  it('draws a dot per facility with a point, sized by heads, and leaves the rest as text', () => {
    const dots = placementDots(report.facilities, { actionable: true, canViewRates: true });
    expect(dots).toHaveLength(4);
    expect(dots.find((d) => d.id === 'f1')).toMatchObject({ radius: 'xl', shape: 'square', mark: '6 + 1 open', actionable: true });
    expect(dots.find((d) => d.id === 'f4')).toMatchObject({ shape: 'ring', mark: '2 open', radius: 'xs' });
    expect(unmappedFacilities(report.facilities).map((f) => f.name)).toEqual(['Mobile Clinic Unit']);
  });

  it('puts GP in a dot label only for a viewer with rates, and says withheld for a small facility', () => {
    const withRates = placementDots(report.facilities, { canViewRates: true });
    expect(withRates.find((d) => d.id === 'f1')?.ariaLabel).toContain('$11,000 per week');
    expect(withRates.find((d) => d.id === 'f2')?.ariaLabel).toContain('withheld (fewer than 5 assignments)');
    const without = placementDots(report.facilities, { canViewRates: false });
    expect(without.map((d) => d.ariaLabel).join(' ')).not.toMatch(/\$|gross profit/i);
    expect(placementDots(report.facilities).every((d) => !d.actionable)).toBe(true);
  });

  it('shades the states by heads', () => {
    const map = placementStateMap(report.facilities);
    expect(map.tiles.find((t) => t.code === 'OR')?.mark).toBe('6');
    expect(map.tiles.find((t) => t.code === 'ID')?.mark).toBe('');
    expect(map.summary).toContain('13 clinicians on assignment');
  });

  it('writes the facility in words', () => {
    expect(facilityText(report.facilities[0])).toBe('6 on assignment, an assignment ends within 14 days, 1 open order');
    expect(facilityText(report.facilities[3])).toBe('2 open orders');
    expect(dotMark(report.facilities[2])).toBe('4');
  });

  it('writes the GP cell: dollars, the permission note, or the small-number note', () => {
    expect(gpCell(report.facilities[0], true)).toBe('$11,000');
    expect(gpCell(report.facilities[0], false)).toBe('Needs the View Rates permission');
    expect(gpCell(report.facilities[1], true)).toBe('Fewer than 5: GP withheld');
  });

  it('sorts by heads, soonest end (no date last), open orders and GP (withheld last)', () => {
    const names = (k: Parameters<typeof sortFacilities>[1]) => sortFacilities(report.facilities, k).map((f) => f.name);
    expect(names('heads')[0]).toBe('Cedar Grove Riverside');
    expect(names('ending').slice(0, 2)).toEqual(['Cedar Grove Riverside', 'Summit Desert Medical']);
    expect(names('ending')[4]).toBe('Summit Boise Clinic');
    expect(names('open')[0]).toBe('Summit Boise Clinic');
    expect(names('gp').slice(0, 2)).toEqual(['Cedar Grove Riverside', 'Summit Sound Hospital']);
    expect(byHeads(report.facilities)[0].headsNow).toBe(6);
  });

  it('builds table rows with dashes for missing values', () => {
    const rows = buildPlacementRows(report, 'heads');
    expect(rows).toHaveLength(5);
    expect(rows[0]).toMatchObject({ facility: 'Cedar Grove Riverside', client: 'Cedar Grove Health', state: 'OR', heads: 6, soonestEnd: '5 Nov 2026', band: 'Ending within 14 days', open: 1, gp: '$11,000', clientId: 'c1' });
    const mobile = rows.find((r) => r.facility === 'Mobile Clinic Unit')!;
    expect(mobile).toMatchObject({ client: '—', state: '—', clientId: null });
  });

  it('summarises in one sentence', () => {
    expect(describePlacementMap(report)).toBe('14 clinicians on assignment at 4 facilities in 3 states; 1 facility has an assignment ending within 14 days; 3 open orders; 1 facility is not on the map.');
    expect(describePlacementMap({ ...report, facilities: [], totalHeads: 0, totalOpenOpenings: 0, unmappedFacilityCount: 0 })).toBe('Nobody is on assignment and no order is open.');
  });

  it('notes the GP rules, and the missing permission', () => {
    expect(placementNotes(report)[0]).toContain('$21,500');
    expect(placementNotes({ ...report, canViewRates: false, totalGrossProfitPerWeek: null })[0]).toContain('View Rates');
    expect(placementNotes({ ...report, totalGrossProfitPerWeek: null })[0]).toContain('fewer than 5');
  });

  it('turns flows into arcs, a table, notes and an unavailable reason', () => {
    const flows = placementFlows();
    expect(flowArcs(flows)).toHaveLength(2);
    expect(flowArcs(flows)[0].ariaLabel).toBe('6 clinicians live in Oregon (OR) and work in Washington (WA)');
    expect(flowRows(flows).map((r) => r.count)).toEqual([6, 5]);
    expect(flowNotes(flows)).toEqual(['4 clinicians work in the state they live in (not drawn).', '3 smaller flows (under 5 clinicians) not drawn.']);
    const off = placementFlows({ available: false, unavailableReason: 'Only 41% of clinicians on assignment have a home state (60% needed).', arcs: [] });
    expect(flowArcs(off)).toEqual([]);
    expect(flowsUnavailableText(off)).toContain('41%');
    expect(flowsUnavailableText(flows)).toBe('');
    expect(flowsUnavailableText(null)).toBe('');
  });
});
