import { niceCountScale, shortDate } from './chart-scale';

/**
 * Chunk 55d: the pure layout behind the "openings opened vs filled" chart (no Angular, no DOM), so it is unit tested on its own. Three series over weeks: openings opened (solid line, circles), filled (dashed line, squares)
 * and the open backlog (dotted line, diamonds). The first two share the left axis (openings per week); the backlog is a stock, not a weekly flow, so it has its own axis on the right, labelled as such. The space between
 * opened and filled is shaded: one hatch where more opened than were filled (the backlog is growing), another where more were filled (it is shrinking). Line style, marker shape and a direct label name every series, so
 * colour is never the only cue.
 */

export const FLOW_WIDTH = 720;
export const FLOW_HEIGHT = 320;
export const FLOW_MARGIN = { top: 16, right: 130, bottom: 40, left: 44 };

const plotWidth = FLOW_WIDTH - FLOW_MARGIN.left - FLOW_MARGIN.right;
const plotHeight = FLOW_HEIGHT - FLOW_MARGIN.top - FLOW_MARGIN.bottom;

export type FlowSeriesKey = 'opened' | 'filled' | 'backlog';

export interface FlowPointInput {
  /** The Monday the week starts on, yyyy-MM-dd. */
  label: string;
  opened: number;
  filled: number;
  /** Open at the end of the week. */
  backlog: number;
  /** The week has not finished, so opened and filled are still growing. */
  partial: boolean;
  /** Chunk 63b: mean age in days of the openings still open that week; null or absent when none were open. */
  meanAge?: number | null;
}

export interface FlowPoint extends FlowPointInput {
  index: number;
  x: number;
  yOpened: number;
  yFilled: number;
  yBacklog: number;
}

export interface FlowTick {
  value: number;
  y: number;
}

export interface FlowXTick {
  index: number;
  x: number;
  text: string;
}

export interface FlowGap {
  kind: 'growing' | 'shrinking';
  path: string;
}

export interface FlowLabel {
  key: FlowSeriesKey;
  text: string;
  /** The label's own y (spread so labels do not overlap). */
  y: number;
  /** Where the series actually ends, to draw a leader from. */
  lineY: number;
}

export interface FlowLayout {
  isEmpty: boolean;
  points: FlowPoint[];
  leftTicks: FlowTick[];
  rightTicks: FlowTick[];
  xTicks: FlowXTick[];
  openedPath: string;
  filledPath: string;
  backlogPath: string;
  gaps: FlowGap[];
  labels: FlowLabel[];
  /** Draw a marker on every n-th point (and the last). */
  markerEvery: number;
  plotLeft: number;
  plotRight: number;
  plotTop: number;
  plotBottom: number;
}

export const AGE_HEIGHT = 170;
export const AGE_MARGIN = { top: 16, right: FLOW_MARGIN.right, bottom: 28, left: FLOW_MARGIN.left };
const agePlotHeight = AGE_HEIGHT - AGE_MARGIN.top - AGE_MARGIN.bottom;

export interface AgePoint {
  index: number;
  x: number;
  /** Null when no openings were open that week: the line breaks there rather than dropping to zero. */
  y: number | null;
  value: number | null;
}

export interface AgeLayout {
  /** False when no week has a mean age, so the panel is left out. */
  hasData: boolean;
  points: AgePoint[];
  /** One path per unbroken run of weeks; a run of one week is a short tick so it still shows. */
  path: string;
  ticks: FlowTick[];
  xTicks: FlowXTick[];
  label: { text: string; y: number } | null;
  plotLeft: number;
  plotRight: number;
  plotTop: number;
  plotBottom: number;
}

