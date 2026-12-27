import { TimeToFillChartReportModel } from '../../../api/models/time-to-fill-chart-report-model';
import { niceScale, shortDate } from '../../../shared/components/charts/chart-scale';
import { addDays, isoDay, rangeLength } from '../flow/date-range';

/**
 * Chunk 63c: the pure data mapping behind the time-to-fill control chart (no Angular, no DOM), so it is unit tested on its own. One dot per hire: x is the hire day, y is the days from the application (circle) or from the submittal to the
 * client (square) to the hire. A hollow, heavier ring marks an outlier. The rolling average (line) and the plus/minus one standard deviation band are drawn over the last 10 hires that are on show, so hiding the outliers also takes them out of
 * the line and the band; the server's own rolling figures (all hires) are in the CSV.
 */

export const TTF_MAX_RANGE_DAYS = 366;
export const TTF_DEFAULT_RANGE_DAYS = 180;

export const TTF_WIDTH = 720;
export const TTF_HEIGHT = 340;
export const TTF_MARGIN = { top: 14, right: 16, bottom: 30, left: 44 };

const plotWidth = TTF_WIDTH - TTF_MARGIN.left - TTF_MARGIN.right;
const plotHeight = TTF_HEIGHT - TTF_MARGIN.top - TTF_MARGIN.bottom;
const fmt = (n: number) => Math.round(n * 10) / 10;

export function ttfDefaultRange(now = new Date()): { from: string; to: string } {
  const to = isoDay(now);
  return { from: addDays(to, -(TTF_DEFAULT_RANGE_DAYS - 1)), to };
}

/** null when the range may be requested, otherwise the sentence to show instead of calling the API. */
export function ttfValidateRange(from: string, to: string): string | null {
  if (!from || !to) return 'Choose both a start and an end date.';
  if (from > to) return 'The start date must not be after the end date.';
  if (rangeLength(from, to) > TTF_MAX_RANGE_DAYS) return `Choose at most ${TTF_MAX_RANGE_DAYS} days.`;
  return null;
}

export interface TtfPoint {
  ticketId: string;
  hireDate: string;
  days: number;
  basis: 'Applied' | 'Submitted';
  isOutlier: boolean;
  /** Rolling average and standard deviation over the points on show; null for the first window - 1. */
  rolling: number | null;
  sd: number | null;
  x: number;
  y: number;
}

export interface TtfModel {
  points: TtfPoint[];
  yMax: number;
  yTicks: number[];
  from: string;
  to: string;
  window: number;
  /** The rolling average line; empty until there are two windowed points. */
  rollingPath: string;
  /** The plus/minus one standard deviation band around it; empty when the line is. */
  bandPath: string;
  /** Mean and sample sd of the points on show. */
  averageDays: number | null;
  sdDays: number | null;
  hiddenOutliers: number;
  outlierCount: number;
  submittedCount: number;
}

function dayNumber(iso: string): number {
  const [y, m, d] = iso.split('-').map(Number);
  return Math.floor(Date.UTC(y, (m || 1) - 1, d || 1) / 86400000);
}

export function sampleSd(values: number[]): number {
  if (values.length < 2) return 0;
  const mean = values.reduce((a, b) => a + b, 0) / values.length;
  return Math.sqrt(values.reduce((a, b) => a + (b - mean) ** 2, 0) / (values.length - 1));
}

/** The mean and sample standard deviation of each value and the window - 1 before it; null while fewer than window values exist. Same definition as the server. */
export function rollingStats(values: number[], window: number): ({ mean: number; sd: number } | null)[] {
  return values.map((_, i) => {
    if (i + 1 < window) return null;
    const slice = values.slice(i + 1 - window, i + 1);
    return { mean: slice.reduce((a, b) => a + b, 0) / window, sd: sampleSd(slice) };
  });
}

export function ttfY(value: number, yMax: number): number {
  return TTF_MARGIN.top + plotHeight - (value / yMax) * plotHeight;
}

