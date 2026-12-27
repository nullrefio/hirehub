import { SpreadReportModel } from '../../../api/models/spread-report-model';
import { SpreadRowModel } from '../../../api/models/spread-row-model';
import { StackedBarCategory, StackedBarModel, StackedBarSeries, buildStackedBars } from '../../../shared/components/charts/stacked-bar-model';
import { addDays } from '../flow/date-range';

/**
 * Chunk 62a: the pure part of the "Spread" tab (gross profit roll-up): turns the API report into the stacked bar model, the table rows and the one-sentence summary. No Angular, no DOM.
 * The server withholds the money of a group with fewer than the minimum number of assignments, and sends nothing at all without ViewRates, so nothing here computes a figure of its own.
 */

export type SpreadGroupBy = 'client' | 'facility' | 'recruiter';
export const SPREAD_GROUPS: { id: SpreadGroupBy; label: string }[] = [
  { id: 'client', label: 'Client' },
  { id: 'facility', label: 'Facility' },
  { id: 'recruiter', label: 'Recruiter' },
];
export const SPREAD_DEFAULT_GROUP: SpreadGroupBy = 'client';

/** The trailing ranges on offer, in days (the server allows 366). */
export const SPREAD_PRESETS = [30, 90, 180] as const;
export type SpreadPreset = (typeof SPREAD_PRESETS)[number];
export const SPREAD_DEFAULT_PRESET: SpreadPreset = 90;

export function trailingRange(to: string, days: number): { from: string; to: string } {
  return { from: addDays(to, -(days - 1)), to };
}

/** Each band has its own colour AND texture, and is named in the legend, so the chart never relies on colour alone. Thin uses the warning-ish slot with dots, the others differ in pattern too. */
export const BAND_STYLE: StackedBarSeries[] = [
  { key: 'Thin', label: 'Thin', slot: 2, pattern: 'dots' },
  { key: 'Healthy', label: 'Healthy', slot: 4, pattern: 'stripes' },
  { key: 'Strong', label: 'Strong', slot: 3, pattern: 'solid' },
];

export interface SpreadRow {
  key: string;
  name: string;
  unassigned: boolean;
  assignments: number;
  suppressed: boolean;
  spread: number | null;
  spreadPerWeek: number | null;
  marginShare: number | null;
  bandCounts: number[];
}

const plural = (n: number, one: string, many: string) => `${n} ${n === 1 ? one : many}`;

/** Whole dollars; the server rounds to cents but a roll-up of a week does not need them. */
export function dollars(value: number | null | undefined): string {
  if (value === null || value === undefined) return '—';
  return `$${Math.round(value).toLocaleString('en-US')}`;
}

/** "18%" for a 0..1 share of the bill. */
export function shareText(share: number | null | undefined): string {
  return share === null || share === undefined ? '—' : `${Math.round(share * 100)}%`;
}

export function buildSpreadRows(report: SpreadReportModel): SpreadRow[] {
  return report.rows.map((r: SpreadRowModel) => ({
    key: r.key,
    name: r.name,
    unassigned: r.isUnassigned,
    assignments: r.assignmentCount,
    suppressed: r.isSuppressed,
    spread: r.isSuppressed ? null : (r.spread ?? null),
    spreadPerWeek: r.isSuppressed ? null : (r.spreadPerWeek ?? null),
    marginShare: r.isSuppressed ? null : (r.marginShare ?? null),
    bandCounts: r.isSuppressed ? [] : r.bandCounts,
  }));
}

export function bandLabel(report: SpreadReportModel, index: number): string {
  const band = report.bands[index];
  return band ? `${band.name} (${band.description})` : BAND_STYLE[index]?.label ?? '';
}

/** One bar per group that is not withheld: the weekly spread of its assignments in each band, whole dollars. */
export function buildSpreadChart(report: SpreadReportModel): StackedBarModel {
  const categories: StackedBarCategory[] = report.rows
    .filter((r) => !r.isSuppressed)
    .map((r) => {
      const values = BAND_STYLE.map((_s, i) => Math.max(0, Math.round(r.bandSpreadPerWeek[i] ?? 0)));
      return {
        key: r.key,
        label: r.name.length > 14 ? `${r.name.slice(0, 13)}…` : r.name,
        sublabel: plural(r.assignmentCount, 'assignment', 'assignments'),
        values,
        description: `${r.name}: ${BAND_STYLE.map((s, i) => `${s.label} ${dollars(values[i])}`).join(', ')} a week`,
      };
    });
  const series = BAND_STYLE.map((s, i) => ({ ...s, label: report.bands[i]?.name ?? s.label }));
  return buildStackedBars(series, categories);
}

export function describeSpread(report: SpreadReportModel): string {
  if (report.assignmentCount === 0) return 'No assignment with a rate ran in this range.';
  if (report.isSuppressed) {
    return `${plural(report.assignmentCount, 'assignment', 'assignments')} in this range: fewer than ${report.minimumSampleSize}, so the money is withheld.`;
  }
  const thin = report.bandCounts[0] ?? 0;
  const parts = [
    `${plural(report.assignmentCount, 'assignment', 'assignments')} earn ${dollars(report.totalSpreadPerWeek)} a week in spread (${shareText(report.totalMarginShare)} of the bill)`,
    `${plural(thin, 'deal is', 'deals are')} thin, under ${shareText(report.thinBelow)} of the bill`,
  ];
  if (report.assignmentsWithoutRates > 0) parts.push(`${plural(report.assignmentsWithoutRates, 'assignment has', 'assignments have')} no rates recorded and ${report.assignmentsWithoutRates === 1 ? 'is' : 'are'} left out`);
  return `${parts.join('; ')}.`;
}
