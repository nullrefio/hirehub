import { ReportTypeConstants } from '../../../api/models/report-type-constants';
import { SourceYieldReportModel } from '../../../api/models/source-yield-report-model';
import { SourceYieldSourceModel } from '../../../api/models/source-yield-source-model';
import { SourceYieldStageConstants as S } from '../../../api/models/source-yield-stage-constants';
import { layoutSankey } from '../../../shared/components/charts/sankey-model';
import {
  OUTCOME_STYLE,
  buildYieldInput,
  buildYieldRows,
  chartedSources,
  describeYield,
  rateText,
  sourceKey,
  trailingRange,
  validateYieldRange,
} from './source-yield-model';

const stages = [S.RejectedEarly, S.AwaitingScreen, S.Screened, S.Submitted, S.Interviewed, S.Offered, S.Placed].map((stage) => ({ stage, name: stage, description: 'd' }));

const source = (name: string, counts: number[], over: Partial<SourceYieldSourceModel> = {}): SourceYieldSourceModel => {
  const tickets = counts.reduce((a, b) => a + b, 0);
  return {
    name,
    isIntegrationClient: false,
    ticketCount: tickets,
    isSuppressed: false,
    stageCounts: counts,
    placedCount: counts[6],
    placementRate: tickets ? counts[6] / tickets : 0,
    ...over,
  };
};

const small = (name: string, tickets: number): SourceYieldSourceModel => ({ name, isIntegrationClient: false, ticketCount: tickets, isSuppressed: true, stageCounts: [], placedCount: null, placementRate: null });

const report = (sources: SourceYieldSourceModel[], over: Partial<SourceYieldReportModel> = {}): SourceYieldReportModel => ({
  reportType: ReportTypeConstants.Cohort,
  from: '2026-07-04',
  to: '2026-10-01',
  specialties: [],
  ticketCount: sources.reduce((a, s) => a + s.ticketCount, 0),
  chartedTicketCount: sources.filter((s) => !s.isSuppressed).reduce((a, s) => a + s.ticketCount, 0),
  minimumSampleSize: 5,
  stages,
  sources,
  ...over,
});

