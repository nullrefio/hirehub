import { StageDurationsReportModel } from '../../../api/models/stage-durations-report-model';
import { StageFlowReportModel } from '../../../api/models/stage-flow-report-model';
import { niceScale, shortDate } from '../../../shared/components/charts/chart-scale';
import { GoalLine, horizontalGoalLine } from '../../../shared/components/charts/goal-line-model';

// Moved to shared/components/charts/chart-scale.ts in Chunk 53b; re-exported so existing imports keep working.
export { niceScale, shortDate };

/**
 * Chunk 52f: the pure data mapping behind the two flow charts (no Angular, no DOM), so it is unit tested on its own.
 * The components only lay out what these functions return.
 */

/** Categorical colour slots (`--chart-series-1..8` in styles.scss). A stage keeps the slot of its position in the pipeline. */
export const CHART_SLOTS = 8;

/** Chart plot box in viewBox units; the SVG scales to its container. */
export const CHART_WIDTH = 720;
export const CHART_HEIGHT = 300;
export const MARGIN = { top: 12, right: 16, bottom: 28, left: 40 };

export interface FlowBand {
  key: string;
  name: string;
  /** 1..8, the colour slot; also printed in the legend as the band's position so colour is never the only identity. */
  slot: number;
  /** More stages than colour slots: the later stages are folded into one "other stages" band. */
  folded: boolean;
  counts: number[];
  /** Cumulative top and bottom edge per day, in tickets, for the stack. */
  lower: number[];
  upper: number[];
}

export interface FlowChartModel {
  dates: string[];
  bands: FlowBand[];
  /** Tickets in the pipeline per day (all bands). */
  totals: number[];
  yMax: number;
  yTicks: number[];
}

/** Null when there is nothing to draw: no report, a suppressed one (small N) or no days. */
export function buildFlowChart(report: StageFlowReportModel | null | undefined): FlowChartModel | null {
  if (!report || report.isSuppressed || !report.days?.length || !report.stages?.length) return null;

  const stages = [...report.stages].sort((a, b) => (a.ordinal ?? 0) - (b.ordinal ?? 0));
  const order = report.stages.map((s) => s.stageId);
  // Counts are aligned with the stage order the server sent, which is pipeline order.
  const indexOf = (id: string | undefined) => order.indexOf(id);

  const dayCounts = report.days.map((d) => d.counts ?? []);
  const bands: FlowBand[] = [];
  const direct = stages.length > CHART_SLOTS ? CHART_SLOTS - 1 : stages.length;

  stages.slice(0, direct).forEach((stage, i) => {
    const at = indexOf(stage.stageId);
    bands.push({
      key: stage.stageId ?? String(i),
      name: stage.stageName ?? 'Stage',
      slot: i + 1,
      folded: false,
      counts: dayCounts.map((c) => c[at] ?? 0),
      lower: [],
      upper: [],
    });
  });

  if (stages.length > direct) {
    const rest = stages.slice(direct).map((s) => indexOf(s.stageId));
    bands.push({
      key: 'other',
      name: `Other stages (${stages.length - direct})`,
      slot: CHART_SLOTS,
      folded: true,
      counts: dayCounts.map((c) => rest.reduce((sum, at) => sum + (c[at] ?? 0), 0)),
      lower: [],
      upper: [],
    });
  }

  const totals = dayCounts.map((_, d) => bands.reduce((sum, b) => sum + b.counts[d], 0));
  // Stack in pipeline order: the first stage sits at the bottom.
  bands.forEach((band, bi) => {
    band.lower = band.counts.map((_, d) => bands.slice(0, bi).reduce((sum, b) => sum + b.counts[d], 0));
    band.upper = band.counts.map((c, d) => band.lower[d] + c);
  });

  const { top, ticks } = niceScale(Math.max(0, ...totals));
  return { dates: report.days.map((d) => d.date ?? ''), bands, totals, yMax: top, yTicks: ticks };
}

const plotWidth = CHART_WIDTH - MARGIN.left - MARGIN.right;
const plotHeight = CHART_HEIGHT - MARGIN.top - MARGIN.bottom;

export function xForIndex(index: number, count: number): number {
  return MARGIN.left + (count <= 1 ? plotWidth / 2 : (index / (count - 1)) * plotWidth);
}

export function yForValue(value: number, yMax: number): number {
  return MARGIN.top + plotHeight - (value / yMax) * plotHeight;
}

const fmt = (n: number) => Math.round(n * 10) / 10;

/** SVG path for one band: along its upper edge left to right, back along its lower edge. A single day is drawn as a slim column. */
export function bandPath(band: FlowBand, model: FlowChartModel): string {
  const n = band.counts.length;
  if (n === 1) {
    const x = xForIndex(0, 1);
    const half = 12;
    const y1 = yForValue(band.upper[0], model.yMax);
    const y0 = yForValue(band.lower[0], model.yMax);
    return `M${fmt(x - half)},${fmt(y1)}L${fmt(x + half)},${fmt(y1)}L${fmt(x + half)},${fmt(y0)}L${fmt(x - half)},${fmt(y0)}Z`;
  }
  const up = band.upper.map((v, i) => `${fmt(xForIndex(i, n))},${fmt(yForValue(v, model.yMax))}`);
  const down = band.lower.map((v, i) => `${fmt(xForIndex(i, n))},${fmt(yForValue(v, model.yMax))}`).reverse();
  return `M${up.join('L')}L${down.join('L')}Z`;
}

