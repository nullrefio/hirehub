/**
 * Chunk 53b: axis and date helpers shared by the hand-rolled SVG charts (the Website has no chart library). Moved here from `features/analytics/flow/flow-chart.ts`,
 * which still re-exports them, so 52f's charts and the credential expiry radar scale and label things the same way. Pure functions, no Angular, no DOM.
 */

/** Rounds a maximum up to a clean axis top and returns 0..top ticks (about four intervals). */
export function niceScale(max: number): { top: number; ticks: number[] } {
  const safe = Math.max(max, 1);
  const rough = safe / 4;
  const magnitude = Math.pow(10, Math.floor(Math.log10(rough)));
  const residual = rough / magnitude;
  const step = (residual <= 1 ? 1 : residual <= 2 ? 2 : residual <= 5 ? 5 : 10) * magnitude;
  const top = Math.ceil(safe / step) * step;
  const ticks: number[] = [];
  for (let v = 0; v <= top + step / 1000; v += step) ticks.push(Math.round(v * 1000) / 1000);
  return { top, ticks };
}

/**
 * Like {@link niceScale} but for counts of things: the step is a whole number (1, 2, 5, 10, 20, 50 ...), so an axis never shows "0.5 credentials", and the top is at
 * least 1 (an all-zero chart still gets a 0..1 axis, not a collapsed one).
 */
export function niceCountScale(max: number): { top: number; ticks: number[] } {
  const safe = Math.max(Math.ceil(max), 1);
  // The smallest "1, 2 or 5 x 10^n" step that gives at most five intervals.
  let step = 1;
  for (let power = 0; power <= 9; power++) {
    const found = [1, 2, 5].map((m) => m * Math.pow(10, power)).find((c) => safe / c <= 5);
    if (found !== undefined) {
      step = found;
      break;
    }
  }
  const top = Math.ceil(safe / step) * step;
  const ticks: number[] = [];
  for (let v = 0; v <= top; v += step) ticks.push(v);
  return { top, ticks };
}

/** 2026-03-05 -> "5 Mar" (UTC, no time zone shifting: the API sends calendar days). */
export function shortDate(iso: string): string {
  const [y, m, d] = iso.split('-').map(Number);
  if (!y || !m || !d) return iso;
  return new Date(Date.UTC(y, m - 1, d)).toLocaleDateString('en-GB', { day: 'numeric', month: 'short', timeZone: 'UTC' });
}
