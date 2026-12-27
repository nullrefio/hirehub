import { SourceYieldReportModel } from '../../../api/models/source-yield-report-model';
import { SourceYieldSourceModel } from '../../../api/models/source-yield-source-model';
import { SourceYieldStageConstants } from '../../../api/models/source-yield-stage-constants';
import { shortDate } from '../../../shared/components/charts/chart-scale';
import { SankeyInput, SankeyPattern, formatShare } from '../../../shared/components/charts/sankey-model';
import { addDays, rangeLength } from '../flow/date-range';

/**
 * Chunk 55c: the pure part of the "Source yield" tab: turns the API report into the Sankey input, the table rows and the one-sentence summary. No Angular, no DOM, so it is unit tested on its own.
 */

/** Longest range the API accepts (the server answers 422 beyond it). */
export const YIELD_MAX_RANGE_DAYS = 366;
export const YIELD_DEFAULT_RANGE_DAYS = 90;

/** null when the range may be requested, otherwise the sentence to show instead of calling the API. */
export function validateYieldRange(from: string, to: string): string | null {
  if (!from || !to) return 'Choose both a start and an end date.';
  if (from > to) return 'The start date must not be after the end date.';
  if (rangeLength(from, to) > YIELD_MAX_RANGE_DAYS) return `Choose at most ${YIELD_MAX_RANGE_DAYS} days.`;
  return null;
}

/** The first and last day of the trailing `days` days ending on `to`. */
export function trailingRange(to: string, days: number): { from: string; to: string } {
  return { from: addDays(to, -(days - 1)), to };
}

/**
 * Colour token and fill pattern of each outcome. Every outcome has its own colour AND texture, and is also named beside its bar, so the diagram never relies on colour alone. The colours are the chart tokens
 * of styles.scss (--chart-series-N): a red for the rejections, green for the placements.
 */
export const OUTCOME_STYLE: Record<SourceYieldStageConstants, { slot: number; pattern: SankeyPattern }> = {
  [SourceYieldStageConstants.RejectedEarly]: { slot: 8, pattern: 'cross' },
  [SourceYieldStageConstants.AwaitingScreen]: { slot: 4, pattern: 'dots' },
  [SourceYieldStageConstants.Screened]: { slot: 1, pattern: 'solid' },
  [SourceYieldStageConstants.Submitted]: { slot: 7, pattern: 'stripes' },
  [SourceYieldStageConstants.Interviewed]: { slot: 2, pattern: 'dots' },
  [SourceYieldStageConstants.Offered]: { slot: 5, pattern: 'stripes' },
  [SourceYieldStageConstants.Placed]: { slot: 3, pattern: 'solid' },
};

/** The key of a source in the diagram: the client's id for a job board (two boards with one name stay apart), otherwise its name. */
export function sourceKey(source: SourceYieldSourceModel): string {
  return source.integrationClientId ? `client:${source.integrationClientId}` : `source:${source.name}`;
}

/** Sources drawn in the diagram: those the server did not reduce to their N (a source below the minimum sample size has no per-stage counts to draw). */
export function chartedSources(report: SourceYieldReportModel): SourceYieldSourceModel[] {
  return report.sources.filter((s) => !s.isSuppressed && s.stageCounts.length > 0);
}

export function buildYieldInput(report: SourceYieldReportModel): SankeyInput {
  const charted = chartedSources(report);
  return {
    left: charted.map((s) => ({ key: sourceKey(s), label: s.name, slot: 1, pattern: 'solid' as const })),
    right: report.stages.map((st) => ({ key: st.stage, label: st.name, slot: OUTCOME_STYLE[st.stage]?.slot ?? 1, pattern: OUTCOME_STYLE[st.stage]?.pattern ?? 'solid' })),
    links: charted.flatMap((s) => report.stages.map((st, i) => ({ source: sourceKey(s), target: st.stage, value: s.stageCounts[i] ?? 0 }))),
  };
}

export interface YieldRow {
  key: string;
  name: string;
  isIntegrationClient: boolean;
  tickets: number;
  /** Fewer tickets than the minimum sample size: only N is shown, never counts or rates. */
  suppressed: boolean;
  /** Tickets per outcome in the order of the report's stages; null when suppressed. */
  counts: number[] | null;
  placed: number | null;
  rate: number | null;
}

export function buildYieldRows(report: SourceYieldReportModel): YieldRow[] {
  return report.sources.map((s) => ({
    key: sourceKey(s),
    name: s.name,
    isIntegrationClient: s.isIntegrationClient,
    tickets: s.ticketCount,
    suppressed: s.isSuppressed,
    counts: s.isSuppressed ? null : s.stageCounts,
    placed: s.isSuppressed ? null : (s.placedCount ?? 0),
    rate: s.isSuppressed ? null : (s.placementRate ?? null),
  }));
}

/** "22.2%" or a dash when there is no rate (the source is too small). */
export function rateText(rate: number | null | undefined): string {
  return rate === null || rate === undefined ? '—' : formatShare(rate);
}

const plural = (n: number, one: string, many: string) => `${n} ${n === 1 ? one : many}`;

/**
 * One sentence saying what the diagram shows (the 52f pattern): who sends the most, and who places best among the sources big enough to judge. The text states counts as well as rates, and never
 * names a rate for a source below the minimum sample size.
 */
export function describeYield(report: SourceYieldReportModel): string {
  const range = `${shortDate(report.from)} to ${shortDate(report.to)}`;
  const scope = report.specialty ? ` for ${report.specialty}` : '';
  if (report.ticketCount === 0) {
    return `No tickets applied between ${range}${scope}.`;
  }

  const charted = chartedSources(report);
  const head = `${plural(report.ticketCount, 'ticket', 'tickets')} applied between ${range}${scope}`;
  if (charted.length === 0) {
    return `${head}, but no source has the ${report.minimumSampleSize} tickets it takes to show where they ended up.`;
  }

  const biggest = charted.reduce((a, b) => (b.ticketCount > a.ticketCount ? b : a));
  const best = charted.reduce((a, b) => {
    const ra = a.placementRate ?? 0;
    const rb = b.placementRate ?? 0;
    return rb > ra || (rb === ra && b.ticketCount > a.ticketCount) ? b : a;
  });
  const placedText = (s: SourceYieldSourceModel) => `${s.placedCount ?? 0} of ${s.ticketCount} placed, ${rateText(s.placementRate)}`;

  if ((best.placementRate ?? 0) === 0) {
    return `${head}: none of the sources big enough to judge has a placement yet, and ${biggest.name} sends the most (${biggest.ticketCount}).`;
  }

  if (best === biggest) {
    return `${head}: ${best.name} sends the most tickets (${best.ticketCount}) and has the highest placement rate (${placedText(best)}).`;
  }

  return `${head}: ${best.name} has the highest placement rate (${placedText(best)}), while ${biggest.name} sends the most tickets (${biggest.ticketCount}; ${placedText(biggest)}).`;
}
