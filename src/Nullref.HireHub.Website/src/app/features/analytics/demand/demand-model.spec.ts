import { DemandReportModel } from '../../../api/models/demand-report-model';
import { OpeningsFlowReportModel } from '../../../api/models/openings-flow-report-model';
import { ReportTypeConstants } from '../../../api/models/report-type-constants';
import { shortDate } from '../../../shared/components/charts/chart-scale';
import { JOB_FILTER_NO_SPECIALTY, JOB_FILTER_UNKNOWN_STATE } from '../../../shared/utils/job-filter';
import {
  DEMAND_DEFAULT_WEEKS,
  DEMAND_MAP_TOGGLE_AVAILABLE,
  DEMAND_WEEK_PRESETS,
  buildDemandTable,
  buildFlowPoints,
  buildFlowTable,
  buildHeatInput,
  describeDemand,
  describeFlow,
  flowNotes,
  jobFilterFor,
  mondayOf,
  buildDemandMap,
  jobFilterForState,
  stateTotals,
  weeksRange,
} from './demand-model';

const demand = (over: Partial<DemandReportModel> = {}): DemandReportModel => ({
  reportType: ReportTypeConstants.Snapshot,
  groupBy: 'specialty,state',
  openOpeningCount: 11,
  openJobCount: 5,
  rows: [
    { key: 'Med/Surg', name: 'Med/Surg', isUnspecified: false, openOpenings: 6, jobCount: 3 },
    { key: 'ICU', name: 'ICU', isUnspecified: false, openOpenings: 4, jobCount: 1 },
    { key: '~none~', name: 'No specialty', isUnspecified: true, openOpenings: 1, jobCount: 1 },
  ],
  columns: [
    { key: 'OR', name: 'OR', isUnknown: false, openOpenings: 5, jobCount: 2 },
    { key: 'WA', name: 'WA', isUnknown: false, openOpenings: 1, jobCount: 1 },
    { key: 'unknown', name: 'Unknown state', isUnknown: true, openOpenings: 5, jobCount: 2 },
  ],
  cells: [
    { rowKey: 'Med/Surg', columnKey: 'OR', openOpenings: 5, jobCount: 2 },
    { rowKey: 'Med/Surg', columnKey: 'WA', openOpenings: 1, jobCount: 1 },
    { rowKey: 'ICU', columnKey: 'unknown', openOpenings: 4, jobCount: 1 },
    { rowKey: '~none~', columnKey: 'unknown', openOpenings: 1, jobCount: 1 },
  ],
  ...over,
});

const flow = (over: Partial<OpeningsFlowReportModel> = {}): OpeningsFlowReportModel => ({
  reportType: ReportTypeConstants.Activity,
  from: '2026-03-02',
  to: '2026-03-22',
  startingBacklog: 10,
  totalOpened: 9,
  totalFilled: 4,
  totalClosedUnfilled: 0,
  reopenedCount: 0,
  weeks: [
    { weekStart: '2026-03-02', openedCount: 3, filledCount: 1, closedUnfilledCount: 0, openBacklog: 12, isPartial: false, meanOpenAgeDays: 10 },
    { weekStart: '2026-03-09', openedCount: 4, filledCount: 2, closedUnfilledCount: 0, openBacklog: 14, isPartial: false, meanOpenAgeDays: 12.5 },
    { weekStart: '2026-03-16', openedCount: 2, filledCount: 1, closedUnfilledCount: 0, openBacklog: 15, isPartial: true, meanOpenAgeDays: null },
  ],
  ...over,
});

describe('weeks and ranges', () => {
  it('offers 13, 26 and 52 weeks, 26 by default', () => {
    expect([...DEMAND_WEEK_PRESETS]).toEqual([13, 26, 52]);
    expect(DEMAND_DEFAULT_WEEKS).toBe(26);
  });

  it('finds the Monday on or before any day', () => {
    expect(mondayOf('2026-03-02')).toBe('2026-03-02'); // Monday
    expect(mondayOf('2026-03-04')).toBe('2026-03-02');
    expect(mondayOf('2026-03-08')).toBe('2026-03-02'); // Sunday
    expect(mondayOf('2026-03-09')).toBe('2026-03-09');
    expect(mondayOf('2026-01-01')).toBe('2025-12-29'); // across a year
  });

  it('ends at today and starts on the Monday that makes whole weeks', () => {
    const range = weeksRange('2026-03-04', 26);

    expect(range.to).toBe('2026-03-04');
    expect(mondayOf(range.from)).toBe(range.from);
    // From the Monday of this week back 25 weeks: 26 weeks in all.
    expect((Date.UTC(2026, 2, 2) - Date.parse(range.from)) / (7 * 86400000)).toBe(25);
  });

  it('keeps even the longest preset inside the 366 days the API allows', () => {
    const range = weeksRange('2026-03-08', 52); // a Sunday: the worst case
    const days = (Date.parse(range.to) - Date.parse(range.from)) / 86400000 + 1;

    expect(days).toBeLessThanOrEqual(366);
  });
});

