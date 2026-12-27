import { CrossTabReportModel } from '../../../api/models/cross-tab-report-model';
import { ReportTypeConstants } from '../../../api/models/report-type-constants';
import { layoutHeatGrid } from '../../../shared/components/charts/heat-grid-model';
import {
  CROSS_TAB_DIMENSIONS,
  CROSS_TAB_PRESETS,
  buildCrossTabGrid,
  buildCrossTabTable,
  changeDimension,
  crossTabNotes,
  describeCrossTab,
  groupByOf,
  presetFor,
  topCell,
  trailingRange,
} from './cross-tab-model';

const report = (over: Partial<CrossTabReportModel> = {}): CrossTabReportModel => ({
  reportType: ReportTypeConstants.Cohort,
  from: '2026-07-06',
  to: '2026-10-03',
  rowDimension: 'specialty',
  columnDimension: 'state',
  dimensions: [],
  ticketCount: 20,
  isSuppressed: false,
  minimumSampleSize: 5,
  withheldCellCount: 2,
  maxHeaders: 25,
  rows: [
    { key: 'icu', name: 'ICU', isCatchAll: false, isSuppressed: false, total: 14 },
    { key: 'er', name: 'ER', isCatchAll: false, isSuppressed: false, total: 6 },
    { key: '~none~', name: 'No specialty', isCatchAll: true, isSuppressed: true },
  ],
  columns: [
    { key: 'TX', name: 'TX', isCatchAll: false, isSuppressed: false, total: 12 },
    { key: 'OR', name: 'OR', isCatchAll: false, isSuppressed: false, total: 8 },
  ],
  cells: [
    { rowKey: 'icu', columnKey: 'TX', isSuppressed: false, count: 10 },
    { rowKey: 'icu', columnKey: 'OR', isSuppressed: true },
    { rowKey: 'er', columnKey: 'TX', isSuppressed: true },
    { rowKey: 'er', columnKey: 'OR', isSuppressed: false, count: 6 },
  ],
  ...over,
});

describe('cross-tab model', () => {
  it('offers the seven dimensions of the plan and no demographic', () => {
    expect(CROSS_TAB_DIMENSIONS.map((d) => d.id)).toEqual(['specialty', 'state', 'facility', 'client', 'recruiter', 'stage', 'source']);
  });

  it('has the two presets, Specialty x State and Recruiter x Stage', () => {
    expect(CROSS_TAB_PRESETS.map((p) => [p.label, groupByOf(p.rows, p.columns)])).toEqual([
      ['Specialty × State', 'specialty,state'],
      ['Recruiter × Stage', 'recruiter,stage'],
    ]);
    expect(presetFor('recruiter', 'stage')?.id).toBe('recruiter-stage');
    expect(presetFor('state', 'specialty')).toBeNull();
  });

  it('keeps the pair two different dimensions: choosing the other side\'s dimension swaps them', () => {
    expect(changeDimension('specialty', 'state', 'rows', 'client')).toEqual({ rows: 'client', columns: 'state' });
    expect(changeDimension('specialty', 'state', 'rows', 'state')).toEqual({ rows: 'state', columns: 'specialty' });
    expect(changeDimension('specialty', 'state', 'columns', 'specialty')).toEqual({ rows: 'state', columns: 'specialty' });
    expect(changeDimension('specialty', 'state', 'columns', 'source')).toEqual({ rows: 'specialty', columns: 'source' });
  });

  it('counts a trailing range with both ends', () => {
    expect(trailingRange('2026-10-03', 30)).toEqual({ from: '2026-09-04', to: '2026-10-03' });
  });

  it('turns the report into a heat grid whose withheld cells and totals print the small-N text, with the server\'s grand total', () => {
    const grid = buildCrossTabGrid(report());
    const layout = layoutHeatGrid(grid);

    expect(grid.unit).toEqual(['application', 'applications']);
    expect(layout.rowTotals).toEqual(['14', '6', '<5']);
    expect(layout.columnTotals).toEqual(['12', '8']);
    expect(layout.total).toBe(20);
    expect(layout.cells[0].map((c) => c.text)).toEqual(['10', '<5']);
    expect(layout.cells[1].map((c) => c.text)).toEqual(['<5', '6']);
    expect(layout.cells[2].map((c) => c.text)).toEqual(['0', '0']);
    expect(layout.hasWithheld).toBe(true);
    expect(layout.cells[0][1].ariaLabel).toContain('fewer than 5 applications');
  });

  it('builds the plain table with the same words: numbers, 0 for an empty cell, <5 for a withheld one', () => {
    const table = buildCrossTabTable(report());

    expect(table.rowHeading).toBe('Specialty');
    expect(table.columns.map((c) => [c.name, c.total])).toEqual([['TX', '12'], ['OR', '8']]);
    expect(table.rows.map((r) => [r.name, ...r.cells, r.total])).toEqual([
      ['ICU', '10', '<5', '14'],
      ['ER', '<5', '6', '6'],
      ['No specialty', '0', '0', '<5'],
    ]);
    expect(table.rows.map((r) => r.withheldCells)).toEqual([1, 1, 0]);
    expect(table.grandTotal).toBe(20);
  });

  it('finds the biggest cell that is shown, never a withheld one', () => {
    expect(topCell(report())).toEqual({ row: 'ICU', column: 'TX', count: 10 });
    expect(topCell(report({ cells: [{ rowKey: 'icu', columnKey: 'TX', isSuppressed: true }] }))).toBeNull();
  });

  it('says in one sentence what was counted, the biggest cell and how many cells are withheld', () => {
    expect(describeCrossTab(report())).toBe('20 applications arrived in this range, split by specialty and state; the most in ICU, TX (10); 2 cells are withheld because they hold fewer than 5.');
    expect(describeCrossTab(report({ isSuppressed: true, ticketCount: 3 }))).toBe('3 applications in this range: fewer than 5, so the split by specialty and state is withheld.');
    expect(describeCrossTab(report({ ticketCount: 0, isSuppressed: true }))).toBe('No application arrived in this range.');
    expect(describeCrossTab(report({ withheldCellCount: 0, cells: [{ rowKey: 'icu', columnKey: 'TX', isSuppressed: false, count: 1 }], ticketCount: 1, isSuppressed: false }))).toContain('1 application arrived');
  });

  it('notes the withholding (and the subtraction caveat) and a folded Other value', () => {
    const notes = crossTabNotes(report({ rows: [...report().rows, { key: '~other~', name: 'Other (4 more)', isCatchAll: true, isSuppressed: false, total: 9 }] }));

    expect(notes.length).toBe(2);
    expect(notes[0]).toContain('"<5"');
    expect(notes[0]).toContain('subtracting');
    expect(notes[1]).toContain('Other (4 more)');
    expect(crossTabNotes(report({ withheldCellCount: 0 }))).toEqual([]);
    expect(crossTabNotes(report({ isSuppressed: true }))).toEqual([]);
  });
});
