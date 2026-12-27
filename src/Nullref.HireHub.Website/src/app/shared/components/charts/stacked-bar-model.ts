import { niceCountScale } from './chart-scale';

/**
 * Chunk 53b: the pure model and layout behind the stacked bar chart (no Angular, no DOM), so it is unit tested on its own. The chart component only draws what these
 * functions return. Built for counts of things (credentials, tickets), so there are no rates and nothing to suppress for small N.
 */

/** Plot box in viewBox units; the SVG scales to its container. */
export const BAR_WIDTH = 720;
export const BAR_HEIGHT = 300;
export const BAR_MARGIN = { top: 22, right: 12, bottom: 46, left: 40 };

/** Fill patterns drawn over a series' colour, so a series is told apart by texture as well as hue. */
export type BarPattern = 'solid' | 'stripes' | 'dots' | 'cross';

export interface StackedBarSeries {
  key: string;
  label: string;
  /** 1..8, the `--chart-series-N` colour token. */
  slot: number;
  pattern: BarPattern;
}

export interface StackedBarCategory {
  key: string;
  /** First axis line, e.g. "5 Oct". */
  label: string;
  /** Second axis line, e.g. "this week". */
  sublabel?: string;
  /** One count per series, in series order. */
  values: number[];
  /** The bar the chart points at with a triangle and the word "now" (the current week). */
  marked?: boolean;
  /** Draw a dashed divider after this bar (between "already expired" and the coming weeks). */
  dividerAfter?: boolean;
  /** Read out for a screen reader / the focus tooltip, e.g. "Week of 5 Oct to 11 Oct". */
  description: string;
}

export interface StackedBarModel {
  series: StackedBarSeries[];
  categories: StackedBarCategory[];
  totals: number[];
  yMax: number;
  yTicks: number[];
  /** True when every count is zero: the chart is replaced by a sentence. */
  isEmpty: boolean;
}

export function buildStackedBars(series: StackedBarSeries[], categories: StackedBarCategory[]): StackedBarModel {
  const totals = categories.map((c) => series.reduce((sum, _s, i) => sum + (c.values[i] ?? 0), 0));
  const { top, ticks } = niceCountScale(Math.max(0, ...totals));
  return { series, categories, totals, yMax: top, yTicks: ticks, isEmpty: totals.every((t) => t === 0) };
}

export interface BarSegment {
  seriesIndex: number;
  value: number;
  y: number;
  height: number;
  /** The segment is tall enough to print its count inside. */
  showValue: boolean;
}

export interface BarLayout {
  key: string;
  index: number;
  x: number;
  width: number;
  /** Left edge and width of the whole clickable column (bar plus the gap around it). */
  slotX: number;
  slotWidth: number;
  centerX: number;
  total: number;
  /** y of the top of the stack, where the total is printed. */
  topY: number;
  segments: BarSegment[];
}

const plotWidth = BAR_WIDTH - BAR_MARGIN.left - BAR_MARGIN.right;
const plotHeight = BAR_HEIGHT - BAR_MARGIN.top - BAR_MARGIN.bottom;

/** y of the x axis. */
export const BAR_BASELINE = BAR_MARGIN.top + plotHeight;

export function yForCount(value: number, yMax: number): number {
  return BAR_MARGIN.top + plotHeight - (value / yMax) * plotHeight;
}

/** A segment must be at least this tall (viewBox units) to carry its count as text inside it. */
const MIN_LABEL_HEIGHT = 14;

const round = (n: number) => Math.round(n * 10) / 10;

/** Positions every bar and its segments. Series are stacked in series order, the first at the bottom; a zero count has no segment. */
export function layoutBars(model: StackedBarModel): BarLayout[] {
  const count = model.categories.length;
  if (count === 0) return [];
  const slotWidth = plotWidth / count;
  const width = Math.min(slotWidth * 0.68, 44);

  return model.categories.map((category, index) => {
    const slotX = BAR_MARGIN.left + index * slotWidth;
    const centerX = slotX + slotWidth / 2;
    let running = 0;
    const segments: BarSegment[] = [];
    model.series.forEach((_s, seriesIndex) => {
      const value = category.values[seriesIndex] ?? 0;
      if (value <= 0) return;
      const yTop = yForCount(running + value, model.yMax);
      const yBottom = yForCount(running, model.yMax);
      segments.push({ seriesIndex, value, y: round(yTop), height: round(yBottom - yTop), showValue: yBottom - yTop >= MIN_LABEL_HEIGHT });
      running += value;
    });
    return {
      key: category.key,
      index,
      x: round(centerX - width / 2),
      width: round(width),
      slotX: round(slotX),
      slotWidth: round(slotWidth),
      centerX: round(centerX),
      total: model.totals[index],
      topY: round(yForCount(running, model.yMax)),
      segments,
    };
  });
}

/** The screen-reader label of one bar: its description, the total and each series' count, and what pressing it does. */
export function barAriaLabel(model: StackedBarModel, index: number, selected: boolean, noun = 'items'): string {
  const category = model.categories[index];
  const parts = model.series.map((s, i) => `${s.label} ${category.values[i] ?? 0}`).join(', ');
  const action = selected ? 'Selected. Press to show everything again.' : 'Press to filter the table to this bar.';
  return `${category.description}: ${model.totals[index]} ${noun}. ${parts}. ${action}`;
}