describe('source yield model', () => {
  const nursing = source('Harborside Nursing', [20, 8, 12, 4, 6, 1, 1]); // 52 tickets, 1 placed
  const therapy = source('Northwind Therapy', [2, 1, 3, 2, 4, 2, 4]); // 18 tickets, 4 placed

  it('gives every outcome its own colour and its own texture-or-colour pairing', () => {
    const pairs = Object.values(OUTCOME_STYLE).map((s) => `${s.slot}/${s.pattern}`);

    expect(new Set(pairs).size).toBe(7);
    expect(new Set(Object.values(OUTCOME_STYLE).map((s) => s.slot)).size).toBe(7);
  });

  it('draws only the sources big enough to show, one link per source and outcome', () => {
    const input = buildYieldInput(report([nursing, therapy, small('Tiny', 3)]));

    expect(input.left.map((n) => n.label)).toEqual(['Harborside Nursing', 'Northwind Therapy']);
    expect(input.right.map((n) => n.key)).toEqual(stages.map((s) => s.stage));
    expect(input.links.length).toBe(14);
    expect(input.links.find((l) => l.source === sourceKey(nursing) && l.target === S.Placed)?.value).toBe(1);
    expect(input.links.some((l) => l.source.includes('Tiny'))).toBe(false);
  });

  it('lays out into a diagram whose ribbons add up to the charted tickets', () => {
    const layout = layoutSankey(buildYieldInput(report([nursing, therapy, small('Tiny', 3)])));

    expect(layout.total).toBe(70);
    expect(layout.left.map((n) => n.value)).toEqual([52, 18]);
    expect(layout.right.at(-1)?.value).toBe(5);
  });

  it('keeps two boards with the same name apart by their client id', () => {
    const a = source('Board', [5, 0, 0, 0, 0, 0, 0], { isIntegrationClient: true, integrationClientId: 'id-a' });
    const b = source('Board', [5, 0, 0, 0, 0, 0, 0], { isIntegrationClient: true, integrationClientId: 'id-b' });

    expect(sourceKey(a)).not.toBe(sourceKey(b));
    expect(buildYieldInput(report([a, b])).left.length).toBe(2);
  });

  it('lists a too-small source in the table with its N only', () => {
    const rows = buildYieldRows(report([nursing, small('Tiny', 3)]));

    expect(rows[0]).toMatchObject({ name: 'Harborside Nursing', tickets: 52, suppressed: false, placed: 1 });
    expect(rows[0].rate).toBeCloseTo(1 / 52, 5);
    expect(rows[1]).toEqual({ key: 'source:Tiny', name: 'Tiny', isIntegrationClient: false, tickets: 3, suppressed: true, counts: null, placed: null, rate: null });
  });

  it('charts nothing when every source is too small', () => {
    const r = report([small('A', 4), small('B', 2)]);

    expect(chartedSources(r)).toEqual([]);
    expect(layoutSankey(buildYieldInput(r)).isEmpty).toBe(true);
  });

  it('formats a rate with one decimal, and a dash when there is none', () => {
    expect(rateText(0.2222)).toBe('22.2%');
    expect(rateText(0)).toBe('0.0%');
    expect(rateText(null)).toBe('—');
    expect(rateText(undefined)).toBe('—');
  });

  describe('summary sentence', () => {
    it('names the best placer and the biggest sender, with counts and rates', () => {
      const text = describeYield(report([nursing, therapy]));

      expect(text).toContain('70 tickets applied between');
      expect(text).toContain('Northwind Therapy has the highest placement rate (4 of 18 placed, 22.2%)');
      expect(text).toContain('Harborside Nursing sends the most tickets (52; 1 of 52 placed, 1.9%)');
      expect(text.endsWith('.')).toBe(true);
    });

    it('says so when one source is both the biggest and the best', () => {
      const text = describeYield(report([source('Big', [1, 0, 0, 0, 2, 3, 10]), source('Other', [4, 2, 0, 0, 0, 0, 1])]));

      expect(text).toContain('Big sends the most tickets (16) and has the highest placement rate');
    });

    it('does not name a rate for a source that is too small, and says why nothing is drawn', () => {
      const text = describeYield(report([small('A', 4), small('B', 2)]));

      expect(text).toContain('6 tickets applied between');
      expect(text).toContain('no source has the 5 tickets it takes');
      expect(text).not.toContain('%');
    });

    it('handles no placements at all', () => {
      const text = describeYield(report([source('Quiet', [3, 2, 1, 0, 0, 0, 0])]));

      expect(text).toContain('none of the sources big enough to judge has a placement yet');
      expect(text).toContain('Quiet sends the most (6)');
    });

    it('handles an empty range, and names the specialty when one is chosen', () => {
      expect(describeYield(report([], { specialty: 'Med/Surg' }))).toContain('No tickets applied between');
      expect(describeYield(report([], { specialty: 'Med/Surg' }))).toContain('for Med/Surg');
      expect(describeYield(report([nursing], { specialty: 'Med/Surg' }))).toContain('for Med/Surg:');
    });

    it('uses the singular for one ticket', () => {
      expect(describeYield(report([small('A', 1)]))).toContain('1 ticket applied');
    });
  });

  describe('range', () => {
    it('allows up to 366 days and explains anything else', () => {
      expect(validateYieldRange('2026-01-01', '2026-01-01')).toBeNull();
      expect(validateYieldRange('2025-10-03', '2026-10-03')).toBeNull(); // 366 days
      expect(validateYieldRange('2025-10-02', '2026-10-03')).toContain('at most 366');
      expect(validateYieldRange('2026-02-01', '2026-01-01')).toContain('must not be after');
      expect(validateYieldRange('', '2026-01-01')).toContain('both');
    });

    it('builds a trailing range that counts both ends', () => {
      expect(trailingRange('2026-10-03', 90)).toEqual({ from: '2026-07-06', to: '2026-10-03' });
      expect(trailingRange('2026-10-03', 1)).toEqual({ from: '2026-10-03', to: '2026-10-03' });
    });
  });
});
