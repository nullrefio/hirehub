import { AssignmentCancelledByConstants } from '../../../../api/models/assignment-cancelled-by-constants';
import { FallOffReportModel } from '../../../../api/models/fall-off-report-model';
import { StackedBarCategory, StackedBarModel, StackedBarSeries, buildStackedBars } from '../../../../shared/components/charts/stacked-bar-model';

/**
 * Chunk 67a: the pure side of the Owner tab's "Fall-offs" section: the words, the tile, the stacked bar of who called it off and the three tables, all built from the one `FallOffReportModel` (no Angular, no DOM,
 * no clock). A fall-off is a placement cancelled before it started or ended early; the rate is fall-offs over the placements due to start. Anything the server withheld because fewer than `minimumSampleSize`
 * placements stand behind it arrives as `null`; here it is written `<5` (never `0`, never blank) and a withheld month is a gap in the sparkline.
 */

export type FallOffGroupBy = 'recruiter' | 'client' | 'specialty';

export const FALL_OFF_GROUP_CHOICES: { value: FallOffGroupBy; label: string }[] = [
  { value: 'recruiter', label: 'Recruiter' },
  { value: 'client', label: 'Client' },
  { value: 'specialty', label: 'Specialty' },
];
export const FALL_OFF_DEFAULT_GROUP: FallOffGroupBy = 'recruiter';

/** The party order of the bar chart; a placement closed before the fall-off record, or with no party, is "Unknown" and comes last. */
export const FALL_OFF_PARTIES: { key: string; label: string }[] = [
  { key: AssignmentCancelledByConstants.Clinician, label: 'Clinician' },
  { key: AssignmentCancelledByConstants.Facility, label: 'Facility' },
  { key: AssignmentCancelledByConstants.Agency, label: 'Agency' },
];
export const UNKNOWN_PARTY_KEY = 'Unknown';

export const FALL_OFF_SERIES: StackedBarSeries[] = [
  { key: 'before', label: 'Before the start', slot: 2, pattern: 'stripes' },
  { key: 'after', label: 'During the placement', slot: 1, pattern: 'solid' },
];

const plural = (n: number, one: string, many: string): string => `${n} ${n === 1 ? one : many}`;

/** What a withheld figure is written as: `<5`. */
export function withheldText(minimum: number): string {
  return `<${minimum}`;
}

/** 0.086 is "8.6%", 0 is "0%", 0.1 is "10%": one decimal, no trailing zero. */
export function ratePercent(rate: number | null | undefined): string {
  return rate === null || rate === undefined ? '' : `${Number((rate * 100).toFixed(1))}%`;
}

const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];

/** "Oct 2026" from a `YYYY-MM-DD` month start (read as written, so a time zone never moves it). */
export function monthText(iso: string): string {
  const [y, m] = iso.split('-').map(Number);
  return `${MONTHS[(m || 1) - 1]} ${y}`;
}

/** "1 Nov 2025 to 31 Oct 2026". */
export function rangeText(from: string, to: string): string {
  const day = (iso: string) => {
    const [y, m, d] = iso.split('-').map(Number);
    return `${d} ${MONTHS[(m || 1) - 1]} ${y}`;
  };
  return `${day(from)} to ${day(to)}`;
}

function shown(value: number | null | undefined, minimum: number): string {
  return value === null || value === undefined ? withheldText(minimum) : String(value);
}

// ---------------------------------------------------------------- the tile

export interface FallOffTile {
  value: string;
  caption: string;
  note: string;
  /** The monthly rate in percent, oldest first; `null` is a withheld month (a gap in the line). */
  series: (number | null)[];
  labels: string[];
  seriesSummary: string;
  /** False when every month is withheld, so the sparkline would be nothing but gaps. */
  hasSeries: boolean;
}

