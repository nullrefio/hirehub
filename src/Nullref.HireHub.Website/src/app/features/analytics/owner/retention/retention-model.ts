import { ClinicianLtvReportModel } from '../../../../api/models/clinician-ltv-report-model';
import { RedeployRateGroupRowModel } from '../../../../api/models/redeploy-rate-group-row-model';
import { RetentionCellModel } from '../../../../api/models/retention-cell-model';
import { RetentionCohortModel } from '../../../../api/models/retention-cohort-model';
import { RetentionCohortReportModel } from '../../../../api/models/retention-cohort-report-model';
import { HeatCellInput, HeatGridInput } from '../../../../shared/components/charts/heat-grid-model';
import { ratePercent, withheldText } from '../fall-offs/fall-offs-model';

/**
 * Chunk 67c: the pure side of the Owner tab's "Retention" section: the cohort triangle (as the input of the heat grid and as a table), the redeploy-rate tile and tables, and the "Top clinicians" table, built from the
 * server's reports (no Angular, no DOM, no clock). Anything the server withheld because fewer than `minimumSampleSize` people stand behind it arrives as `null`; here it is written `<5`, never `0` or blank.
 * A cell that is not in a cohort's `cells` (a month that has not happened yet) stays blank.
 */

export const RETENTION_MONTH_CHOICES = [3, 6, 12, 18, 24] as const;
export const RETENTION_DEFAULT_MONTHS = 12;
export const LTV_TOP_CHOICES = [10, 20, 50, 100] as const;
export const LTV_DEFAULT_TOP = 20;

const MONTH_NAMES = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];

/** "May 2026" from a `YYYY-MM-DD` (read as written). */
export function cohortMonthText(iso: string): string {
  const [y, m] = iso.split('-').map(Number);
  return `${MONTH_NAMES[(m || 1) - 1]} ${y}`;
}

/** "12 Mar 2026" from a `YYYY-MM-DD`. */
export function dayText(iso: string): string {
  const [y, m, d] = iso.split('-').map(Number);
  return `${d} ${MONTH_NAMES[(m || 1) - 1]} ${y}`;
}

const plural = (n: number, one: string, many: string): string => `${n} ${n === 1 ? one : many}`;

/** "May 2026 · 23 clinicians", or "May 2026 · <5" for a withheld cohort. */
export function cohortLabel(cohort: RetentionCohortModel, minimum: number): string {
  const month = cohortMonthText(cohort.cohortMonth);
  const hidden = cohort.isSuppressed || cohort.size === null || cohort.size === undefined;
  return hidden ? `${month} · ${withheldText(minimum)}` : `${month} · ${plural(cohort.size as number, 'clinician', 'clinicians')}`;
}

/** The whole percent a cell shows: 0.784 is 78. */
export function cellPercent(rate: number): number {
  return Math.round(rate * 100);
}

export function monthColumnLabel(offset: number): string {
  return `Month ${offset}`;
}

/** The last month offset any visible cell has, so the grid has no empty columns on the right. */
function lastOffset(report: RetentionCohortReportModel): number {
  let last = 0;
  for (const c of report.cohorts) if (!c.isSuppressed) for (const cell of c.cells) last = Math.max(last, cell.offset);
  return last;
}

function cellAria(label: string, offset: number, cell: RetentionCellModel, size: number | null | undefined): string {
  const of = size === null || size === undefined ? '' : ` of ${size}`;
  const partial = cell.isPartial ? ', to date (the month is not over)' : '';
  return `${label}, ${monthColumnLabel(offset)}: ${cellPercent(cell.rate)}% retained (${plural(cell.retained, 'clinician', 'clinicians')}${of})${partial}.`;
}

/** The input of the heat grid: one row per cohort month, one column per month since the first start. A withheld cohort has no cells; a month that has not happened is not in the input, so it stays blank. */
export function buildRetentionHeatInput(report: RetentionCohortReportModel): HeatGridInput {
  const last = lastOffset(report);
  const columns = Array.from({ length: last + 1 }, (_, i) => ({ key: `m${i}`, label: monthColumnLabel(i), total: 0 }));
  const rows = report.cohorts.map((c) => ({ key: c.cohortMonth, label: cohortLabel(c, report.minimumSampleSize), total: c.size ?? 0 }));
  const cells: HeatCellInput[] = [];
  for (const c of report.cohorts) {
    if (c.isSuppressed) continue;
    const label = cohortLabel(c, report.minimumSampleSize);
    for (const cell of c.cells) {
      cells.push({
        rowKey: c.cohortMonth,
        columnKey: `m${cell.offset}`,
        value: cellPercent(cell.rate),
        secondary: cell.retained,
        text: String(cellPercent(cell.rate)),
        ariaLabel: cellAria(label, cell.offset, cell, c.size),
        selectable: false,
      });
    }
  }
  return {
    rows,
    columns,
    cells,
    unit: ['% retained', '% retained'],
    secondaryUnit: ['clinician', 'clinicians'],
    withheldBelow: report.minimumSampleSize,
    blankMissing: true,
    noTotals: true,
  };
}

export interface RetentionTableRow {
  key: string;
  cohort: string;
  size: string;
  /** One entry per month column: "78% (18)", "78% (18) to date", or '' for a month that has not happened. */
  cells: string[];
}