/** Chunk 63b: the mean-age panel under the openings chart, on the same x positions as the main chart so the cursor lines up. */
export function layoutOpenAge(input: FlowPointInput[]): AgeLayout {
  const count = input.length;
  const values = input.map((p) => (p.meanAge === null || p.meanAge === undefined ? null : p.meanAge));
  const scale = niceCountScale(Math.max(0, ...values.map((v) => v ?? 0)));
  const yAge = (v: number) => AGE_MARGIN.top + agePlotHeight - (v / scale.top) * agePlotHeight;
  const points: AgePoint[] = values.map((value, index) => ({ index, x: xForIndex(index, count), value, y: value === null ? null : yAge(value) }));

  const runs: AgePoint[][] = [];
  let run: AgePoint[] = [];
  for (const p of points) {
    if (p.y === null) {
      if (run.length) runs.push(run);
      run = [];
    } else run.push(p);
  }
  if (run.length) runs.push(run);
  const path = runs
    .map((r) => (r.length === 1 ? `M${fmt(r[0].x - 10)},${fmt(r[0].y!)}L${fmt(r[0].x + 10)},${fmt(r[0].y!)}` : 'M' + r.map((p) => `${fmt(p.x)},${fmt(p.y!)}`).join('L')))
    .join('');

  const last = [...points].reverse().find((p) => p.y !== null);
  return {
    hasData: values.some((v) => v !== null),
    points,
    path,
    ticks: scale.ticks.map((value) => ({ value, y: yAge(value) })),
    xTicks: weekTickIndexes(count).map((index) => ({ index, x: xForIndex(index, count), text: shortDate(input[index].label) })),
    label: last ? { text: `Mean age ${last.value} days`, y: last.y! } : null,
    plotLeft: AGE_MARGIN.left,
    plotRight: FLOW_WIDTH - AGE_MARGIN.right,
    plotTop: AGE_MARGIN.top,
    plotBottom: AGE_MARGIN.top + agePlotHeight,
  };
}

const fmt = (n: number) => Math.round(n * 10) / 10;

export function xForIndex(index: number, count: number): number {
  return FLOW_MARGIN.left + (count <= 1 ? plotWidth / 2 : (index / (count - 1)) * plotWidth);
}

function yFor(value: number, top: number): number {
  return FLOW_MARGIN.top + plotHeight - (value / top) * plotHeight;
}

/** Labels at or near the same height pushed apart so none overlaps, keeping their order and staying inside [min, max]. */
export function spreadLabels(ys: number[], minGap: number, min: number, max: number): number[] {
  const order = ys.map((y, i) => ({ y, i })).sort((a, b) => a.y - b.y || a.i - b.i);
  const placed: number[] = [];
  order.forEach((item, k) => {
    placed.push(k === 0 ? Math.max(min, item.y) : Math.max(item.y, placed[k - 1] + minGap));
  });
  // If the stack ran past the bottom, pull it back up.
  const overflow = placed.length ? placed[placed.length - 1] - max : 0;
  if (overflow > 0) {
    for (let k = placed.length - 1; k >= 0; k--) {
      const limit = k === placed.length - 1 ? max : placed[k + 1] - minGap;
      placed[k] = Math.min(placed[k], limit);
    }
    for (let k = 0; k < placed.length; k++) placed[k] = Math.max(placed[k], min + k * minGap);
  }
  const result = new Array<number>(ys.length);
  order.forEach((item, k) => (result[item.i] = placed[k]));
  return result;
}

function linePath(points: FlowPoint[], y: (p: FlowPoint) => number): string {
  if (points.length === 0) return '';
  if (points.length === 1) {
    const p = points[0];
    return `M${fmt(p.x - 10)},${fmt(y(p))}L${fmt(p.x + 10)},${fmt(y(p))}`;
  }
  return 'M' + points.map((p) => `${fmt(p.x)},${fmt(y(p))}`).join('L');
}

/**
 * The shaded space between the opened and filled lines, split at every place the lines cross so each piece is exactly between them. Returns at most two paths: where opened is above filled ("growing") and where filled is above
 * opened ("shrinking"). Weeks where the two are equal add nothing.
 */
export function gapAreas(points: FlowPoint[]): FlowGap[] {
  const growing: string[] = [];
  const shrinking: string[] = [];
  const poly = (coords: [number, number][]) => 'M' + coords.map(([x, y]) => `${fmt(x)},${fmt(y)}`).join('L') + 'Z';

  for (let i = 0; i + 1 < points.length; i++) {
    const a = points[i];
    const b = points[i + 1];
    const d0 = a.opened - a.filled;
    const d1 = b.opened - b.filled;
    if (d0 === 0 && d1 === 0) continue;

    if (d0 * d1 < 0) {
      // The lines cross inside this week-to-week stretch: two triangles meeting at the crossing.
      const t = d0 / (d0 - d1);
      const cx = a.x + t * (b.x - a.x);
      const cy = a.yOpened + t * (b.yOpened - a.yOpened);
      (d0 > 0 ? growing : shrinking).push(poly([[a.x, a.yOpened], [cx, cy], [a.x, a.yFilled]]));
      (d1 > 0 ? growing : shrinking).push(poly([[cx, cy], [b.x, b.yOpened], [b.x, b.yFilled]]));
    } else {
      (d0 + d1 > 0 ? growing : shrinking).push(poly([[a.x, a.yOpened], [b.x, b.yOpened], [b.x, b.yFilled], [a.x, a.yFilled]]));
    }
  }

  const gaps: FlowGap[] = [];
  if (growing.length) gaps.push({ kind: 'growing', path: growing.join('') });
  if (shrinking.length) gaps.push({ kind: 'shrinking', path: shrinking.join('') });
  return gaps;
}

