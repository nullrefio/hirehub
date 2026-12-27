import { DemandReportModel } from '../../../api/models/demand-report-model';
import { OpeningsFlowReportModel } from '../../../api/models/openings-flow-report-model';
import { shortDate } from '../../../shared/components/charts/chart-scale';
import { HeatGridInput } from '../../../shared/components/charts/heat-grid-model';
import { UsMapLayout, buildCountMap } from '../../../shared/components/us-state-map/us-state-map-model';
import { FlowPointInput } from '../../../shared/components/charts/openings-flow-chart-model';
import { JOB_FILTER_NO_SPECIALTY, JOB_FILTER_UNKNOWN_STATE, JobFilter } from '../../../shared/utils/job-filter';
import { addDays } from '../flow/date-range';

/**
 * Chunk 55d "Demand" tab: the pure mapping from the two reports to what the heat grid, the chart and the tables show (no Angular, no DOM), so it is unit tested on its own.
 */

/** Lengths of the openings-flow chart the page offers, in weeks. */
export const DEMAND_WEEK_PRESETS = [13, 26, 52] as const;
export type DemandWeeks = (typeof DEMAND_WEEK_PRESETS)[number];
export const DEMAND_DEFAULT_WEEKS: DemandWeeks = 26;

/**
 * Chunk 53c: the US map beside the grid and the table (`shared/components/us-state-map`, a tile-grid map: one equal tile per state, shaded by open openings and printing the number). The grid stays the default view. This switch
 * is kept as the one place that can hide the map toggle again.
 */
export const DEMAND_MAP_TOGGLE_AVAILABLE = true;

/** The Monday on or before a yyyy-MM-dd day (weeks run Monday to Sunday, like the API). */
export function mondayOf(iso: string): string {
  const [y, m, d] = iso.split('-').map(Number);
  const day = new Date(Date.UTC(y, m - 1, d)).getUTCDay(); // 0 = Sunday
  return addDays(iso, -((day + 6) % 7));
}

/** The range that holds `weeks` whole weeks ending with the week of `today` (the API widens `from` back to its Monday, so this lands on one). */
export function weeksRange(today: string, weeks: number): { from: string; to: string } {
  return { from: addDays(mondayOf(today), -7 * (weeks - 1)), to: today };
}

const noun = (count: number, one: string, many: string) => `${count} ${count === 1 ? one : many}`;

// ------------------------------------------------------------------------------------------------------------------------------ heat grid

export function buildHeatInput(report: DemandReportModel): HeatGridInput {
  return {
    rows: report.rows.map((r) => ({ key: r.key, label: r.name, total: r.openOpenings, catchAll: r.isUnspecified })),
    columns: report.columns.map((c) => ({ key: c.key, label: c.name, total: c.openOpenings, catchAll: c.isUnknown })),
    cells: report.cells.map((c) => ({ rowKey: c.rowKey, columnKey: c.columnKey, value: c.openOpenings, secondary: c.jobCount })),
    unit: ['open opening', 'open openings'],
    secondaryUnit: ['job', 'jobs'],
  };
}

/** One sentence: how much is open, where most of it is, and how much could not be placed in a state. */
export function describeDemand(report: DemandReportModel): string {
  if (report.openOpeningCount === 0) return 'There are no open openings right now.';

  const topRow = report.rows.find((r) => !r.isUnspecified) ?? report.rows[0];
  const topColumn = report.columns.find((c) => !c.isUnknown);
  const unknown = report.columns.find((c) => c.isUnknown);

  const count = report.openOpeningCount;
  let text = `There ${count === 1 ? 'is' : 'are'} ${noun(count, 'open opening', 'open openings')} across ${noun(report.openJobCount, 'open job', 'open jobs')}`;
  if (topRow) text += `, the most in ${topRow.name} (${topRow.openOpenings})`;
  if (topColumn) text += ` and in ${topColumn.name} (${topColumn.openOpenings})`;
  if (unknown) text += `; ${unknown.openOpenings} ${unknown.openOpenings === 1 ? 'is' : 'are'} in jobs whose location has no recognisable US state`;
  return text + '.';
}

/** Open openings per state code (the Unknown column left out), for the US map (Chunk 53c). */
export function stateTotals(report: DemandReportModel): Record<string, number> {
  const totals: Record<string, number> = {};
  for (const column of report.columns) {
    if (!column.isUnknown) totals[column.key] = column.openOpenings;
  }
  return totals;
}

/** The demand map: a tile per state shaded by its open openings (the Unknown column is not a state, so it is not drawn). A state with openings opens the job list. */
export function buildDemandMap(report: DemandReportModel): UsMapLayout {
  return buildCountMap(stateTotals(report), { unit: ['open opening', 'open openings'], selectable: true });
}

/** The job-list filter for a state on the map: open jobs in that state, any specialty. */
export function jobFilterForState(code: string): JobFilter {
  return { openOnly: true, specialty: null, state: code };
}

