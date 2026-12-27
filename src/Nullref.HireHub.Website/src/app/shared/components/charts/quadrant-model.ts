import { niceScale } from './chart-scale';

/**
 * Chunk 65b: the pure layout of the quadrant (bubble) chart: a point is a labelled bubble whose x is the effort, whose y is the reward and whose area is a size; two dashed dividers cut the plot into four named
 * quadrants. The dividers are values given by the caller (the median of the plotted values); a point exactly on a divider counts as HIGH on that axis (at or above), so the rule is one function used by the chart,
 * the data table and the tests. No Angular, no DOM.
 */

export const QUADRANT_WIDTH = 720;
export const QUADRANT_HEIGHT = 420;
const MARGIN = { top: 28, right: 20, bottom: 52, left: 64 };
const MAX_RADIUS = 20;
const MIN_RADIUS = 4;

/** Where a quadrant sits: y up is more reward, x right is more effort. */
export type QuadrantKey = 'topLeft' | 'topRight' | 'bottomLeft' | 'bottomRight';
/** A mark shape per quadrant, so the quadrant is never told by colour alone. */
export type QuadrantShape = 'circle' | 'square' | 'diamond' | 'triangle';

export const QUADRANT_SHAPE: Record<QuadrantKey, QuadrantShape> = { topLeft: 'circle', topRight: 'square', bottomLeft: 'diamond', bottomRight: 'triangle' };
export const QUADRANT_SERIES: Record<QuadrantKey, number> = { topLeft: 3, topRight: 1, bottomLeft: 4, bottomRight: 2 };

export type QuadrantNames = Record<QuadrantKey, string>;

export interface QuadrantPointInput {
  id: string;
  label: string;
  x: number;
  y: number;
  /** Drives the bubble area (radius is proportional to the square root). */
  size: number;
  /** Where Enter on the bubble goes; null for a point that is not a link. */
  href?: string | null;
  /** The words a screen reader gets for the bubble; the quadrant name is added by the layout. */
  detail?: string;
}

export interface QuadrantOptions {
  points: readonly QuadrantPointInput[];
  xDivider: number;
  yDivider: number;
  names: QuadrantNames;
  xTitle: string;
  yTitle: string;
  /** Prints an axis or divider value ("3.2", "$2,300"). */
  formatX: (value: number) => string;
  formatY: (value: number) => string;
  /** The divider captions, e.g. "Median 3.2 submittals per start". */
  xDividerLabel: string;
  yDividerLabel: string;
}

export interface QuadrantBubble {
  /** Position in x order (the keyboard order). */
  index: number;
  id: string;
  label: string;
  quadrant: QuadrantKey;
  quadrantName: string;
  shape: QuadrantShape;
  series: number;
  cx: number;
  cy: number;
  r: number;
  path: string;
  href: string | null;
  readout: string;
}

export interface QuadrantTick {
  value: number;
  pos: number;
  text: string;
}

export interface QuadrantLayout {
  isEmpty: boolean;
  width: number;
  height: number;
  plotLeft: number;
  plotRight: number;
  plotTop: number;
  plotBottom: number;
  xTicks: QuadrantTick[];
  yTicks: QuadrantTick[];
  xDividerX: number;
  yDividerY: number;
  xDividerLabel: string;
  yDividerLabel: string;
  xTitle: string;
  yTitle: string;
  bubbles: QuadrantBubble[];
  corners: { key: QuadrantKey; name: string; x: number; y: number; anchor: 'start' | 'end'; count: number; shape: QuadrantShape; series: number }[];
}

/** The median of a list (an even count averages the middle two); null for an empty list. */
export function median(values: readonly number[]): number | null {
  if (values.length === 0) return null;
  const s = [...values].sort((a, b) => a - b);
  const mid = Math.floor(s.length / 2);
  return s.length % 2 === 1 ? s[mid] : (s[mid - 1] + s[mid]) / 2;
}

/** The quadrant of a point. A value equal to a divider is HIGH (at or above the median) on that axis. */
export function quadrantOf(x: number, y: number, xDivider: number, yDivider: number): QuadrantKey {
  const highEffort = x >= xDivider;
  const highReward = y >= yDivider;
  if (highReward) return highEffort ? 'topRight' : 'topLeft';
  return highEffort ? 'bottomRight' : 'bottomLeft';
}

/** A closed path centred on (cx, cy) whose area is that of a circle of radius r, so shapes of one size read as equal. */
export function shapePath(shape: QuadrantShape, cx: number, cy: number, r: number): string {
  const f = (n: number) => Math.round(n * 100) / 100;
  switch (shape) {
    case 'square': {
      const h = r * 0.886; // a square with the circle's area
      return `M${f(cx - h)} ${f(cy - h)}H${f(cx + h)}V${f(cy + h)}H${f(cx - h)}Z`;
    }
    case 'diamond': {
      const h = r * 1.25;
      return `M${f(cx)} ${f(cy - h)}L${f(cx + h)} ${f(cy)}L${f(cx)} ${f(cy + h)}L${f(cx - h)} ${f(cy)}Z`;
    }
    case 'triangle': {
      const h = r * 1.35;
      return `M${f(cx)} ${f(cy - h)}L${f(cx + h)} ${f(cy + h * 0.75)}L${f(cx - h)} ${f(cy + h * 0.75)}Z`;
    }
    default:
      return `M${f(cx - r)} ${f(cy)}a${f(r)} ${f(r)} 0 1 0 ${f(2 * r)} 0a${f(r)} ${f(r)} 0 1 0 ${f(-2 * r)} 0Z`;
  }
}