export function buildFallOffTile(report: FallOffReportModel): FallOffTile {
  const min = report.minimumSampleSize;
  const series = report.months.map((m) => (m.isSuppressed || m.rate === null || m.rate === undefined ? null : Number((m.rate * 100).toFixed(1))));
  const labels = report.months.map((m) => monthText(m.monthStart));
  const withheldMonths = series.filter((v) => v === null).length;
  const list = report.months.map((m, i) => `${labels[i]} ${series[i] === null ? `${withheldText(min)} (withheld)` : `${series[i]}%`}`).join(', ');
  const seriesSummary = report.months.length === 0 ? 'No months to chart.' : `Fall-off rate by month, oldest first: ${list}.${withheldMonths > 0 ? ` ${plural(withheldMonths, 'month is', 'months are')} left as a gap because fewer than ${min} placements were due to start.` : ''}`;
  const base = { series, labels, seriesSummary, hasSeries: series.some((v) => v !== null) };
  if (report.isSuppressed || report.rate === null || report.rate === undefined) {
    return { ...base, value: String(report.dueToStart), caption: 'placements due to start', note: `Fewer than ${min}, so the rate is withheld.` };
  }
  return { ...base, value: ratePercent(report.rate), caption: 'of placements due to start', note: `${report.fallOffs ?? 0} of ${report.dueToStart} fell off` };
}

// ---------------------------------------------------------------- the sentence and notes

/** The one sentence above the charts: the server's own, with a plain fallback so the section never goes blank. */
export function describeFallOffs(report: FallOffReportModel): string {
  const sentence = report.summary?.trim();
  if (sentence) return sentence;
  if (report.isSuppressed) return `${plural(report.dueToStart, 'placement', 'placements')} due to start: fewer than ${report.minimumSampleSize}, so the fall-off figures are withheld.`;
  return `${report.fallOffs ?? 0} of ${plural(report.dueToStart, 'placement', 'placements')} due to start fell off (${ratePercent(report.rate)}).`;
}

export function fallOffNotes(report: FallOffReportModel): string[] {
  const min = report.minimumSampleSize;
  const notes: string[] = [];
  if (report.isSuppressed) {
    notes.push(`Fewer than ${min} placements were due to start in this range, so the fall-off figures are withheld (shown as ${withheldText(min)}).`);
    return notes;
  }
  const monthsWithheld = report.months.filter((m) => m.isSuppressed).length;
  if (monthsWithheld > 0) notes.push(`${plural(monthsWithheld, 'month has', 'months have')} fewer than ${min} placements due to start, so ${monthsWithheld === 1 ? 'its' : 'their'} rate is withheld and the line has a gap.`);
  const groupsWithheld = report.groups.filter((g) => g.isSuppressed).length;
  if (groupsWithheld > 0) notes.push(`${plural(groupsWithheld, 'row has', 'rows have')} fewer than ${min} placements due to start, so the figures are shown as ${withheldText(min)}.`);
  if (report.byParty.some((p) => p.cancelledBy === null || p.cancelledBy === undefined)) notes.push('Unknown: placements called off before who and why were recorded.');
  return notes;
}

// ---------------------------------------------------------------- who called it off

export interface FallOffPartyChart {
  model: StackedBarModel;
  summary: string;
  /** False when there is nothing to draw (no fall-offs, or the figures are withheld). */
  hasData: boolean;
}

/** The party each `byParty` row belongs to, as a key: the enum value, or "Unknown" for null. */
const partyKey = (cancelledBy: AssignmentCancelledByConstants | null | undefined): string => cancelledBy ?? UNKNOWN_PARTY_KEY;

export function buildFallOffPartyChart(report: FallOffReportModel): FallOffPartyChart {
  const totals = new Map<string, { before: number; after: number }>();
  for (const row of report.byParty) {
    const key = partyKey(row.cancelledBy);
    const t = totals.get(key) ?? { before: 0, after: 0 };
    t.before += row.beforeStart;
    t.after += row.afterStart;
    totals.set(key, t);
  }
  const parties = [...FALL_OFF_PARTIES, ...(totals.has(UNKNOWN_PARTY_KEY) ? [{ key: UNKNOWN_PARTY_KEY, label: 'Unknown' }] : [])];
  const categories: StackedBarCategory[] = parties.map((p) => {
    const t = totals.get(p.key) ?? { before: 0, after: 0 };
    return { key: p.key, label: p.label, values: [t.before, t.after], description: `${p.label} called it off` };
  });
  const model = buildStackedBars(FALL_OFF_SERIES, categories);
  const hasData = !model.isEmpty;
  const summary = report.isSuppressed
    ? `Who called it off is withheld: fewer than ${report.minimumSampleSize} placements were due to start.`
    : hasData
      ? `Who called it off, before the start and during the placement: ${categories.map((c, i) => `${c.label} ${model.totals[i]}`).join(', ')}.`
      : 'No placement fell off in this range.';
  return { model, summary, hasData };
}