/** Roughly `count` evenly spaced x-axis tick indexes (always first and last). */
export function xTickIndexes(days: number, count = 5): number[] {
  if (days <= 1) return [0];
  const picks = new Set<number>();
  for (let i = 0; i < count; i++) picks.add(Math.round((i / (count - 1)) * (days - 1)));
  return [...picks].sort((a, b) => a - b);
}

/** Index of the day nearest to an x position in viewBox units. */
export function nearestDayIndex(x: number, days: number): number {
  if (days <= 1) return 0;
  const ratio = (x - MARGIN.left) / plotWidth;
  return Math.min(days - 1, Math.max(0, Math.round(ratio * (days - 1))));
}

/** One sentence for the SVG's accessible description: the range, the total and the latest count in each stage. */
export function describeFlow(model: FlowChartModel, jobTitle: string): string {
  const last = model.dates.length - 1;
  const parts = model.bands.map((b) => `${b.name} ${b.counts[last]}`).join(', ');
  return `Cumulative flow for ${jobTitle}, ${shortDate(model.dates[0])} to ${shortDate(model.dates[last])}. `
    + `Tickets per stage on the last day: ${parts}. Total ${model.totals[last]}. The data table below lists every day.`;
}

// ---------------------------------------------------------------------------------------------------------------- stage time

export interface DurationPoint {
  ticketId: string;
  exitDate: string;
  days: number;
  rolling: number | null;
  /** Longer than the stage's target: drawn as a diamond (shape), not only in another colour. */
  overTarget: boolean;
  x: number;
  y: number;
}

export interface DurationChartModel {
  points: DurationPoint[];
  yMax: number;
  yTicks: number[];
  from: string;
  to: string;
  averageY: number | null;
  targetY: number | null;
  /** Chunk 62c: the stage's TargetDays as the shared dashed goal line with its label; null for a stage without a target. */
  targetGoal: GoalLine | null;
  rollingPath: string;
  averageDays: number | null;
  targetDays: number | null;
}

function dayNumber(iso: string): number {
  const [y, m, d] = iso.split('-').map(Number);
  return Math.floor(Date.UTC(y, (m || 1) - 1, d || 1) / 86400000);
}

/** Null when there is nothing to draw: no report, a suppressed one (small N) or no points. */
export function buildDurationChart(report: StageDurationsReportModel | null | undefined): DurationChartModel | null {
  if (!report || report.isSuppressed || !report.points?.length || !report.from || !report.to) return null;

  const target = report.targetDays ?? null;
  const average = report.averageDays ?? null;
  const highest = Math.max(...report.points.map((p) => p.daysInStage ?? 0), target ?? 0, average ?? 0);
  const { top, ticks } = niceScale(highest);

  const start = dayNumber(report.from);
  const span = Math.max(1, dayNumber(report.to) - start);
  const xFor = (iso: string) => MARGIN.left + ((dayNumber(iso) - start) / span) * plotWidth;

  const points: DurationPoint[] = report.points.map((p) => ({
    ticketId: p.ticketId ?? '',
    exitDate: p.exitDate ?? '',
    days: p.daysInStage ?? 0,
    rolling: p.rollingAverageDays ?? null,
    overTarget: target !== null && (p.daysInStage ?? 0) > target,
    x: xFor(p.exitDate ?? report.from!),
    y: yForValue(p.daysInStage ?? 0, top),
  }));

  const rolling = points.filter((p) => p.rolling !== null).map((p) => `${fmt(p.x)},${fmt(yForValue(p.rolling as number, top))}`);

  return {
    points,
    yMax: top,
    yTicks: ticks,
    from: report.from,
    to: report.to,
    averageY: average === null ? null : yForValue(average, top),
    targetY: target === null ? null : yForValue(target, top),
    targetGoal: horizontalGoalLine({
      value: target,
      label: `Target ${target} d`,
      toY: (v) => yForValue(v, top),
      left: MARGIN.left,
      right: CHART_WIDTH - MARGIN.right,
      top: MARGIN.top,
      bottom: MARGIN.top + plotHeight,
      side: 'below',
    }),
    rollingPath: rolling.length >= 2 ? `M${rolling.join('L')}` : '',
    averageDays: average,
    targetDays: target,
  };
}

/** Index of the point nearest (by distance on the plot) to a pointer position, so a dot never has to be hit dead-centre. */
export function nearestPointIndex(points: DurationPoint[], x: number, y: number): number {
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

export function describeDurations(model: DurationChartModel, stageName: string, jobTitle: string): string {
  const parts = [`${model.points.length} completed stays in ${stageName} for ${jobTitle}, ${shortDate(model.from)} to ${shortDate(model.to)}.`];
  if (model.averageDays !== null) parts.push(`Average ${model.averageDays.toFixed(1)} days.`);
  if (model.targetDays !== null) {
    parts.push(`Target ${model.targetDays} days; ${model.points.filter((p) => p.overTarget).length} stays were over it.`);
  }
  parts.push('The data table below lists every stay.');
  return parts.join(' ');
}
