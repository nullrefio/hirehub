import { SourceRoiReportModel } from '../../../api/models/source-roi-report-model';
import { SourceRoiRowModel } from '../../../api/models/source-roi-row-model';

/**
 * Chunk 69: the pure part of the "Cost per source" card on the Source yield tab: turns the API report into table rows, bar layout and the one-sentence summary. No Angular, no DOM.
 * The server decides every figure (cost per, GP per $1, small-N withholding, money only with ViewRates); nothing here computes a number of its own.
 */

/** The longest month range the API accepts (a 13-month range is a 422). */
export const ROI_MAX_MONTHS = 12;
/** What the table prints for a figure the server withheld because the source has too few applications. */
export const WITHHELD = '<5';
export const DASH = '—';

export type RoiReason = 'withheld' | 'no-spend' | 'mixed-currency' | 'no-starts';

export interface RoiRow {
  key: string;
  name: string;
  isIntegrationClient: boolean;
  applications: number;
  /** Fewer applications than the minimum sample size: counts and cost per figures are withheld, spend is kept. */
  suppressed: boolean;
  submittals: number | null;
  starts: number | null;
  spend: number | null;
  monthsWithSpend: number;
  mixedCurrency: boolean;
  costPerApplication: number | null;
  costPerSubmittal: number | null;
  costPerStart: number | null;
  gpPerDollar: number | null;
  /** Why this source has no bar (null when it has one). */
  reason: RoiReason | null;
}

export function buildRoiRows(report: SourceRoiReportModel): RoiRow[] {
  return report.rows.map((r) => toRow(r, report.canViewMoney));
}

function toRow(r: SourceRoiRowModel, canViewMoney: boolean): RoiRow {
  const row: RoiRow = {
    key: r.sourceKey,
    name: r.name,
    isIntegrationClient: r.isIntegrationClient,
    applications: r.applicationCount,
    suppressed: r.isSuppressed,
    submittals: r.submittalCount ?? null,
    starts: r.startCount ?? null,
    spend: r.spend ?? null,
    monthsWithSpend: r.monthsWithSpend,
    mixedCurrency: r.hasMixedCurrency,
    costPerApplication: r.costPerApplication ?? null,
    costPerSubmittal: r.costPerSubmittal ?? null,
    costPerStart: r.costPerStart ?? null,
    gpPerDollar: r.gpPerDollar ?? null,
    reason: null,
  };
  row.reason = canViewMoney ? reasonWithoutBar(row) : null;
  return row;
}

function reasonWithoutBar(row: RoiRow): RoiReason | null {
  if (row.suppressed) return 'withheld';
  if (row.mixedCurrency) return 'mixed-currency';
  if (row.spend === null) return 'no-spend';
  if (!row.starts) return 'no-starts';
  return row.costPerStart === null ? 'no-spend' : null;
}

/** The sentence shown under the chart for a source that has no bar. */
export function reasonText(reason: RoiReason, minimum: number): string {
  switch (reason) {
    case 'withheld':
      return `fewer than ${minimum} applications`;
    case 'mixed-currency':
      return 'spend in more than one currency';
    case 'no-spend':
      return 'no spend entered';
    case 'no-starts':
      return 'no starts';
  }
}

/** Sources that get a bar: not withheld, with spend and at least one start. Cheapest start first. */
export function chartedRows(rows: readonly RoiRow[]): RoiRow[] {
  return rows
    .filter((r) => !r.reason && !r.suppressed && r.costPerStart !== null)
    .sort((a, b) => (a.costPerStart as number) - (b.costPerStart as number) || a.name.localeCompare(b.name));
}

/** Sources without a bar, with the reason, for the list under the chart. Spend-only sources and withheld ones included. */
export function unchartedRows(rows: readonly RoiRow[]): RoiRow[] {
  return rows.filter((r) => r.reason !== null);
}

/** "$410", "$12.50": whole dollars when there are no cents. */
export function money(value: number | null | undefined, currency: string | null | undefined = 'USD'): string {
  if (value === null || value === undefined) return DASH;
  const code = currency && /^[A-Za-z]{3}$/.test(currency) ? currency.toUpperCase() : 'USD';
  const whole = Math.abs(value - Math.round(value)) < 0.005;
  try {
    return new Intl.NumberFormat('en-US', { style: 'currency', currency: code, minimumFractionDigits: whole ? 0 : 2, maximumFractionDigits: 2 }).format(value);
  } catch {
    return `$${value.toLocaleString('en-US', { minimumFractionDigits: whole ? 0 : 2, maximumFractionDigits: 2 })}`;
  }
}

/** GP per $1 of spend: "$2.40" (always cents), a dash when it cannot be worked out. */
export function gpText(value: number | null | undefined): string {
  return value === null || value === undefined ? DASH : `$${value.toFixed(2)}`;
}

/** A count: the number, or a dash for a figure that is not there. */
export function countText(value: number | null | undefined): string {
  return value === null || value === undefined ? DASH : String(value);
}

const plural = (n: number, one: string, many: string) => `${n} ${n === 1 ? one : many}`;

