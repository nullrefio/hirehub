/** Chunk 52f: date helpers shared by the two flow tabs. The API works in calendar days (UTC), so these never touch the time zone. */

export const MAX_RANGE_DAYS = 180;
export const DEFAULT_RANGE_DAYS = 90;

export function isoDay(date: Date): string {
  return date.toISOString().slice(0, 10);
}

export function addDays(iso: string, days: number): string {
  const [y, m, d] = iso.split('-').map(Number);
  return isoDay(new Date(Date.UTC(y, m - 1, d + days)));
}

/** Both ends counted: the same day twice is 1. */
export function rangeLength(from: string, to: string): number {
  const [fy, fm, fd] = from.split('-').map(Number);
  const [ty, tm, td] = to.split('-').map(Number);
  return Math.round((Date.UTC(ty, tm - 1, td) - Date.UTC(fy, fm - 1, fd)) / 86400000) + 1;
}

/** null when the range may be requested, otherwise the sentence to show instead of calling the API. */
export function validateRange(from: string, to: string): string | null {
  if (!from || !to) return 'Choose both a start and an end date.';
  if (from > to) return 'The start date must not be after the end date.';
  if (rangeLength(from, to) > MAX_RANGE_DAYS) return `Choose at most ${MAX_RANGE_DAYS} days.`;
  return null;
}

export function defaultRange(now = new Date()): { from: string; to: string } {
  const to = isoDay(now);
  return { from: addDays(to, -(DEFAULT_RANGE_DAYS - 1)), to };
}
