import { GoalLine, goalKeyText, horizontalGoalLine, isGoalValue, scaleMaxWithGoal } from './goal-line-model';

/**
 * Chunk 55a: the geometry and the words of a sparkline (a tiny line of counts, one point per week), shared by the My Desk tiles and any later page. Pure functions: no Angular, no DOM, no clock.
 * A sparkline is only ever an addition to a number printed beside it; `summary` is the text alternative (read out by screen readers and shown in the tile's data table).
 */

export const SPARK_WIDTH = 120;
export const SPARK_HEIGHT = 36;
export const SPARK_PAD = 4;

export interface SparkPoint {
  index: number;
  value: number;
  /** Where the point sits in the SVG. */
  x: number;
  y: number;
  /** The label of the point (for a week, its first day), or '' when none was given. */
  label: string;
}

/** Chunk 62c: a weekly target drawn on the sparkline as a dashed line. `label` says what it is in words ("target 10 a week"). */
export interface SparkGoal {
  value: number;
  label: string;
}

export interface SparklineModel {
  /** The values that are numbers, with their position in the original series (`index`); a withheld (null) value has no point. */
  points: SparkPoint[];
  /** Chunk 67a: how many values were withheld (null) and so are drawn as gaps. */
  gapCount: number;
  /** Chunk 67a: the points that stand alone between two gaps (a line of one point would be invisible), drawn as small dots. */
  lone: SparkPoint[];
  /** SVG path of the line ("M x y L x y ..."), empty with no values. */
  line: string;
  /** SVG path of the line closed down to the baseline, for a light fill. */
  area: string;
  baselineY: number;
  /** The top of the scale: the highest value, at least 1 so a run of zeros stays on the baseline. */
  max: number;
  total: number;
  /** True when every value is zero (nothing to draw but the baseline). */
  isEmpty: boolean;
  /** The last point (the current period), or null with no values. */
  last: SparkPoint | null;
  /** The highest point (the first one when several tie); null when empty. */
  peak: SparkPoint | null;
  /** One or two sentences that say what the line shows. */
  summary: string;
  /** Chunk 62c: the dashed goal line, or null without a usable goal. */
  goal: GoalLine | null;
  /** Chunk 62c: the caption that names the dashed line in words ("Dashed line: target 10 a week"), or '' without a goal. */
  goalText: string;
}

const round = (n: number): number => Math.round(n * 100) / 100;

/** Plural-safe "1 submittal" / "3 submittals" for a noun given in the plural ("submittals"): only a trailing "s" is dropped for one. */
export function countText(count: number, plural: string): string {
  const singular = plural.endsWith('s') ? plural.slice(0, -1) : plural;
  return `${count} ${count === 1 ? singular : plural}`;
}

/**
 * Lays out `values` (oldest first) in a SPARK_WIDTH x SPARK_HEIGHT box. `labels` names each point and may be shorter (or empty). `noun` is what a value counts, in the plural, and appears
 * in the summary. The scale starts at zero, so a flat line near the bottom means "none", never "the same as a high number".
 */