export function bubbleRadius(size: number, maxSize: number): number {
  if (!(size > 0) || !(maxSize > 0)) return MIN_RADIUS;
  return Math.max(MIN_RADIUS, MAX_RADIUS * Math.sqrt(size / maxSize));
}

export function emptyQuadrant(options: Pick<QuadrantOptions, 'xTitle' | 'yTitle' | 'xDividerLabel' | 'yDividerLabel'>): QuadrantLayout {
  return {
    isEmpty: true, width: QUADRANT_WIDTH, height: QUADRANT_HEIGHT, plotLeft: MARGIN.left, plotRight: QUADRANT_WIDTH - MARGIN.right, plotTop: MARGIN.top, plotBottom: QUADRANT_HEIGHT - MARGIN.bottom,
    xTicks: [], yTicks: [], xDividerX: 0, yDividerY: 0, xDividerLabel: options.xDividerLabel, yDividerLabel: options.yDividerLabel, xTitle: options.xTitle, yTitle: options.yTitle, bubbles: [], corners: [],
  };
}

/** Lays the points out on linear scales that start at zero; bubbles come back in x order (ties by y, then label) so the arrow keys have a stable order. */
export function buildQuadrantLayout(options: QuadrantOptions): QuadrantLayout {
  const { points, xDivider, yDivider } = options;
  if (points.length === 0) return emptyQuadrant(options);
  const plotLeft = MARGIN.left;
  const plotRight = QUADRANT_WIDTH - MARGIN.right;
  const plotTop = MARGIN.top;
  const plotBottom = QUADRANT_HEIGHT - MARGIN.bottom;
  const xs = niceScale(Math.max(...points.map((p) => p.x), xDivider));
  const ys = niceScale(Math.max(...points.map((p) => p.y), yDivider));
  const px = (v: number) => Math.round((plotLeft + (v / xs.top) * (plotRight - plotLeft)) * 100) / 100;
  const py = (v: number) => Math.round((plotBottom - (v / ys.top) * (plotBottom - plotTop)) * 100) / 100;
  const maxSize = Math.max(...points.map((p) => p.size), 0);

  const sorted = [...points].sort((a, b) => a.x - b.x || b.y - a.y || a.label.localeCompare(b.label));
  const counts: Record<QuadrantKey, number> = { topLeft: 0, topRight: 0, bottomLeft: 0, bottomRight: 0 };
  const bubbles = sorted.map((p, index): QuadrantBubble => {
    const quadrant = quadrantOf(p.x, p.y, xDivider, yDivider);
    counts[quadrant]++;
    const shape = QUADRANT_SHAPE[quadrant];
    const r = bubbleRadius(p.size, maxSize);
    const cx = px(p.x);
    const cy = py(p.y);
    return {
      index, id: p.id, label: p.label, quadrant, quadrantName: options.names[quadrant], shape, series: QUADRANT_SERIES[quadrant], cx, cy, r, path: shapePath(shape, cx, cy, r), href: p.href ?? null,
      readout: `${p.label}: ${options.names[quadrant]}${p.detail ? `. ${p.detail}` : ''}${p.href ? '. Press Enter to open.' : ''}`,
    };
  });

  const cornerY = { top: plotTop + 14, bottom: plotBottom - 8 };
  return {
    isEmpty: false, width: QUADRANT_WIDTH, height: QUADRANT_HEIGHT, plotLeft, plotRight, plotTop, plotBottom,
    xTicks: xs.ticks.map((value) => ({ value, pos: px(value), text: options.formatX(value) })),
    yTicks: ys.ticks.map((value) => ({ value, pos: py(value), text: options.formatY(value) })),
    xDividerX: px(xDivider), yDividerY: py(yDivider), xDividerLabel: options.xDividerLabel, yDividerLabel: options.yDividerLabel, xTitle: options.xTitle, yTitle: options.yTitle, bubbles,
    corners: [
      { key: 'topLeft', name: options.names.topLeft, x: plotLeft + 8, y: cornerY.top, anchor: 'start', count: counts.topLeft, shape: QUADRANT_SHAPE.topLeft, series: QUADRANT_SERIES.topLeft },
      { key: 'topRight', name: options.names.topRight, x: plotRight - 8, y: cornerY.top, anchor: 'end', count: counts.topRight, shape: QUADRANT_SHAPE.topRight, series: QUADRANT_SERIES.topRight },
      { key: 'bottomLeft', name: options.names.bottomLeft, x: plotLeft + 8, y: cornerY.bottom, anchor: 'start', count: counts.bottomLeft, shape: QUADRANT_SHAPE.bottomLeft, series: QUADRANT_SERIES.bottomLeft },
      { key: 'bottomRight', name: options.names.bottomRight, x: plotRight - 8, y: cornerY.bottom, anchor: 'end', count: counts.bottomRight, shape: QUADRANT_SHAPE.bottomRight, series: QUADRANT_SERIES.bottomRight },
    ],
  };
}
