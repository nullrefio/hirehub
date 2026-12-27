import { niceCountScale } from './chart-scale';
import { GoalLine, isGoalValue, verticalGoalLine } from './goal-line-model';

/**
 * Chunk 55b: the pure layout behind the stepped-funnel bar chart (no Angular, no DOM), so it is unit tested on its own. The component only draws what these functions return.
 *
 * One group per row (a recruiter): one thin horizontal bar per step, stacked top to bottom in step order, all on one shared count scale, so the bars of a row get shorter step by step like a funnel
 * lying on its side and a longer row means more volume. A row can instead be marked `suppressed` (too few to judge): it draws no bars, only its note. The text at the end of the row (a ratio, or "withheld")
 * is given by the caller, which also writes each row's full aria-label: this layout knows nothing about recruiters.
 */

/** Plot box in viewBox units; the SVG scales to its container. Row names sit in the left margin, the end-of-row text in the right margin. */
export const FUNNEL_WIDTH = 780;
export const FUNNEL_MARGIN = { top: 26, right: 150, bottom: 8, left: 150 };
export const STEP_BAR_HEIGHT = 10;
export const STEP_BAR_GAP = 2;
export const ROW_GAP = 16;
/** A bar with a count of at least one is drawn at least this wide, so a single placement is still visible. */
export const MIN_BAR_WIDTH = 3;
/** Chunk 62c: extra room at the end of the scale when bars carry targets, for the words printed after a bar. */
export const GOAL_HEADROOM = 1.3;

/** Fill patterns drawn over a step's colour, so a step is told apart by texture as well as hue. */
export type FunnelPattern = 'solid' | 'stripes' | 'dots' | 'cross';

export interface FunnelStep {
  key: string;
  label: string;
  /** 1..8, the `--chart-series-N` colour token. */
  slot: number;
  pattern: FunnelPattern;
}

/** Chunk 62c: a target for one step of a row, drawn as a dashed tick across that step's bar. `label` says what it is in words ("target 43"). */
export interface FunnelGoal {
  value: number;
  label: string;
}

export interface FunnelRowInput {
  key: string;
  label: string;
  /** One count per step, in step order; null when the row is suppressed. */
  counts: number[] | null;
  /** Instead of bars: why there are none ("4 submittals: too few to compare"). */
  note?: string | null;
  /** Printed at the end of the row ("40% to interview"). */
  endText: string;
  /** Read out for a screen reader and shown as the row's tooltip. */
  ariaLabel: string;
  /** Chunk 62c: one target per step in step order (null or absent for a step without one). */
  goals?: (FunnelGoal | null)[] | null;
}

export interface FunnelBarLayout {
  stepIndex: number;
  value: number;
  x: number;
  y: number;
  width: number;
  height: number;
  /** Where the count is printed: just after the bar. */
  labelX: number;
  labelY: number;
  /** What is printed after the bar: the count, or "12, target 43" when the step has a target. */
  labelText: string;
  /** Chunk 62c: the dashed tick for this step's target (its words are in `labelText`), or null. */
  goal: GoalLine | null;
}

export interface FunnelRowLayout {
  key: string;
  index: number;
  label: string;
  /** Top of the row's group of bars. */
  y: number;
  height: number;
  centerY: number;
  bars: FunnelBarLayout[];
  note: string | null;
  endText: string;
  ariaLabel: string;
}

export interface FunnelTick {
  v: number;
  x: number;
}

export interface FunnelLayout {
  width: number;
  height: number;
  rows: FunnelRowLayout[];
  ticks: FunnelTick[];
  plotLeft: number;
  plotRight: number;
  /** x where the end-of-row text starts. */
  endX: number;
  /** x where row names end (right-aligned). */
  nameX: number;
  /** True when there are no rows at all: the chart is replaced by a sentence. */
  isEmpty: boolean;
  /** Chunk 62c: true when any bar has a target, so the legend can say what the dashed ticks are. */
  hasGoals: boolean;
}

/** Height of one row's group of bars. */
export function groupHeight(stepCount: number): number {
  return stepCount * STEP_BAR_HEIGHT + Math.max(0, stepCount - 1) * STEP_BAR_GAP;
}

export function layoutFunnelBars(steps: FunnelStep[], rows: FunnelRowInput[]): FunnelLayout {
  const plotLeft = FUNNEL_MARGIN.left;
  const plotRight = FUNNEL_WIDTH - FUNNEL_MARGIN.right;
  const plotWidth = plotRight - plotLeft;
  const goalValues = rows.flatMap((r) => (r.counts ? (r.goals ?? []) : [])).flatMap((g) => (g && isGoalValue(g.value) ? [g.value] : []));
  const hasGoals = goalValues.length > 0;
  // The scale holds every target, with some room at the end for the words that follow a bar ("12, target 43").
  const max = Math.max(0, ...rows.flatMap((r) => r.counts ?? []), ...goalValues) * (hasGoals ? GOAL_HEADROOM : 1);
  const { top, ticks } = niceCountScale(max);
  const xFor = (v: number) => plotLeft + (v / top) * plotWidth;

  const group = groupHeight(steps.length);
  const laidOut: FunnelRowLayout[] = rows.map((row, index) => {
    const y = FUNNEL_MARGIN.top + index * (group + ROW_GAP);
    const bars: FunnelBarLayout[] = (row.counts ?? []).map((value, stepIndex) => {
      const barY = y + stepIndex * (STEP_BAR_HEIGHT + STEP_BAR_GAP);
      const width = value > 0 ? Math.max(MIN_BAR_WIDTH, xFor(value) - plotLeft) : 0;
      const given = row.goals?.[stepIndex] ?? null;
      const goal =
        given && verticalGoalLine({ value: given.value, label: given.label, toX: xFor, left: plotLeft, right: plotRight, top: barY - 2, bottom: barY + STEP_BAR_HEIGHT + 2, showLabel: false });
      const goalLine = goal || null;
      // The words follow whichever is farther right, the bar or its tick, so the count never sits on the tick.
      const reach = Math.max(width, goalLine ? goalLine.x1 - plotLeft : 0);
      return {
        stepIndex,
        value,
        x: plotLeft,
        y: barY,
        width,
        height: STEP_BAR_HEIGHT,
        labelX: plotLeft + reach + 5,
        labelY: barY + STEP_BAR_HEIGHT - 1.5,
        labelText: goalLine && given ? `${value}, ${given.label}` : String(value),
        goal: goalLine,
      };
    });
    return {
      key: row.key,
      index,
      label: row.label,
      y,
      height: group,
      centerY: y + group / 2,
      bars,
      note: row.counts ? null : (row.note ?? null),
      endText: row.endText,
      ariaLabel: row.ariaLabel,
    };
  });

  return {
    width: FUNNEL_WIDTH,
    height: FUNNEL_MARGIN.top + rows.length * group + Math.max(0, rows.length - 1) * ROW_GAP + FUNNEL_MARGIN.bottom,
    rows: laidOut,
    ticks: ticks.map((v) => ({ v, x: xFor(v) })),
    plotLeft,
    plotRight,
    endX: plotRight + 12,
    nameX: plotLeft - 10,
    isEmpty: rows.length === 0,
    hasGoals,
  };
}
