/**
 * Chunk 57b: the pure model behind the donut (no Angular, no DOM), so it is unit tested on its own. The component only draws what these functions return.
 * Built for counts of things (candidates in a stage). Small-N rule: a share is shown only when the total is {@link MIN_SHARE_TOTAL} or more; below that only the counts are.
 */

/** Below this many items in total a percentage would mislead, so the chart shows counts only. */
export const MIN_SHARE_TOTAL = 5;

export const DONUT_SIZE = 200;
const CENTER = DONUT_SIZE / 2;
const OUTER = 92;
const INNER = 56;

/** Fill patterns drawn over a segment's colour, so a segment is told apart by texture as well as hue (same set as the stacked bars). */
export type DonutPattern = 'solid' | 'stripes' | 'dots' | 'cross';

const PATTERNS: DonutPattern[] = ['solid', 'stripes', 'dots', 'cross'];

export interface DonutInput {
  key: string;
  label: string;
  value: number;
}

export interface DonutSegment extends DonutInput {
  /** 1..8, the `--chart-series-N` colour token. */
  slot: number;
  pattern: DonutPattern;
  /** Whole-number share of the total (0..100), or null when the total is below {@link MIN_SHARE_TOTAL}. */
  percent: number | null;
  /** SVG path of the ring slice; empty for a segment with no items. */
  path: string;
}

export interface DonutModel {
  segments: DonutSegment[];
  total: number;
  showShare: boolean;
  isEmpty: boolean;
}

/** Builds the segments in the order given; zero-valued inputs are dropped. Colours cycle through 8 slots and 4 patterns, so neighbours always differ in at least one of them. */
export function buildDonut(inputs: readonly DonutInput[]): DonutModel {
  const kept = inputs.filter((x) => x.value > 0);
  const total = kept.reduce((sum, x) => sum + x.value, 0);
  const showShare = total >= MIN_SHARE_TOTAL;
  let angle = 0;
  const segments = kept.map((x, i) => {
    const sweep = (x.value / total) * 360;
    const path = ringSlice(angle, angle + sweep);
    angle += sweep;
    return {
      ...x,
      slot: (i % 8) + 1,
      pattern: PATTERNS[i % PATTERNS.length],
      percent: showShare ? Math.round((x.value / total) * 100) : null,
      path,
    };
  });
  return { segments, total, showShare, isEmpty: total === 0 };
}

/** A point on a circle; angle 0 is 12 o'clock, clockwise. */
function point(radius: number, degrees: number): { x: number; y: number } {
  const radians = ((degrees - 90) * Math.PI) / 180;
  return { x: round(CENTER + radius * Math.cos(radians)), y: round(CENTER + radius * Math.sin(radians)) };
}

function round(value: number): number {
  return Math.round(value * 100) / 100;
}

/** The path of one ring slice from `start` to `end` degrees. A full circle is drawn as two halves, because one arc cannot start and end at the same point. */
export function ringSlice(start: number, end: number): string {
  if (end - start >= 359.999) {
    return `${ringSlice(start, start + 180)} ${ringSlice(start + 180, start + 360 - 0.001)}`;
  }
  const largeArc = end - start > 180 ? 1 : 0;
  const outerStart = point(OUTER, start);
  const outerEnd = point(OUTER, end);
  const innerEnd = point(INNER, end);
  const innerStart = point(INNER, start);
  return [
    `M ${outerStart.x} ${outerStart.y}`,
    `A ${OUTER} ${OUTER} 0 ${largeArc} 1 ${outerEnd.x} ${outerEnd.y}`,
    `L ${innerEnd.x} ${innerEnd.y}`,
    `A ${INNER} ${INNER} 0 ${largeArc} 0 ${innerStart.x} ${innerStart.y}`,
    'Z',
  ].join(' ');
}

/** One sentence for the chart: what the biggest slice is, or why there is nothing to draw. */
export function donutSummary(model: DonutModel, noun: string, whatItCounts: string): string {
  if (model.isEmpty) return `No ${noun} ${whatItCounts}.`;
  const biggest = model.segments.reduce((a, b) => (b.value > a.value ? b : a));
  const count = `${model.total} ${model.total === 1 ? singular(noun) : noun} ${whatItCounts}`;
  const part = model.showShare ? `${biggest.label} is the largest group with ${biggest.value} (${biggest.percent}%).` : `${biggest.label} has ${biggest.value}.`;
  return `${count}, in ${model.segments.length} ${model.segments.length === 1 ? 'group' : 'groups'}. ${part}`;
}

function singular(noun: string): string {
  return noun.endsWith('s') ? noun.slice(0, -1) : noun;
}