/** The one-sentence summary. "Northwind Therapy had the lowest cost per start ($410); Harborside Nursing spent $9,600 for 2 starts ($4,800 each)." */
export function describeRoi(report: SourceRoiReportModel): string {
  if (!report.canViewMoney) return 'Spend and cost need the View Rates permission.';
  const rows = buildRoiRows(report);
  const charted = chartedRows(rows);
  const cur = report.currency;
  if (charted.length === 0) {
    const anySpend = rows.some((r) => r.spend !== null && r.spend > 0);
    return anySpend
      ? 'Spend was entered, but no source with enough applications has a start in these months yet, so there is no cost per start to compare.'
      : 'No spend has been entered for these months, so there is no cost per start to compare.';
  }
  const lowest = charted[0];
  const first = `${lowest.name} had the lowest cost per start (${money(lowest.costPerStart, cur)})`;
  if (charted.length === 1) return `${first}; it is the only source with a start and spend.`;
  const highest = charted[charted.length - 1];
  return `${first}; ${highest.name} spent ${money(highest.spend, cur)} for ${plural(highest.starts as number, 'start', 'starts')} (${money(highest.costPerStart, cur)} each).`;
}

/** The accessible name of one bar. */
export function barLabel(row: RoiRow, currency: string | null | undefined, rank: 'lowest' | 'highest' | null): string {
  const tail = rank ? `, the ${rank} cost per start` : '';
  return `${row.name}: ${money(row.costPerStart, currency)} per start, ${money(row.spend, currency)} spent for ${plural(row.starts ?? 0, 'start', 'starts')}${tail}.`;
}

export type RoiPattern = 'solid' | 'stripes' | 'dots';

export interface RoiBar {
  key: string;
  index: number;
  label: string;
  y: number;
  height: number;
  width: number;
  /** Text beside the bar, in words: "$410 per start (lowest)". */
  valueText: string;
  ariaLabel: string;
  slot: number;
  pattern: RoiPattern;
}

export interface RoiBarLayout {
  width: number;
  height: number;
  nameX: number;
  plotLeft: number;
  bars: RoiBar[];
}

const NAME_W = 170;
const PLOT_W = 360;
const VALUE_W = 190;
const ROW_H = 34;
const BAR_H = 18;
const TOP = 6;

/** Horizontal bars of cost per start, one per charted source, longest = most expensive. The cheapest is solid green and the dearest striped red and both say so in words; the rest are dotted. */
export function layoutRoiBars(charted: readonly RoiRow[], currency: string | null | undefined): RoiBarLayout {
  const max = Math.max(...charted.map((r) => r.costPerStart ?? 0), 1);
  const last = charted.length - 1;
  const bars = charted.map((r, i) => {
    const rank = charted.length > 1 && i === 0 ? 'lowest' : charted.length > 1 && i === last ? 'highest' : null;
    const width = Math.max(((r.costPerStart ?? 0) / max) * PLOT_W, 3);
    return {
      key: r.key,
      index: i,
      label: r.name,
      y: TOP + i * ROW_H,
      height: BAR_H,
      width,
      valueText: `${money(r.costPerStart, currency)} per start${rank ? ` (${rank})` : ''}`,
      ariaLabel: barLabel(r, currency, rank),
      slot: rank === 'lowest' ? 3 : rank === 'highest' ? 8 : 1,
      pattern: (rank === 'lowest' ? 'solid' : rank === 'highest' ? 'stripes' : 'dots') as RoiPattern,
    };
  });
  return { width: NAME_W + PLOT_W + VALUE_W, height: TOP * 2 + charted.length * ROW_H, nameX: NAME_W - 8, plotLeft: NAME_W, bars };
}

// --- Months -----------------------------------------------------------------------------------------------------

/** "2026-10" for an ISO day (or month). */
export function monthOf(iso: string): string {
  return iso.slice(0, 7);
}

/** 2026-10 -> "2026-10-01". */
export function monthStart(month: string): string {
  return `${month}-01`;
}

/** 2026-10 -> "2026-10-31". */
export function monthEnd(month: string): string {
  const [y, m] = month.split('-').map(Number);
  const last = new Date(Date.UTC(y, m, 0)).getUTCDate();
  return `${month}-${String(last).padStart(2, '0')}`;
}

/** Whole months from `from` to `to` inclusive (YYYY-MM), 0 when either is not a month. */
export function monthSpan(from: string, to: string): number {
  const f = /^(\d{4})-(\d{2})$/.exec(from);
  const t = /^(\d{4})-(\d{2})$/.exec(to);
  if (!f || !t) return 0;
  return (Number(t[1]) - Number(f[1])) * 12 + (Number(t[2]) - Number(f[2])) + 1;
}

function shiftMonth(month: string, delta: number): string {
  const [y, m] = month.split('-').map(Number);
  const d = new Date(Date.UTC(y, m - 1 + delta, 1));
  return `${d.getUTCFullYear()}-${String(d.getUTCMonth() + 1).padStart(2, '0')}`;
}

/** The months covering a day range, as YYYY-MM; a range longer than the API allows is cut to the last twelve months. */
export function monthsCovering(from: string, to: string): { from: string; to: string } {
  const end = monthOf(to);
  let start = monthOf(from);
  if (monthSpan(start, end) > ROI_MAX_MONTHS) start = shiftMonth(end, -(ROI_MAX_MONTHS - 1));
  return { from: start, to: end };
}

/** null when the months may be requested, otherwise the sentence to show instead of calling the API. */
export function validateRoiMonths(from: string, to: string): string | null {
  if (!/^\d{4}-\d{2}$/.test(from) || !/^\d{4}-\d{2}$/.test(to)) return 'Choose both a first and a last month.';
  if (from > to) return 'The first month must not be after the last month.';
  if (monthSpan(from, to) > ROI_MAX_MONTHS) return `Choose at most ${ROI_MAX_MONTHS} months.`;
  return null;
}