/** Roughly `count` evenly spaced x-axis tick indexes (always first and last). */
export function weekTickIndexes(weeks: number, count = 6): number[] {
  if (weeks <= 0) return [];
  if (weeks <= 1) return [0];
  const picks = new Set<number>();
  for (let i = 0; i < count; i++) picks.add(Math.round((i / (count - 1)) * (weeks - 1)));
  return [...picks].sort((a, b) => a - b);
}

/** Index of the week nearest to an x position in viewBox units. */
export function nearestWeekIndex(x: number, weeks: number): number {
  if (weeks <= 1) return 0;
  const ratio = (x - FLOW_MARGIN.left) / plotWidth;
  return Math.min(weeks - 1, Math.max(0, Math.round(ratio * (weeks - 1))));
}

export function layoutOpeningsFlow(input: FlowPointInput[]): FlowLayout {
  const count = input.length;
  const left = niceCountScale(Math.max(0, ...input.map((p) => Math.max(p.opened, p.filled))));
  const right = niceCountScale(Math.max(0, ...input.map((p) => p.backlog)));

  const points: FlowPoint[] = input.map((p, index) => ({
    ...p,
    index,
    x: xForIndex(index, count),
    yOpened: yFor(p.opened, left.top),
    yFilled: yFor(p.filled, left.top),
    yBacklog: yFor(p.backlog, right.top),
  }));

  const last = points[points.length - 1];
  const gap = 15;
  const labelYs = last
    ? spreadLabels([last.yOpened, last.yFilled, last.yBacklog], gap, FLOW_MARGIN.top + 4, FLOW_MARGIN.top + plotHeight)
    : [];
  const labels: FlowLabel[] = last
    ? [
        { key: 'opened', text: `Opened ${last.opened}`, y: labelYs[0], lineY: last.yOpened },
        { key: 'filled', text: `Filled ${last.filled}`, y: labelYs[1], lineY: last.yFilled },
        { key: 'backlog', text: `Open backlog ${last.backlog}`, y: labelYs[2], lineY: last.yBacklog },
      ]
    : [];

  return {
    isEmpty: count === 0,
    points,
    leftTicks: left.ticks.map((value) => ({ value, y: yFor(value, left.top) })),
    rightTicks: right.ticks.map((value) => ({ value, y: yFor(value, right.top) })),
    xTicks: weekTickIndexes(count).map((index) => ({ index, x: xForIndex(index, count), text: shortDate(input[index].label) })),
    openedPath: linePath(points, (p) => p.yOpened),
    filledPath: linePath(points, (p) => p.yFilled),
    backlogPath: linePath(points, (p) => p.yBacklog),
    gaps: gapAreas(points),
    labels,
    markerEvery: count <= 27 ? 1 : Math.ceil(count / 13),
    plotLeft: FLOW_MARGIN.left,
    plotRight: FLOW_WIDTH - FLOW_MARGIN.right,
    plotTop: FLOW_MARGIN.top,
    plotBottom: FLOW_MARGIN.top + plotHeight,
  };
}

/** What the readout says for one week, also the marker's accessible name. */
export function weekReadout(point: FlowPointInput): string {
  const tail = point.partial ? ' This week is not over yet, so opened and filled are still growing.' : '';
  const gap = point.opened - point.filled;
  const gapText = gap === 0 ? 'opened and filled were level' : gap > 0 ? `${gap} more opened than filled` : `${-gap} more filled than opened`;
  const age = point.meanAge === null || point.meanAge === undefined ? '' : ` Open openings averaged ${point.meanAge} days old.`;
  return `Week of ${shortDate(point.label)}: ${point.opened} opened, ${point.filled} filled (${gapText}), ${point.backlog} open at the end of the week.${age}${tail}`;
}