export interface FallOffReasonRow {
  key: string;
  partyKey: string;
  party: string;
  reason: string;
  beforeStart: number;
  afterStart: number;
  total: number;
}

/** The party × reason table, optionally only one party's rows (the bar that was pressed). */
export function buildFallOffReasonRows(report: FallOffReportModel, party: string | null = null): FallOffReasonRow[] {
  return report.byParty
    .filter((row) => party === null || partyKey(row.cancelledBy) === party)
    .map((row) => ({
      key: `${partyKey(row.cancelledBy)}:${row.reasonId ?? 'none'}`,
      partyKey: partyKey(row.cancelledBy),
      party: row.label,
      reason: row.reasonName,
      beforeStart: row.beforeStart,
      afterStart: row.afterStart,
      total: row.beforeStart + row.afterStart,
    }));
}

// ---------------------------------------------------------------- the group table

export interface FallOffGroupTableRow {
  key: string;
  label: string;
  dueToStart: number;
  fallOffs: string;
  beforeStart: string;
  afterStart: string;
  rate: string;
  withheld: boolean;
}

export interface FallOffGroupTable {
  /** The first column's heading: Recruiter, Client or Specialty. */
  heading: string;
  rows: FallOffGroupTableRow[];
  total: FallOffGroupTableRow;
}

export function groupHeading(groupBy: string): string {
  return FALL_OFF_GROUP_CHOICES.find((c) => c.value === groupBy)?.label ?? 'Group';
}

export function buildFallOffGroupTable(report: FallOffReportModel): FallOffGroupTable {
  const min = report.minimumSampleSize;
  const w = withheldText(min);
  const rows = report.groups.map((g, i) => {
    const withheld = g.isSuppressed || g.rate === null || g.rate === undefined;
    const fallOffs = g.beforeStart === null || g.beforeStart === undefined || g.afterStart === null || g.afterStart === undefined ? null : g.beforeStart + g.afterStart;
    return {
      key: `${g.key ?? 'none'}:${i}`,
      label: g.label,
      dueToStart: g.dueToStart,
      fallOffs: withheld ? w : shown(fallOffs, min),
      beforeStart: withheld ? w : shown(g.beforeStart, min),
      afterStart: withheld ? w : shown(g.afterStart, min),
      rate: withheld ? w : ratePercent(g.rate),
      withheld,
    };
  });
  const totalWithheld = report.isSuppressed || report.rate === null || report.rate === undefined;
  const total: FallOffGroupTableRow = {
    key: 'total',
    label: 'All placements',
    dueToStart: report.dueToStart,
    fallOffs: totalWithheld ? w : shown(report.fallOffs, min),
    beforeStart: totalWithheld ? w : shown(report.beforeStart, min),
    afterStart: totalWithheld ? w : shown(report.afterStart, min),
    rate: totalWithheld ? w : ratePercent(report.rate),
    withheld: totalWithheld,
  };
  return { heading: groupHeading(report.groupBy), rows, total };
}

// ---------------------------------------------------------------- the monthly table

export interface FallOffMonthRow {
  key: string;
  month: string;
  dueToStart: number;
  fallOffs: string;
  rate: string;
  withheld: boolean;
}

export function buildFallOffMonthRows(report: FallOffReportModel): FallOffMonthRow[] {
  const w = withheldText(report.minimumSampleSize);
  return report.months.map((m) => {
    const withheld = m.isSuppressed || m.rate === null || m.rate === undefined;
    return { key: m.monthStart, month: monthText(m.monthStart), dueToStart: m.dueToStart, fallOffs: withheld ? w : shown(m.fallOffs, report.minimumSampleSize), rate: withheld ? w : ratePercent(m.rate), withheld };
  });
}