export interface DemandTableRow {
  key: string;
  rowKey: string;
  columnKey: string;
  specialty: string;
  state: string;
  openings: number;
  jobs: number;
}

/** The non-empty cells as a flat list, biggest first, then by specialty and state: the table alternative to the grid. */
export function buildDemandTable(report: DemandReportModel): DemandTableRow[] {
  const rows = new Map(report.rows.map((r) => [r.key, r]));
  const columns = new Map(report.columns.map((c) => [c.key, c]));
  return report.cells
    .map((cell) => ({
      key: `${cell.rowKey}\u0000${cell.columnKey}`,
      rowKey: cell.rowKey,
      columnKey: cell.columnKey,
      specialty: rows.get(cell.rowKey)?.name ?? cell.rowKey,
      state: columns.get(cell.columnKey)?.name ?? cell.columnKey,
      openings: cell.openOpenings,
      jobs: cell.jobCount,
    }))
    .sort((a, b) => b.openings - a.openings || a.specialty.localeCompare(b.specialty) || a.state.localeCompare(b.state));
}

/** The job-list filter for a cell: open jobs of that specialty in that state. A catch-all row or column becomes the filter's "none" and "unknown" values. */
export function jobFilterFor(report: DemandReportModel, rowKey: string, columnKey: string): JobFilter {
  const row = report.rows.find((r) => r.key === rowKey);
  const column = report.columns.find((c) => c.key === columnKey);
  return {
    openOnly: true,
    specialty: row?.isUnspecified ? JOB_FILTER_NO_SPECIALTY : (row?.key ?? rowKey),
    state: column?.isUnknown ? JOB_FILTER_UNKNOWN_STATE : (column?.key ?? columnKey),
  };
}

// ------------------------------------------------------------------------------------------------------------------------------ openings flow

export function buildFlowPoints(report: OpeningsFlowReportModel): FlowPointInput[] {
  return report.weeks.map((w) => ({ label: w.weekStart, opened: w.openedCount, filled: w.filledCount, backlog: w.openBacklog, partial: w.isPartial, meanAge: w.meanOpenAgeDays ?? null }));
}

/** One sentence: the span, how many opened and were filled, and what the open backlog did. */
export function describeFlow(report: OpeningsFlowReportModel): string {
  const weeks = report.weeks;
  if (weeks.length === 0) return 'There are no weeks in this range.';

  const first = weeks[0];
  const last = weeks[weeks.length - 1];
  const start = report.startingBacklog;
  const end = last.openBacklog;
  const outcome = end > start ? `so the open backlog grew from ${start} to ${end}` : end < start ? `so the open backlog shrank from ${start} to ${end}` : `so the open backlog stayed at ${end}`;
  const unfilled = report.totalClosedUnfilled > 0 ? ` (${report.totalClosedUnfilled} more closed without a hire)` : '';

  const aged = weeks.filter((w) => w.meanOpenAgeDays !== null && w.meanOpenAgeDays !== undefined);
  const age =
    aged.length > 0
      ? ` The average age of the openings still open was ${aged[aged.length - 1].meanOpenAgeDays} days in the latest week${aged.length > 1 ? `, against ${aged[0].meanOpenAgeDays} days in the first` : ''}.`
      : '';

  return `In the ${noun(weeks.length, 'week', 'weeks')} from ${shortDate(first.weekStart)}, ${noun(report.totalOpened, 'opening', 'openings')} opened and ${report.totalFilled} ${report.totalFilled === 1 ? 'was' : 'were'} filled${unfilled}, ${outcome}.${age}`;
}

/** Things the chart cannot show by itself: the week still running, and reopened openings. */
export function flowNotes(report: OpeningsFlowReportModel): string[] {
  const notes: string[] = [];
  if (report.weeks.some((w) => w.isPartial)) {
    notes.push('The latest week is not over, so its opened and filled counts are still growing (its markers are hollow).');
  }
  if (report.reopenedCount > 0) {
    notes.push(
      `${noun(report.reopenedCount, 'opening was', 'openings were')} closed and opened again. Each is counted once, in the week it was last opened, and its earlier close is not counted, because only the latest open and close dates are kept.`,
    );
  }
  return notes;
}

export interface FlowTableRow {
  weekStart: string;
  opened: number;
  filled: number;
  closedUnfilled: number;
  backlog: number;
  /** Opened minus filled: positive means the backlog grew from new work. */
  gap: number;
  /** Mean age in days of the openings still open that week; null when none were open. */
  meanAge: number | null;
  partial: boolean;
}

export function buildFlowTable(report: OpeningsFlowReportModel): FlowTableRow[] {
  return report.weeks.map((w) => ({ weekStart: w.weekStart, opened: w.openedCount, filled: w.filledCount, closedUnfilled: w.closedUnfilledCount, backlog: w.openBacklog, gap: w.openedCount - w.filledCount, meanAge: w.meanOpenAgeDays ?? null, partial: w.isPartial }));
}
