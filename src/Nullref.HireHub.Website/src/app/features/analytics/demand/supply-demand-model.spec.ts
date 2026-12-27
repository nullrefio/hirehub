import { SupplyDemandBandConstants as B } from '../../../api/models/supply-demand-band-constants';
import { layoutHeatGrid } from '../../../shared/components/charts/heat-grid-model';
import {
  buildCoverageMap,
  buildCoverageTotals,
  buildDemandOnlyTable,
  buildGapMapInput,
  buildSupplyDemandGapMap,
  buildSupplyDemandHeatInput,
  buildSupplyDemandTable,
  candidateLinkFor,
  cellSentence,
  cellText,
  describeSelection,
  describeSupplyDemand,
  jobLinkFor,
  signed,
  visibleColumns,
} from './supply-demand-model';
import { supplyDemand } from './supply-demand-fixtures';

describe('supply-demand-model', () => {
  it('signs a gap with a plus, a real minus sign or a plain zero', () => {
    expect([signed(7), signed(-3), signed(0)]).toEqual(['+7', '−3', '0']);
  });

  describe('visibleColumns', () => {
    it('hides a column that only holds licensed people (no supply, no demand) but keeps Unknown state and withheld ones', () => {
      expect(visibleColumns(supplyDemand()).map((c) => c.key)).toEqual(['TX', 'OR', 'WA', 'unknown']);
    });
  });

  describe('cells in words', () => {
    const cells = supplyDemand().cells;

    it('prints the gap, <5 for a withheld supply and supply / demand for a catch-all', () => {
      expect(cells.map(cellText)).toEqual(['+7', '+1', '−3', '<5', '0 / 5']);
    });

    it('says orders with nobody to send for zero supply, never withholds zero, and names the withheld and catch-all cases', () => {
      expect(cellSentence(cells[0])).toBe('7 on the bench, 0 open openings: surplus of 7');
      expect(cellSentence(cells[2])).toBe('nobody on the bench, 3 open openings: orders with nobody to send');
      expect(cellSentence(cells[3])).toBe('fewer than 5 people on the bench (withheld), 0 open openings');
      expect(cellSentence(cells[4])).toContain('not compared as a gap');
      expect(cellSentence({ supply: 4, supplyWithheld: false, demand: 4, gap: 0, band: B.Balanced })).toBe('4 on the bench, 4 open openings: balanced');
    });
  });

  describe('buildSupplyDemandHeatInput', () => {
    const input = buildSupplyDemandHeatInput(supplyDemand());
    const layout = layoutHeatGrid(input);

    it('is a diverging grid with the gap in each cell, a tone per band and no licensed-only column', () => {
      expect(layout.scale).toBe('diverging');
      expect(layout.columns.map((c) => c.key)).toEqual(['TX', 'OR', 'WA', 'unknown']);
      const byKey = (r: string, c: string) => layout.cells.flat().find((x) => x.rowKey === r && x.columnKey === c)!;
      expect(byKey('Critical Care (ICU)', 'TX')).toMatchObject({ text: '+7', tone: 'surplus-strong', selectable: true });
      expect(byKey('Med/Surg', 'OR')).toMatchObject({ text: '+1', tone: 'surplus' });
      expect(byKey('Med/Surg', 'WA')).toMatchObject({ text: '−3', tone: 'unmet-strong' });
      expect(byKey('Telemetry', 'unknown')).toMatchObject({ text: '<5', tone: 'neutral', withheld: true });
      expect(byKey('~none~', 'unknown')).toMatchObject({ text: '0 / 5', tone: 'neutral' });
    });

    it('prints people / openings in the totals and labels every cell for a screen reader', () => {
      expect(layout.rowTotals).toEqual(['7 / 0', '5 / 7', '<5 / 0', '0 / 5']);
      expect(layout.columnTotals).toEqual(['7 / 0', '5 / 4', '0 / 3', '<5 / 5']);
      expect(layout.grandTotalText).toBe('19 / 12');
      expect(layout.cells[0][0].ariaLabel).toBe('Critical Care (ICU), TX: 7 on the bench, 0 open openings: surplus of 7.');
    });

    it('explains every look in the key, and the withheld and not-compared ones only when present', () => {
      expect(input.legendOverride?.map((l) => l.tone)).toEqual(['surplus-strong', 'surplus', 'balanced', 'unmet', 'unmet-strong', 'neutral', 'neutral']);
      const plain = buildSupplyDemandHeatInput(supplyDemand({ cells: supplyDemand().cells.slice(0, 3) }));
      expect(plain.legendOverride?.length).toBe(5);
    });
  });

  describe('buildSupplyDemandTable', () => {
    const table = buildSupplyDemandTable(supplyDemand());

    it('lists the biggest gaps first and the withheld and not compared ones last', () => {
      expect(table.map((r) => `${r.specialty}|${r.state}`)).toEqual(['Critical Care (ICU)|TX', 'Med/Surg|WA', 'Med/Surg|OR', 'No specialty|Unknown state', 'Telemetry|Unknown state']);
      expect(table.slice(0, 3).map((r) => r.gap)).toEqual(['+7', '−3', '+1']);
    });

    it('prints <5 for a withheld supply, words for the band and Not compared for a catch-all', () => {
      const withheld = table.find((r) => r.specialty === 'Telemetry')!;
      expect([withheld.supply, withheld.gap, withheld.band]).toEqual(['<5', '<5', 'Withheld (<5)']);
      const catchAll = table.find((r) => r.specialty === 'No specialty')!;
      expect([catchAll.gap, catchAll.band]).toEqual(['Not compared', 'Not compared']);
      expect(table[0].band).toBe('Strong surplus');
    });
  });

  it('lists the open openings by specialty for a suppressed report', () => {
    expect(buildDemandOnlyTable(supplyDemand()).map((r) => [r.specialty, r.demand])).toEqual([['Med/Surg', 7], ['No specialty', 5]]);
  });

  describe('maps', () => {
    it('feeds the gap map per state, leaving out Unknown state and nulling a withheld supply', () => {
      const states = buildGapMapInput(supplyDemand({ columns: supplyDemand().columns.map((c) => (c.key === 'OR' ? { ...c, supply: null, supplyWithheld: true } : c)) }));
      expect(Object.keys(states)).toEqual(['TX', 'OR', 'WA', 'NV']);
      expect(states['OR']).toEqual({ supply: null, demand: 4 });
      expect(states['TX']).toEqual({ supply: 7, demand: 0 });
    });

    it('draws the gap map with S, U and no tile for a state with nothing', () => {
      const map = buildSupplyDemandGapMap(supplyDemand());
      const mark = (code: string) => map.tiles.find((t) => t.code === code)?.mark;
      expect([mark('TX'), mark('OR'), mark('WA'), mark('NV')]).toEqual(['S', 'S', 'U', '']);
    });

    it('counts licensed people per state for Bench coverage, with a withheld state listed apart and licensed-only states included', () => {
      expect(buildCoverageTotals(supplyDemand())).toEqual({ totals: { TX: 11, OR: 8, NV: 6 }, withheld: ['WA'] });
      const map = buildCoverageMap(supplyDemand());
      expect(map.tiles.find((t) => t.code === 'NV')?.mark).toBe('6');
      expect(map.tiles.find((t) => t.code === 'WA')?.mark).toBe('<5');
      expect(map.tiles.some((t) => t.actionable)).toBe(false);
    });
  });

  describe('describeSupplyDemand', () => {
    it('is one sentence: bench against openings, the biggest surplus, the biggest shortfall, and who was left out', () => {
      expect(describeSupplyDemand(supplyDemand())).toBe(
        '19 people are free to start within 30 days against 12 open openings; the biggest surplus is Critical Care (ICU) in TX (7 spare); the biggest shortfall is Med/Surg in WA (3 open openings and nobody to send). Not counted: 2 whose availability was not confirmed in the last 30 days, 1 already on an assignment, 3 licensed only outside the states they prefer.',
      );
    });

    it('leaves out the left-out part when nobody was left out and ignores withheld and catch-all cells', () => {
      const text = describeSupplyDemand(supplyDemand({ staleExcludedCount: 0, busyExcludedCount: 0, outsidePreferenceCount: 0, cells: supplyDemand().cells.slice(3) }));
      expect(text).toBe('19 people are free to start within 30 days against 12 open openings; no specialty and state has a gap that can be shown.');
    });

    it('gives the reason and the openings for a suppressed report, without supply figures', () => {
      const text = describeSupplyDemand(supplyDemand({ isSuppressed: true, benchCount: null }));
      expect(text).toContain('Fewer than 5 people are free to start within 30 days');
      expect(text).toContain('There are 12 open openings.');
      expect(text).not.toContain('19');
    });
  });

  describe('selection and links', () => {
    const report = supplyDemand();

    it('describes a cell, with a count on the candidates link', () => {
      const d = describeSelection(report, { rowKey: 'Critical Care (ICU)', columnKey: 'TX' })!;
      expect(d.text).toBe('Critical Care (ICU) · TX: 7 on the bench, 0 open openings: surplus of 7.');
      expect([d.hasPeople, d.candidatesLabel, d.hasJobs]).toEqual([true, 'See the 7 candidates', false]);
    });

    it('offers jobs but no candidates for zero supply, and a count-free link for a withheld supply', () => {
      const unmet = describeSelection(report, { rowKey: 'Med/Surg', columnKey: 'WA' })!;
      expect([unmet.hasPeople, unmet.hasJobs]).toEqual([false, true]);
      const withheld = describeSelection(report, { rowKey: 'Telemetry', columnKey: 'unknown' })!;
      expect([withheld.hasPeople, withheld.candidatesLabel, withheld.supply]).toEqual([true, 'See the candidates', null]);
      expect(describeSelection(report, { rowKey: 'Nope', columnKey: 'TX' })).toBeNull();
    });

    it('describes a state of the map from its column', () => {
      const d = describeSelection(report, { rowKey: null, columnKey: 'OR' })!;
      expect(d.text).toBe('OR: 5 on the bench, 4 open openings: surplus of 1.');
      expect(d.hasJobs).toBe(true);
    });

    it('links to the candidate list with the horizon, the specialty and the state', () => {
      expect(candidateLinkFor({ rowKey: 'Critical Care (ICU)', columnKey: 'TX' }, 30)).toEqual({ path: '/candidates', queryParams: { availableWithinDays: 30, specialty: 'Critical Care (ICU)', benchState: 'TX' } });
      expect(candidateLinkFor({ rowKey: '~none~', columnKey: 'unknown' }, 60).queryParams).toEqual({ availableWithinDays: 60, specialty: '~none~', benchState: 'unknown' });
      expect(candidateLinkFor({ rowKey: null, columnKey: 'OR' }, 14).queryParams).toEqual({ availableWithinDays: 14, benchState: 'OR' });
      expect(candidateLinkFor({ rowKey: 'x'.repeat(100), columnKey: 'OR' }, 14).queryParams['specialty']).toHaveLength(80);
    });

    it('links to the job list through the job list\'s own keys, turning catch-alls into none and unknown', () => {
      expect(jobLinkFor(report, { rowKey: 'Med/Surg', columnKey: 'WA' })).toEqual({ path: '/jobs', queryParams: { open: '1', specialty: 'Med/Surg', state: 'WA' } });
      expect(jobLinkFor(report, { rowKey: '~none~', columnKey: 'unknown' }).queryParams).toEqual({ open: '1', specialty: '~none~', state: 'unknown' });
      expect(jobLinkFor(report, { rowKey: null, columnKey: 'OR' }).queryParams).toEqual({ open: '1', state: 'OR' });
    });
  });
});