export function buildSparkline(values: readonly (number | null)[], labels: readonly string[] = [], noun = 'items', goal: SparkGoal | null = null, period = 'week'): SparklineModel {
  const count = values.length;
  const baselineY = SPARK_HEIGHT - SPARK_PAD;
  const top = SPARK_PAD;
  const goalValue = goal && isGoalValue(goal.value) ? goal.value : null;
  // The scale holds the goal too, so a target above every week still has its line on the chart.
  const shown = values.filter((v): v is number => v !== null);
  const max = scaleMaxWithGoal(Math.max(1, ...shown), goalValue);
  const total = shown.reduce((sum, v) => sum + v, 0);

  const points: SparkPoint[] = [];
  values.forEach((value, index) => {
    if (value === null) return;
    points.push({
      index,
      value,
      x: round(count <= 1 ? SPARK_WIDTH / 2 : SPARK_PAD + (index * (SPARK_WIDTH - 2 * SPARK_PAD)) / (count - 1)),
      y: round(baselineY - (Math.max(0, value) / max) * (baselineY - top)),
      label: labels[index] ?? '',
    });
  });

  // Runs of neighbouring points: a withheld value leaves a gap, so the line is lifted there (a new "M") and the fill is closed per run.
  const runs: SparkPoint[][] = [];
  for (const p of points) {
    const run = runs[runs.length - 1];
    if (run && run[run.length - 1].index === p.index - 1) run.push(p);
    else runs.push([p]);
  }
  const line = runs.map((run) => run.map((p, i) => `${i === 0 ? 'M' : 'L'}${p.x} ${p.y}`).join(' ')).join(' ');
  const area = runs.map((run) => `${run.map((p, i) => `${i === 0 ? 'M' : 'L'}${p.x} ${p.y}`).join(' ')} L${run[run.length - 1].x} ${baselineY} L${run[0].x} ${baselineY} Z`).join(' ');
  const lone = values.length > 1 ? runs.filter((run) => run.length === 1).map((run) => run[0]) : [];
  const isEmpty = total === 0;
  const last = points.length && points[points.length - 1].index === count - 1 ? points[points.length - 1] : null;
  const peak = isEmpty ? null : points.reduce((best, p) => (p.value > best.value ? p : best), points[0]);

  const toY = (v: number) => round(baselineY - (Math.max(0, v) / max) * (baselineY - top));
  const goalLine = goal ? horizontalGoalLine({ value: goalValue, label: goal.label, toY, left: 0, right: SPARK_WIDTH, top, bottom: baselineY, showLabel: false }) : null;

  return {
    points,
    gapCount: values.length - shown.length,
    lone,
    line,
    area,
    baselineY,
    max,
    total,
    isEmpty,
    last,
    peak,
    summary: describeSparkline(values, labels, noun, goal, period),
    goal: goalLine,
    goalText: goalLine && goal ? goalKeyText(goal.label) : '',
  };
}

/**
 * "Last 12 weeks, oldest first, number of submittals: 0, 2, 1 ... The latest week, still running, has 3. Busiest week: 5 (week of 14 Sep)." or "No submittals in the last 12 weeks."
 * Chunk 67a: a `null` value is a withheld one (too few to show): the list says "withheld" and it is never the busiest; `period` ("week" or "month") names the unit.
 */
export function describeSparkline(values: readonly (number | null)[], labels: readonly string[], noun: string, goal: SparkGoal | null = null, period = 'week'): string {
  if (values.length === 0) return `No ${noun} to chart.`;
  const shown = values.filter((v): v is number => v !== null);
  const total = shown.reduce((sum, v) => sum + v, 0);
  const goalSentence = goal && isGoalValue(goal.value) ? ` The dashed line marks ${goal.label}; ${shown.filter((v) => v >= goal.value).length} of the ${values.length} ${period}s reached it.` : '';
  const withheld = values.length - shown.length;
  const withheldSentence = withheld > 0 ? ` ${withheld} ${period}${withheld === 1 ? ' is' : 's are'} withheld because there are too few to show, and the line has a gap there.` : '';
  if (total === 0) return `No ${noun} in the last ${values.length} ${period}s.${withheldSentence}${goalSentence}`;

  const list = values.map((v) => (v === null ? 'withheld' : v)).join(', ');
  const current = values[values.length - 1];
  let peakIndex = -1;
  values.forEach((v, i) => {
    if (v !== null && (peakIndex < 0 || v > (values[peakIndex] as number))) peakIndex = i;
  });
  const peakLabel = labels[peakIndex] ? ` (${period} of ${labels[peakIndex]})` : '';
  return `Last ${values.length} ${period}s, oldest first, number of ${noun}: ${list}. The latest ${period}, still running, has ${current === null ? 'no figure to show' : current}. Busiest ${period}: ${values[peakIndex]}${peakLabel}.${withheldSentence}${goalSentence}`;
}
