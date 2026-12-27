import { US_STATE_CODES } from '../../utils/job-filter';
import { LicenceKindConstants } from '../../../api/models/licence-kind-constants';
import { LicenceStatusConstants } from '../../../api/models/licence-status-constants';
import { LicenceMapState, US_TILE_GRID, buildCountMap, buildGapMap, buildLicenceMap, describeLicenceMap, formatMapDate, moveMapFocus, tileFor } from './us-state-map-model';

const lic = (state: string, kind: LicenceKindConstants, status: LicenceStatusConstants, expiresOn: string | null = null): LicenceMapState => ({ state, kind, status, expiresOn });
const S = LicenceKindConstants.Single;
const C = LicenceKindConstants.Compact;
const V = LicenceStatusConstants.Valid;
const X = LicenceStatusConstants.Expired;

describe('us-state-map-model', () => {
  describe('the tile grid', () => {
    it('has exactly 51 distinct codes and 51 distinct cells covering the same codes as the job-filter state list', () => {
      expect(US_TILE_GRID.length).toBe(51);
      expect(new Set(US_TILE_GRID.map((t) => t.code)).size).toBe(51);
      expect(new Set(US_TILE_GRID.map((t) => `${t.col},${t.row}`)).size).toBe(51);
      expect(new Set(US_TILE_GRID.map((t) => t.code))).toEqual(new Set(US_STATE_CODES));
    });

    it('keeps every tile inside the 12 x 8 grid', () => {
      for (const t of US_TILE_GRID) {
        expect(t.col).toBeGreaterThanOrEqual(0);
        expect(t.col).toBeLessThan(12);
        expect(t.row).toBeGreaterThanOrEqual(0);
        expect(t.row).toBeLessThan(8);
      }
    });

    it('finds a tile in any case and returns undefined for anything else', () => {
      expect(tileFor(' or ')?.name).toBe('Oregon');
      expect(tileFor('ZZ')).toBeUndefined();
      expect(tileFor(null)).toBeUndefined();
    });
  });

  describe('formatMapDate', () => {
    it('formats an ISO date by hand and leaves other text alone', () => {
      expect(formatMapDate('2027-10-03')).toBe('3 Oct 2027');
      expect(formatMapDate('2027-10-03T00:00:00')).toBe('3 Oct 2027');
      expect(formatMapDate('soon')).toBe('soon');
      expect(formatMapDate(null)).toBe('');
    });
  });

  describe('buildLicenceMap', () => {
    it('draws a single-state licence solid, a compact one hatched and an expired one outlined, each with its own mark and words', () => {
      const map = buildLicenceMap([lic('OR', S, V, '2027-01-02'), lic('TX', C, V, '2027-05-06'), lic('CA', S, X, '2026-08-01')]);
      const by = (code: string) => map.tiles.find((t) => t.code === code)!;

      expect([by('OR').style, by('OR').mark]).toEqual(['solid', 'L']);
      expect([by('TX').style, by('TX').mark]).toEqual(['hatch', 'C']);
      expect([by('CA').style, by('CA').mark]).toEqual(['outline', 'E']);
      expect([by('NY').style, by('NY').mark]).toEqual(['none', '']);
      expect(by('OR').ariaLabel).toBe('Oregon (OR): licensed, single-state licence, valid until 2 Jan 2027');
      expect(by('TX').ariaLabel).toContain('compact (NLC) licence');
      expect(by('CA').ariaLabel).toBe('California (CA): licence expired on 1 Aug 2026 (single-state licence), not cleared to work');
      expect(by('NY').ariaLabel).toBe('New York (NY): no verified licence on file');
    });

    it('tells the three states apart without colour: three different styles, three different marks, five legend lines', () => {
      const map = buildLicenceMap([lic('OR', S, V), lic('TX', C, V), lic('CA', S, X)]);
      expect(new Set(map.tiles.filter((t) => t.style !== 'none').map((t) => `${t.style}${t.mark}`)).size).toBe(3);
      expect(map.legend.map((l) => l.style)).toEqual(['solid', 'hatch', 'privilege', 'outline', 'none']);
      expect(map.legend.every((l) => l.text.length > 10)).toBe(true);
    });

    it('lists only the states that have a licence in the table, in code order, and says so in one sentence', () => {
      const map = buildLicenceMap([lic('TX', C, V), lic('OR', S, V), lic('CA', S, X)]);
      expect(map.table.map((r) => r.code)).toEqual(['CA', 'OR', 'TX']);
      expect(map.isEmpty).toBe(false);
      expect(map.summary).toBe('Can work in 2 states: 1 on a single-state licence (OR) and 1 through a compact licence. Expired: CA.');
    });

    it('is empty with a plain sentence when there is no licence, and ignores states it does not know', () => {
      const map = buildLicenceMap([lic('ZZ', S, V)]);
      expect(map.isEmpty).toBe(true);
      expect(map.table).toEqual([]);
      expect(map.summary).toBe('No verified state licences on file.');
      expect(map.tiles.length).toBe(51);
    });

    it('lets a valid entry beat an expired one and a single-state beat a compact one if a caller sends two for the same state', () => {
      expect(buildLicenceMap([lic('OR', S, X), lic('OR', C, V)]).tiles.find((t) => t.code === 'OR')?.style).toBe('hatch');
      expect(buildLicenceMap([lic('OR', C, V), lic('OR', S, V)]).tiles.find((t) => t.code === 'OR')?.style).toBe('solid');
    });

    it('draws a compact privilege cross-hatched with P, for its own state only, and words it by compact', () => {
      const pt: LicenceMapState = { state: 'OR', kind: LicenceKindConstants.CompactPrivilege, status: V, expiresOn: '2027-10-03', compactKey: 'PT' };
      const map = buildLicenceMap([pt, lic('WA', S, V)]);
      const by = (code: string) => map.tiles.find((t) => t.code === code)!;
      expect([by('OR').style, by('OR').mark]).toEqual(['privilege', 'P']);
      expect(by('OR').ariaLabel).toBe('Oregon (OR): licensed, compact privilege (PT), valid until 3 Oct 2027');
      // not expanded: no neighbouring state is painted
      expect(map.tiles.filter((t) => t.style === 'privilege').map((t) => t.code)).toEqual(['OR']);
      expect(map.summary).toBe('Can work in 2 states: 1 on a single-state licence (WA) and 1 on a compact privilege (OR), each for its own state only.');
      expect(map.legend.find((l) => l.style === 'privilege')?.text).toContain('Compact privilege');
    });

    it('puts a ! in the mark, label, table row and summary when a privilege carries a warning', () => {
      const pt: LicenceMapState = { state: 'TX', kind: LicenceKindConstants.CompactPrivilege, status: V, compactKey: 'PT', warning: 'TX is not on the PT Compact list written 2026-10-29; check the privilege' };
      const map = buildLicenceMap([pt]);
      const tx = map.tiles.find((t) => t.code === 'TX')!;
      expect(tx.mark).toBe('P!');
      expect(tx.ariaLabel).toContain(' ! Check: TX is not on the PT Compact list');
      expect(map.table[0].text).toContain('! Check:');
      expect(map.summary).toContain('Check the privilege for TX: it is not on the compact');
    });

    it('lets a compact beat a privilege, and a single-state beat both, for the same state', () => {
      const p: LicenceMapState = { state: 'OR', kind: LicenceKindConstants.CompactPrivilege, status: V, compactKey: 'PT' };
      expect(buildLicenceMap([p, lic('OR', C, V)]).tiles.find((t) => t.code === 'OR')?.style).toBe('hatch');
      expect(buildLicenceMap([p, lic('OR', S, V)]).tiles.find((t) => t.code === 'OR')?.style).toBe('solid');
    });

    it('says "not cleared to work" when every licence has expired', () => {
      expect(describeLicenceMap([lic('CA', S, X), lic('AZ', C, X)])).toBe('Not cleared to work in any state. Expired: AZ, CA.');
    });

    it('shortens a long state list', () => {
      const many = US_TILE_GRID.slice(0, 14).map((t) => lic(t.code, S, V));
      expect(describeLicenceMap(many)).toContain('and 4 more');
    });
  });

  describe('buildCountMap', () => {
    const unit: [string, string] = ['open opening', 'open openings'];

    it('shades by size, prints the count, and labels each tile in words', () => {
      const map = buildCountMap({ OR: 10, wa: 1, ZZ: 4, TX: 0 }, { unit, selectable: true });
      const by = (code: string) => map.tiles.find((t) => t.code === code)!;

      expect([by('OR').style, by('OR').mark, by('OR').value]).toEqual(['l5', '10', 10]);
      expect(by('WA').style).toBe('l1');
      expect(by('WA').ariaLabel).toBe('Washington (WA): 1 open opening');
      expect(by('OR').ariaLabel).toBe('Oregon (OR): 10 open openings');
      expect(by('TX').style).toBe('none');
      expect(by('OR').actionable).toBe(true);
      expect(by('TX').actionable).toBe(false);
    });

    it('lists the table biggest first, summarises it and names every shade in the legend', () => {
      const map = buildCountMap({ OR: 10, WA: 1, CA: 4 }, { unit });
      expect(map.table.map((r) => r.code)).toEqual(['OR', 'CA', 'WA']);
      expect(map.summary).toBe('15 open openings across 3 states, the most in Oregon (10).');
      expect(map.legend[0]).toEqual({ style: 'none', mark: '', text: 'None' });
      expect(map.legend.length).toBeGreaterThan(2);
      expect(map.tiles.every((t) => !t.actionable)).toBe(true);
    });

    it('is empty with a plain sentence when there is nothing', () => {
      const map = buildCountMap({}, { unit });
      expect(map.isEmpty).toBe(true);
      expect(map.summary).toBe('No open openings in any state.');
    });
  });

  describe('moveMapFocus', () => {
    const tiles = US_TILE_GRID;

    it('moves one tile in the pressed direction, preferring the same row or column', () => {
      expect(moveMapFocus('OR', 'ArrowRight', tiles)).toBe('NV');
      expect(moveMapFocus('NV', 'ArrowLeft', tiles)).toBe('OR');
      expect(moveMapFocus('OR', 'ArrowDown', tiles)).toBe('CA');
      expect(moveMapFocus('CA', 'ArrowUp', tiles)).toBe('OR');
    });

    it('jumps across a gap to the nearest tile and stops at the edge', () => {
      expect(moveMapFocus('ME', 'ArrowRight', tiles)).toBeNull();
      expect(moveMapFocus('ME', 'ArrowUp', tiles)).toBeNull();
      expect(moveMapFocus('AK', 'ArrowDown', tiles)).toBeTruthy();
    });

    it('goes to the first and last tile with Home and End, and ignores other keys and unknown states', () => {
      expect(moveMapFocus('OR', 'Home', tiles)).toBe('AK');
      expect(moveMapFocus('OR', 'End', tiles)).toBe('FL');
      expect(moveMapFocus('OR', 'a', tiles)).toBeNull();
      expect(moveMapFocus('ZZ', 'Home', tiles)).toBeNull();
    });
  });

  describe('buildGapMap (Chunk 66a)', () => {
    const map = buildGapMap({ TX: { supply: 7, demand: 0 }, WA: { supply: 0, demand: 3 }, OR: { supply: 4, demand: 4 }, CA: { supply: null, demand: 2 }, NV: { supply: 0, demand: 0 } }, { selectable: true });
    const tile = (code: string) => map.tiles.find((t) => t.code === code)!;

    it('gives each state a pattern style and a mark, never colour alone', () => {
      expect([tile('TX').style, tile('TX').mark]).toEqual(['gap-surplus', 'S']);
      expect([tile('WA').style, tile('WA').mark]).toEqual(['gap-unmet', 'U']);
      expect([tile('OR').style, tile('OR').mark]).toEqual(['gap-even', '=']);
      expect([tile('CA').style, tile('CA').mark]).toEqual(['withheld', '<5']);
      expect([tile('NV').style, tile('NV').mark]).toEqual(['none', '']);
    });

    it('reads each tile out in words, and withholds the supply number', () => {
      expect(tile('TX').ariaLabel).toBe('Texas (TX): 7 on the bench, 0 open openings: surplus of 7');
      expect(tile('WA').ariaLabel).toBe('Washington (WA): 0 on the bench, 3 open openings: 3 more openings than people');
      expect(tile('CA').ariaLabel).toBe('California (CA): fewer than 5 people on the bench (withheld), 2 open openings');
    });

    it('makes a state with something actionable, lists them biggest gap first, and has a sentence and a legend for every look', () => {
      expect(tile('TX').actionable).toBe(true);
      expect(tile('NV').actionable).toBe(false);
      expect(map.table.map((r) => r.code)).toEqual(['TX', 'WA', 'OR', 'CA']);
      expect(map.summary).toContain('more people than openings, the most in Texas (7 spare)');
      expect(map.summary).toContain('more openings than people, the most in Washington (3 short)');
      expect(map.legend.map((l) => l.mark)).toEqual(['', 'S', 'U', '=', '<5']);
      expect(map.isEmpty).toBe(false);
    });

    it('is empty when nothing is on any state', () => {
      expect(buildGapMap({}).isEmpty).toBe(true);
    });
  });

  describe('buildCountMap with withheld states (Chunk 66a)', () => {
    const unit: [string, string] = ['open opening', 'open openings'];
    it('draws a withheld state as <5 without a number, keeps it out of the total and says so', () => {
      const map = buildCountMap({ TX: 12 }, { unit, withheld: ['OR'], withheldText: 'fewer than 5 withheld' });
      const or = map.tiles.find((t) => t.code === 'OR')!;
      expect([or.style, or.mark, or.actionable]).toEqual(['withheld', '<5', false]);
      expect(map.summary).toContain('12 open openings across 1 state');
      expect(map.summary).toContain('1 state is withheld');
      expect(map.table.map((r) => r.code)).toEqual(['TX', 'OR']);
      expect(map.legend.at(-1)?.mark).toBe('<5');
    });
  });
});
