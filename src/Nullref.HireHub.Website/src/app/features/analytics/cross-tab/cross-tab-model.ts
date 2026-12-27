import { CrossTabReportModel } from '../../../api/models/cross-tab-report-model';
import { HeatGridInput } from '../../../shared/components/charts/heat-grid-model';
import { addDays } from '../flow/date-range';

/**
 * Chunk 63a: the pure part of the "Cross-tab" tab: turns the API report into the heat grid input, the plain table, a one-sentence summary and the notes. No Angular, no DOM.
 * The server withholds every cell, row total and column total under the small-N minimum and reduces a small report to its N, so nothing here computes a count of its own (the one exception, the
 * grand total printed under the table, is the server's ticket count).
 */

export interface CrossTabDimension {
  id: string;
  label: string;
}

/** The seven things a cross-tab can be split by, in the order the API lists them. No demographic is among them. */
export const CROSS_TAB_DIMENSIONS: CrossTabDimension[] = [
  { id: 'specialty', label: 'Specialty' },
  { id: 'state', label: 'State' },
  { id: 'facility', label: 'Facility' },
  { id: 'client', label: 'Client' },
  { id: 'recruiter', label: 'Recruiter' },
  { id: 'stage', label: 'Stage' },
  { id: 'source', label: 'Source' },
];

export interface CrossTabPreset {
  id: string;
  label: string;
  rows: string;
  columns: string;
}

export const CROSS_TAB_PRESETS: CrossTabPreset[] = [
  { id: 'specialty-state', label: 'Specialty × State', rows: 'specialty', columns: 'state' },
  { id: 'recruiter-stage', label: 'Recruiter × Stage', rows: 'recruiter', columns: 'stage' },
];
export const CROSS_TAB_DEFAULT = CROSS_TAB_PRESETS[0];

/** The trailing ranges on offer, in days (the server allows 366). */
export const CROSS_TAB_RANGES = [30, 90, 180] as const;
export type CrossTabRange = (typeof CROSS_TAB_RANGES)[number];
export const CROSS_TAB_DEFAULT_RANGE: CrossTabRange = 90;

export function trailingRange(to: string, days: number): { from: string; to: string } {
  return { from: addDays(to, -(days - 1)), to };
}

export function dimensionLabel(id: string): string {
  return CROSS_TAB_DIMENSIONS.find((d) => d.id === id)?.label ?? id;
}

/** The query value for a pick: "rows,columns". */
export function groupByOf(rows: string, columns: string): string {
  return `${rows},${columns}`;
}

/** The preset a pair of dimensions matches, or null for a custom pair. */
export function presetFor(rows: string, columns: string): CrossTabPreset | null {
  return CROSS_TAB_PRESETS.find((p) => p.rows === rows && p.columns === columns) ?? null;
}

/**
 * The pair after the person changes one side. Choosing a dimension the other side already has swaps the two, so the pair is always two different dimensions (the server refuses the same one twice).
 */
export function changeDimension(rows: string, columns: string, side: 'rows' | 'columns', value: string): { rows: string; columns: string } {
  if (side === 'rows') return value === columns ? { rows: value, columns: rows } : { rows: value, columns };
  return value === rows ? { rows: columns, columns: value } : { rows, columns: value };
}

const noun = (count: number, one: string, many: string) => `${count} ${count === 1 ? one : many}`;

// ------------------------------------------------------------------------------------------------------------------------------ heat grid

export function buildCrossTabGrid(report: CrossTabReportModel): HeatGridInput {
  return {
    rows: report.rows.map((r) => ({ key: r.key, label: r.name, total: r.total ?? 0, catchAll: r.isCatchAll, totalWithheld: r.isSuppressed })),
    columns: report.columns.map((c) => ({ key: c.key, label: c.name, total: c.total ?? 0, catchAll: c.isCatchAll, totalWithheld: c.isSuppressed })),
    cells: report.cells.map((c) => ({ rowKey: c.rowKey, columnKey: c.columnKey, value: c.count ?? 0, withheld: c.isSuppressed })),
    unit: ['application', 'applications'],
    withheldBelow: report.minimumSampleSize,
    grandTotal: report.ticketCount,
  };
}

// ------------------------------------------------------------------------------------------------------------------------------ plain table

