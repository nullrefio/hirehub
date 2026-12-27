/**
 * Chunk 55a: the words of a KPI tile. A tile shows a label, one number and, when it has a comparison, an arrow with words. The arrow is never the only signal: the same line says "Up", "Down" or
 * "Level" and what it was compared with, and the aria-label of the tile reads it all out. Pure functions, no Angular.
 */

export type KpiTrend = 'up' | 'down' | 'level';

export interface KpiTrendView {
  trend: KpiTrend;
  /** A shape that differs by direction: triangle up, triangle down, bar. */
  arrow: string;
  word: string;
  /** For example "Up 2 on last week at this point" or "Level with last week at this point". */
  text: string;
}

const ARROWS: Record<KpiTrend, string> = { up: '▲', down: '▼', level: '▬' };

/** The arrow and sentence for this period against the same point of the last one. `comparedWith` finishes the sentence ("last week at this point"). */
export function trendView(trend: KpiTrend, current: number, previous: number, comparedWith = 'last week at this point'): KpiTrendView {
  const diff = Math.abs(current - previous);
  const text =
    trend === 'level' ? `Level with ${comparedWith}` : trend === 'up' ? `Up ${diff} on ${comparedWith}` : `Down ${diff} on ${comparedWith}`;
  return { trend, arrow: ARROWS[trend], word: trend === 'up' ? 'Up' : trend === 'down' ? 'Down' : 'Level', text };
}

/**
 * Chunk 62b: progress against a weekly target, drawn as a bar under the number AND written out. The bar is never the only signal: the figures ("7 / 10"), the percent and whether the target is met are text, and the bar of a met
 * target also changes its pattern (stripes), so nothing relies on colour. The fill is clamped to the bar; the percent is not (120% is worth saying).
 */
export interface KpiProgress {
  /** 0 to 1, the share of the bar to fill. */
  fraction: number;
  /** Whole percent of the target, unclamped. */
  percent: number;
  /** True at or above the target. */
  met: boolean;
  /** "7 / 10" */
  figures: string;
  /** "70% of your weekly target" or "120% of the team weekly target, met". */
  text: string;
}

/** A count target as written: whole numbers plain, halves and the like with up to two decimals ("2.5"). */
export function targetNumber(n: number): string {
  return Number.isInteger(n) ? String(n) : String(Math.round(n * 100) / 100);
}

/**
 * Progress of `actual` against a weekly `target`, or null when there is no target (the tile then looks as it always did). `personal` says whose target it is, so the words read "your weekly target" or "the team weekly target".
 * `format` writes the two figures (money for the spread tile); it defaults to a plain count.
 */
export function progressView(actual: number, target: number | null | undefined, personal: boolean, format: (n: number) => string = targetNumber): KpiProgress | null {
  if (target === null || target === undefined || !(target > 0)) return null;
  const percent = Math.round((actual * 100) / target);
  const met = actual >= target;
  const whose = personal ? 'your weekly target' : 'the team weekly target';
  return {
    fraction: Math.min(1, Math.max(0, actual / target)),
    percent,
    met,
    figures: `${format(actual)} / ${format(target)}`,
    text: `${percent}% of ${whose}${met ? ', met' : ''}`,
  };
}

/** The tile's accessible name: "Interviews: 4 this week. Up 1 on last week at this point." A target adds "4 / 5, 80% of your weekly target." */
export function tileAriaLabel(label: string, value: number | string, caption: string, trend: KpiTrendView | null, note: string | null, progress: KpiProgress | null = null): string {
  const parts = [`${label}: ${value}${caption ? ' ' + caption : ''}.`];
  if (progress) parts.push(`${progress.figures}, ${progress.text}.`);
  if (trend) parts.push(`${trend.text}.`);
  if (note) parts.push(note.endsWith('.') ? note : `${note}.`);
  return parts.join(' ');
}