export function buildRetentionTable(report: RetentionCohortReportModel): { headings: string[]; rows: RetentionTableRow[] } {
  const last = lastOffset(report);
  const headings = Array.from({ length: last + 1 }, (_, i) => monthColumnLabel(i));
  const rows = report.cohorts.map((c) => {
    const byOffset = new Map(c.cells.map((cell) => [cell.offset, cell]));
    const hidden = c.isSuppressed || c.size === null || c.size === undefined;
    return {
      key: c.cohortMonth,
      cohort: cohortMonthText(c.cohortMonth),
      size: hidden ? withheldText(report.minimumSampleSize) : String(c.size),
      cells: headings.map((_, i) => {
        const cell = hidden ? undefined : byOffset.get(i);
        return cell ? `${cellPercent(cell.rate)}% (${cell.retained})${cell.isPartial ? ' to date' : ''}` : '';
      }),
    };
  });
  return { headings, rows };
}

export function describeRetention(report: RetentionCohortReportModel): string {
  const sentence = report.summary?.trim();
  if (sentence) return sentence;
  const shown = report.cohorts.filter((c) => !c.isSuppressed).length;
  return shown === 0
    ? `No cohort has ${report.minimumSampleSize} or more clinicians in the last ${report.months} months, so the retention figures are withheld.`
    : `${plural(shown, 'monthly cohort', 'monthly cohorts')} of clinicians, followed month by month from their first start.`;
}

export function retentionNotes(report: RetentionCohortReportModel): string[] {
  const notes: string[] = [];
  if (report.cohorts.some((c) => c.isSuppressed)) notes.push(`A cohort of fewer than ${report.minimumSampleSize} clinicians is shown as ${withheldText(report.minimumSampleSize)} and has no figures.`);
  if (report.cohorts.some((c) => c.cells.some((cell) => cell.isPartial))) notes.push('A figure marked "to date" is for a month that is not over yet.');
  return notes;
}

// ------------------------------------------------------------------------------------------------------------------------------ redeploy

export interface RedeployTile {
  value: string;
  caption: string;
  note: string | null;
  suppressed: boolean;
}

/** The big number and its words: "41%" and "of ended assignments were followed by another start within 30 days"; `<5` when withheld. */
export function buildRedeployTile(report: RetentionCohortReportModel): RedeployTile {
  const r = report.redeploy;
  const ended = plural(r.ended, 'ended assignment', 'ended assignments');
  if (r.isSuppressed || r.rate === null || r.rate === undefined) {
    return { value: withheldText(report.minimumSampleSize), caption: `of ended assignments were followed by another start within ${report.windowDays} days`, note: `Withheld: fewer than ${report.minimumSampleSize} assignments ended.`, suppressed: true };
  }
  return { value: ratePercent(r.rate), caption: `of ended assignments were followed by another start within ${report.windowDays} days`, note: `${ended}${r.redeployed === null || r.redeployed === undefined ? '' : `, ${r.redeployed} followed by another start`}`, suppressed: false };
}

export interface RedeployTableRow {
  key: string;
  label: string;
  ended: string;
  redeployed: string;
  rate: string;
}

export function buildRedeployRows(rows: RedeployRateGroupRowModel[], minimum: number): RedeployTableRow[] {
  return rows.map((g, i) => {
    const hidden = g.isSuppressed || g.rate === null || g.rate === undefined;
    return {
      key: g.key ?? `row-${i}`,
      label: g.label,
      ended: hidden ? withheldText(minimum) : String(g.ended),
      redeployed: hidden || g.redeployed === null || g.redeployed === undefined ? withheldText(minimum) : String(g.redeployed),
      rate: hidden ? withheldText(minimum) : ratePercent(g.rate),
    };
  });
}

// ------------------------------------------------------------------------------------------------------------------------------ lifetime GP

export interface LtvTableRow {
  key: string;
  candidateId: string | null;
  name: string;
  assignments: number;
  weeks: number;
  firstStart: string;
  lastEnd: string;
  grossProfit: string;
  unrated: boolean;
}

const money = (n: number): string => `$${Math.round(n).toLocaleString('en-US')}`;

export function buildLtvRows(report: ClinicianLtvReportModel): LtvTableRow[] {
  return report.rows.map((r, i) => ({
    key: r.candidateId ?? `row-${i}`,
    candidateId: r.candidateId ?? null,
    name: r.name,
    assignments: r.assignments,
    weeks: r.weeksWorked,
    firstStart: dayText(r.firstStart),
    lastEnd: dayText(r.lastEnd),
    grossProfit: report.canViewRates && r.grossProfit !== null && r.grossProfit !== undefined ? money(r.grossProfit) : '',
    unrated: r.hasUnratedAssignments,
  }));
}

export function ltvTitle(report: ClinicianLtvReportModel): string {
  return report.canViewRates ? 'Top clinicians by lifetime GP' : 'Top clinicians by weeks on assignment';
}

export function describeLtv(report: ClinicianLtvReportModel): string {
  const sentence = report.summary?.trim();
  if (sentence) return sentence;
  return report.rows.length === 0 ? 'No clinician has worked an assignment yet.' : `${plural(report.rows.length, 'clinician', 'clinicians')} listed, ${report.canViewRates ? 'highest lifetime gross profit first' : 'most weeks on assignment first'}.`;
}
