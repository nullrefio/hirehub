/**
 * Chunk 62c: the layout of a goal line (a dashed reference line with a text label) shared by the hand-rolled SVG charts: the stage time chart (stage TargetDays), the My Desk sparklines and the Team funnel (recruiter targets, 62b).
 * Pure functions: no Angular, no DOM, no clock. A goal line is never the only signal: it is dashed (a line style, not a colour), it carries a text label, and `text` is a full sentence for the chart's summary, accessible name or data table.
 */

export type GoalOrientation = 'horizontal' | 'vertical';

export interface GoalLine {
  orientation: GoalOrientation;
  /** The value on the chart's own axis ("10 submittals a week", "3 days"). */
  value: number;
  /** The text drawn beside the line: "Target 3 d". Gets " (off the scale)" when the line had to be pinned to the edge. */
  label: string;
  /** True when the value lies outside the plot and the line was pinned to its edge; the label says so. */
  offScale: boolean;
  /** False when the chart prints the label itself (a funnel bar prints it with its count) or in a caption (a sparkline). */
  showLabel: boolean;
  x1: number;
  y1: number;
  x2: number;
  y2: number;
  labelX: number;
  labelY: number;
  anchor: 'start' | 'middle' | 'end';
}

/** A usable goal: a finite number above zero. Anything else (no target, 0 = "no target", NaN) draws nothing. */
export function isGoalValue(value: number | null | undefined): value is number {
  return typeof value === 'number' && Number.isFinite(value) && value > 0;
}

/** The top of an axis that has to hold the data and the goal: a line above the highest value must still be on the chart. */
export function scaleMaxWithGoal(max: number, goal: number | null | undefined): number {
  return isGoalValue(goal) ? Math.max(max, goal) : max;
}

const round = (n: number): number => Math.round(n * 100) / 100;
const clamp = (n: number, low: number, high: number): number => Math.min(high, Math.max(low, n));
const OFF_SCALE = ' (off the scale)';

export interface HorizontalGoalOptions {
  value: number | null | undefined;
  label: string;
  /** Maps a value to its y in the SVG. */
  toY: (value: number) => number;
  left: number;
  right: number;
  /** The plot's top and bottom y, used to keep the line (and its label) on the chart. */
  top: number;
  bottom: number;
  /** Which end the label sits at; default the right end. */
  align?: 'start' | 'end';
  /** Above or below the line; 'auto' (default) is above unless that would leave the plot. */
  side?: 'above' | 'below' | 'auto';
  showLabel?: boolean;
}

/** A horizontal goal line across the plot (a value on the y axis). Null when there is no usable goal. */
export function horizontalGoalLine(o: HorizontalGoalOptions): GoalLine | null {
  if (!isGoalValue(o.value)) return null;
  const raw = o.toY(o.value);
  const y = clamp(Number.isFinite(raw) ? raw : o.bottom, Math.min(o.top, o.bottom), Math.max(o.top, o.bottom));
  const offScale = !Number.isFinite(raw) || Math.abs(y - raw) > 0.01;
  const align = o.align ?? 'end';
  const side = o.side === 'auto' || o.side === undefined ? (y - 5 < o.top + 8 ? 'below' : 'above') : o.side;
  return {
    orientation: 'horizontal',
    value: o.value,
    label: offScale ? o.label + OFF_SCALE : o.label,
    offScale,
    showLabel: o.showLabel !== false,
    x1: round(o.left),
    x2: round(o.right),
    y1: round(y),
    y2: round(y),
    labelX: round(align === 'end' ? o.right : o.left + 4),
    labelY: round(side === 'above' ? y - 5 : y + 13),
    anchor: align,
  };
}

export interface VerticalGoalOptions {
  value: number | null | undefined;
  label: string;
  /** Maps a value to its x in the SVG. */
  toX: (value: number) => number;
  left: number;
  right: number;
  /** The extent of the line. */
  top: number;
  bottom: number;
  showLabel?: boolean;
}

/** A vertical goal line (a value on the x axis), for a horizontal bar chart. The label sits above the top end, centred. */
export function verticalGoalLine(o: VerticalGoalOptions): GoalLine | null {
  if (!isGoalValue(o.value)) return null;
  const raw = o.toX(o.value);
  const x = clamp(Number.isFinite(raw) ? raw : o.right, Math.min(o.left, o.right), Math.max(o.left, o.right));
  const offScale = !Number.isFinite(raw) || Math.abs(x - raw) > 0.01;
  return {
    orientation: 'vertical',
    value: o.value,
    label: offScale ? o.label + OFF_SCALE : o.label,
    offScale,
    showLabel: o.showLabel !== false,
    x1: round(x),
    x2: round(x),
    y1: round(o.top),
    y2: round(o.bottom),
    labelX: round(x),
    labelY: round(o.top - 3),
    anchor: 'middle',
  };
}

/** A count goal as written: whole numbers plain, halves and the like with up to two decimals ("42.86"). */
export function goalNumber(n: number): string {
  return Number.isInteger(n) ? String(n) : String(Math.round(n * 100) / 100);
}

/** The caption that names a dashed line in words: `Dashed line: target 10 a week`. */
export function goalKeyText(label: string): string {
  return `Dashed line: ${label}`;
}