describe('heat grid input', () => {
  it('maps rows, columns and cells with their totals, marking the catch-alls', () => {
    const input = buildHeatInput(demand());

    expect(input.rows.map((r) => [r.key, r.label, r.total, !!r.catchAll])).toEqual([
      ['Med/Surg', 'Med/Surg', 6, false],
      ['ICU', 'ICU', 4, false],
      ['~none~', 'No specialty', 1, true],
    ]);
    expect(input.columns.map((c) => [c.key, c.label, c.total, !!c.catchAll])).toEqual([
      ['OR', 'OR', 5, false],
      ['WA', 'WA', 1, false],
      ['unknown', 'Unknown state', 5, true],
    ]);
    expect(input.cells[0]).toEqual({ rowKey: 'Med/Surg', columnKey: 'OR', value: 5, secondary: 2 });
    expect(input.unit).toEqual(['open opening', 'open openings']);
  });
});

describe('describeDemand', () => {
  it('says how much is open, where the most is, and how much has no state', () => {
    const text = describeDemand(demand());

    expect(text).toContain('There are 11 open openings across 5 open jobs');
    expect(text).toContain('the most in Med/Surg (6)');
    expect(text).toContain('and in OR (5)');
    expect(text).toContain('5 are in jobs whose location has no recognisable US state');
    expect(text.endsWith('.')).toBe(true);
  });

  it('leaves the unknown clause out when every job has a state, and speaks of a single opening in the singular', () => {
    const text = describeDemand(
      demand({
        openOpeningCount: 1,
        openJobCount: 1,
        rows: [{ key: 'ICU', name: 'ICU', isUnspecified: false, openOpenings: 1, jobCount: 1 }],
        columns: [{ key: 'OR', name: 'OR', isUnknown: false, openOpenings: 1, jobCount: 1 }],
        cells: [{ rowKey: 'ICU', columnKey: 'OR', openOpenings: 1, jobCount: 1 }],
      }),
    );

    expect(text).toBe('There is 1 open opening across 1 open job, the most in ICU (1) and in OR (1).');
  });

  it('copes with a grid that is all unknown state and no specialty', () => {
    const text = describeDemand(
      demand({
        openOpeningCount: 2,
        openJobCount: 1,
        rows: [{ key: '~none~', name: 'No specialty', isUnspecified: true, openOpenings: 2, jobCount: 1 }],
        columns: [{ key: 'unknown', name: 'Unknown state', isUnknown: true, openOpenings: 2, jobCount: 1 }],
        cells: [{ rowKey: '~none~', columnKey: 'unknown', openOpenings: 2, jobCount: 1 }],
      }),
    );

    expect(text).toContain('There are 2 open openings');
    expect(text).toContain('2 are in jobs whose location has no recognisable US state');
  });

  it('says so when nothing is open', () => {
    expect(describeDemand(demand({ openOpeningCount: 0, openJobCount: 0, rows: [], columns: [], cells: [] }))).toBe('There are no open openings right now.');
  });
});

describe('state totals (the seam for the US map)', () => {
  it('lists the open openings per state and leaves the Unknown column out', () => {
    expect(stateTotals(demand())).toEqual({ OR: 5, WA: 1 });
  });

  it('offers the map toggle now that Chunk 53c supplies the map', () => {
    expect(DEMAND_MAP_TOGGLE_AVAILABLE).toBe(true);
  });
});

describe('demand map (Chunk 53c)', () => {
  it('shades each state by its open openings, prints the number and leaves the Unknown column off', () => {
    const map = buildDemandMap(demand());
    const by = (code: string) => map.tiles.find((t) => t.code === code)!;
    expect([by('OR').mark, by('OR').value, by('OR').actionable]).toEqual(['5', 5, true]);
    expect(by('WA').value).toBe(1);
    expect(by('OR').ariaLabel).toBe('Oregon (OR): 5 open openings');
    expect(by('WA').ariaLabel).toBe('Washington (WA): 1 open opening');
    expect(map.tiles.reduce((n, t) => n + t.value, 0)).toBe(6);
    expect(map.summary).toBe('6 open openings across 2 states, the most in Oregon (5).');
  });

  it('opens open jobs of the state, any specialty', () => {
    expect(jobFilterForState('OR')).toEqual({ openOnly: true, specialty: null, state: 'OR' });
  });
});