/** Null when there is nothing to draw: no report, a suppressed one (small N) or nothing left after the outliers are hidden. */
export function buildTimeToFillChart(report: TimeToFillChartReportModel | null | undefined, showOutliers: boolean): TtfModel | null {
  if (!report || report.isSuppressed || !report.points?.length) return null;

  const shown = showOutliers ? report.points : report.points.filter((p) => !p.isOutlier);
  if (shown.length === 0) return null;

  const window = report.rollingWindow || 10;
  const days = shown.map((p) => p.days);
  const stats = rollingStats(days, window);
  const highest = Math.max(...days, ...stats.map((s) => (s ? s.mean + s.sd : 0)));
  const { top, ticks } = niceScale(highest);

  const start = dayNumber(report.from);
  const span = Math.max(1, dayNumber(report.to) - start);
  const xFor = (iso: string) => TTF_MARGIN.left + ((dayNumber(iso) - start) / span) * plotWidth;

  const points: TtfPoint[] = shown.map((p, i) => ({
    ticketId: p.ticketId,
    hireDate: p.hireDate,
    days: p.days,
    basis: p.basis === 'Submitted' ? 'Submitted' : 'Applied',
    isOutlier: p.isOutlier,
    rolling: stats[i]?.mean ?? null,
    sd: stats[i]?.sd ?? null,
    x: xFor(p.hireDate),
    y: ttfY(p.days, top),
  }));

  const windowed = points.filter((p) => p.rolling !== null);
  const line = windowed.map((p) => `${fmt(p.x)},${fmt(ttfY(p.rolling as number, top))}`);
  const upper = windowed.map((p) => `${fmt(p.x)},${fmt(ttfY((p.rolling as number) + (p.sd as number), top))}`);
  const lower = windowed.map((p) => `${fmt(p.x)},${fmt(ttfY(Math.max(0, (p.rolling as number) - (p.sd as number)), top))}`).reverse();
  const hasLine = windowed.length >= 2;

  return {
    points,
    yMax: top,
    yTicks: ticks,
    from: report.from,
    to: report.to,
    window,
    rollingPath: hasLine ? `M${line.join('L')}` : '',
    bandPath: hasLine ? `M${upper.join('L')}L${lower.join('L')}Z` : '',
    averageDays: days.reduce((a, b) => a + b, 0) / days.length,
    sdDays: sampleSd(days),
    hiddenOutliers: report.points.length - shown.length,
    outlierCount: report.outlierCount,
    submittedCount: shown.filter((p) => p.basis === 'Submitted').length,
  };
}

/** Index of the point nearest (by distance on the plot) to a pointer position, so a dot never has to be hit dead-centre. */
export function nearestTtfIndex(points: TtfPoint[], x: number, y: number): number {
  let best = -1;
  let bestDistance = Number.POSITIVE_INFINITY;
  points.forEach((p, i) => {
    const d = (p.x - x) ** 2 + (p.y - y) ** 2;
    if (d < bestDistance) {
      bestDistance = d;
      best = i;
    }
  });
  return best;
}

const plural = (n: number, one: string, many: string) => `${n} ${n === 1 ? one : many}`;

/** One sentence plus the facts a reader of the chart would pick out: the count, the range, the mean and spread, the latest rolling average, the outliers, and which clock was used. */
export function describeTimeToFill(model: TtfModel): string {
  const parts = [
    `${plural(model.points.length, 'hire', 'hires')} between ${shortDate(model.from)} and ${shortDate(model.to)} took ${model.averageDays?.toFixed(1)} days on average, give or take ${model.sdDays?.toFixed(1)} (one standard deviation).`,
  ];
  const latest = [...model.points].reverse().find((p) => p.rolling !== null);
  if (latest) parts.push(`The average of the last ${model.window} hires shown is ${latest.rolling?.toFixed(1)} days.`);
  if (model.hiddenOutliers > 0) parts.push(`${plural(model.hiddenOutliers, 'outlier is', 'outliers are')} hidden and left out of the line and the band.`);
  else if (model.outlierCount > 0) parts.push(`${plural(model.outlierCount, 'hire is an outlier', 'hires are outliers')} (hollow rings).`);
  if (model.submittedCount > 0) parts.push(`${plural(model.submittedCount, 'hire is', 'hires are')} counted from the submittal to the client (squares), the others from the application (circles).`);
  parts.push('The data table below lists every hire.');
  return parts.join(' ');
}

export interface TtfTableRow {
  ticketId: string;
  hireDate: string;
  days: number;
  basis: string;
  rolling: number | null;
  sd: number | null;
  outlier: boolean;
}

export function buildTtfTable(model: TtfModel): TtfTableRow[] {
  return model.points.map((p) => ({ ticketId: p.ticketId, hireDate: p.hireDate, days: p.days, basis: p.basis === 'Submitted' ? 'Submittal to hire' : 'Application to hire', rolling: p.rolling, sd: p.sd, outlier: p.isOutlier }));
}

/** What the readout says for one hire, also the marker's accessible name. */
export function describeTtfPoint(p: TtfPoint): string {
  const clock = p.basis === 'Submitted' ? 'from the submittal to the client' : 'from the application';
  return `Hired on ${shortDate(p.hireDate)}, ${p.days.toFixed(1)} days ${clock}${p.isOutlier ? ' (an outlier)' : ''}.`;
}