export interface CrossTabTableRow {
  key: string;
  name: string;
  catchAll: boolean;
  /** One text per column: the number, "0" for an empty cell, or "<5" for a withheld one. */
  cells: string[];
  total: string;
  withheldCells: number;
}

export interface CrossTabTable {
  rowHeading: string;
  columns: { key: string; name: string; total: string; catchAll: boolean }[];
  rows: CrossTabTableRow[];
  grandTotal: number;
}

export function buildCrossTabTable(report: CrossTabReportModel): CrossTabTable {
  const withheldText = `<${report.minimumSampleSize}`;
  const cells = new Map(report.cells.map((c) => [`${c.rowKey}\u0000${c.columnKey}`, c]));
  const rows = report.rows.map((row) => {
    let withheldCells = 0;
    const texts = report.columns.map((column) => {
      const cell = cells.get(`${row.key}\u0000${column.key}`);
      if (!cell) return '0';
      if (cell.isSuppressed) {
        withheldCells++;
        return withheldText;
      }
      return String(cell.count ?? 0);
    });
    return { key: row.key, name: row.name, catchAll: row.isCatchAll, cells: texts, total: row.isSuppressed ? withheldText : String(row.total ?? 0), withheldCells };
  });
  return {
    rowHeading: dimensionLabel(report.rowDimension),
    columns: report.columns.map((c) => ({ key: c.key, name: c.name, total: c.isSuppressed ? withheldText : String(c.total ?? 0), catchAll: c.isCatchAll })),
    rows,
    grandTotal: report.ticketCount,
  };
}

// ------------------------------------------------------------------------------------------------------------------------------ words

/** The biggest non-empty cell that is shown (not withheld), with the names of its row and column; null when there is none. */
export function topCell(report: CrossTabReportModel): { row: string; column: string; count: number } | null {
  let best: { row: string; column: string; count: number } | null = null;
  const rows = new Map(report.rows.map((r) => [r.key, r.name]));
  const columns = new Map(report.columns.map((c) => [c.key, c.name]));
  for (const cell of report.cells) {
    if (cell.isSuppressed || cell.count == null) continue;
    if (!best || cell.count > best.count) best = { row: rows.get(cell.rowKey) ?? cell.rowKey, column: columns.get(cell.columnKey) ?? cell.columnKey, count: cell.count };
  }
  return best;
}

/** One sentence: how many applications, what they are split by, the biggest cell, and how many cells are withheld. */
export function describeCrossTab(report: CrossTabReportModel): string {
  const by = `${dimensionLabel(report.rowDimension).toLowerCase()} and ${dimensionLabel(report.columnDimension).toLowerCase()}`;
  if (report.ticketCount === 0) return 'No application arrived in this range.';
  if (report.isSuppressed) {
    return `${noun(report.ticketCount, 'application', 'applications')} in this range: fewer than ${report.minimumSampleSize}, so the split by ${by} is withheld.`;
  }
  const parts = [`${noun(report.ticketCount, 'application', 'applications')} arrived in this range, split by ${by}`];
  const top = topCell(report);
  if (top) parts.push(`the most in ${top.row}, ${top.column} (${top.count})`);
  if (report.withheldCellCount > 0) {
    parts.push(`${noun(report.withheldCellCount, 'cell is', 'cells are')} withheld because ${report.withheldCellCount === 1 ? 'it holds' : 'they hold'} fewer than ${report.minimumSampleSize}`);
  }
  return `${parts.join('; ')}.`;
}

/** Things the grid cannot say by itself. */
export function crossTabNotes(report: CrossTabReportModel): string[] {
  const notes: string[] = [];
  if (report.isSuppressed) return notes;
  if (report.withheldCellCount > 0) {
    notes.push(
      `A cell with fewer than ${report.minimumSampleSize} applications prints "<${report.minimumSampleSize}" instead of the number, so a few people cannot be picked out. Row and column totals under ${report.minimumSampleSize} are withheld too. A withheld cell can still be worked out by subtracting the visible cells from a row total; the total of all applications is always shown.`,
    );
  }
  const folded = [...report.rows, ...report.columns].filter((h) => h.key === '~other~');
  if (folded.length > 0) {
    notes.push(`Only the ${report.maxHeaders - 1} biggest values of a side are listed; the rest are added together as "${folded[0].name}".`);
  }
  return notes;
}