describe('table and job-list filter', () => {
  it('lists the non-empty cells biggest first with readable names', () => {
    const rows = buildDemandTable(demand());

    expect(rows.map((r) => [r.specialty, r.state, r.openings, r.jobs])).toEqual([
      ['Med/Surg', 'OR', 5, 2],
      ['ICU', 'Unknown state', 4, 1],
      ['Med/Surg', 'WA', 1, 1],
      ['No specialty', 'Unknown state', 1, 1],
    ]);
  });

  it('turns a cell into a filter for open jobs of that specialty and state', () => {
    expect(jobFilterFor(demand(), 'Med/Surg', 'OR')).toEqual({ openOnly: true, specialty: 'Med/Surg', state: 'OR' });
  });

  it('turns the catch-all row and column into the filter\'s none and unknown values', () => {
    expect(jobFilterFor(demand(), '~none~', 'unknown')).toEqual({ openOnly: true, specialty: JOB_FILTER_NO_SPECIALTY, state: JOB_FILTER_UNKNOWN_STATE });
  });
});

describe('openings flow', () => {
  it('maps the weeks to chart points and table rows', () => {
    expect(buildFlowPoints(flow())).toEqual([
      { label: '2026-03-02', opened: 3, filled: 1, backlog: 12, partial: false, meanAge: 10 },
      { label: '2026-03-09', opened: 4, filled: 2, backlog: 14, partial: false, meanAge: 12.5 },
      { label: '2026-03-16', opened: 2, filled: 1, backlog: 15, partial: true, meanAge: null },
    ]);
    expect(buildFlowTable(flow())[2]).toEqual({ weekStart: '2026-03-16', opened: 2, filled: 1, closedUnfilled: 0, backlog: 15, gap: 1, meanAge: null, partial: true });
  });

  it('summarises a growing backlog in one sentence', () => {
    const text = describeFlow(flow());

    expect(text).toContain('3 weeks from ' + shortDate('2026-03-02'));
    expect(text).toContain('9 openings opened and 4 were filled');
    expect(text).toContain('so the open backlog grew from 10 to 15');
    expect(text.endsWith('.')).toBe(true);
  });

  it('adds the average age of open openings from the first to the latest week that had any', () => {
    expect(describeFlow(flow())).toContain('The average age of the openings still open was 12.5 days in the latest week, against 10 days in the first.');
    expect(describeFlow(flow({ weeks: flow().weeks.map((w) => ({ ...w, meanOpenAgeDays: null })) }))).not.toContain('average age');
  });

  it('says shrank, or stayed, when that is what happened, and mentions closes without a hire', () => {
    expect(describeFlow(flow({ startingBacklog: 20 }))).toContain('shrank from 20 to 15');
    expect(describeFlow(flow({ startingBacklog: 15 }))).toContain('stayed at 15');
    expect(describeFlow(flow({ totalClosedUnfilled: 2 }))).toContain('(2 more closed without a hire)');
  });

  it('uses the singular for one opening and one fill', () => {
    const text = describeFlow(flow({ totalOpened: 1, totalFilled: 1, weeks: [flow().weeks[0]] }));

    expect(text).toContain('In the 1 week from');
    expect(text).toContain('1 opening opened and 1 was filled');
  });

  it('copes with no weeks', () => {
    expect(describeFlow(flow({ weeks: [] }))).toBe('There are no weeks in this range.');
    expect(buildFlowPoints(flow({ weeks: [] }))).toEqual([]);
  });

  it('notes the week still running and any reopened openings, and nothing otherwise', () => {
    expect(flowNotes(flow({ weeks: flow().weeks.map((w) => ({ ...w, isPartial: false })) }))).toEqual([]);

    const notes = flowNotes(flow({ reopenedCount: 2 }));
    expect(notes.length).toBe(2);
    expect(notes[0]).toContain('not over');
    expect(notes[1]).toContain('2 openings were closed and opened again');
    expect(flowNotes(flow({ reopenedCount: 1 }))[1]).toContain('1 opening was closed and opened again');
  });
});
