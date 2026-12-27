/**
 * A request, carried in the address, to open a ticket with its interview scheduling form already open and a day filled in (Chunk 61: dropping a candidate from the Calendar's Unscheduled panel onto a day).
 * `/tickets/:id?schedule=panel&date=2026-10-14` opens the direct-booking form, `schedule=offer` the self-scheduling offer builder. Pure, so the parsing is tested without a component.
 */
export type ScheduleMode = 'panel' | 'offer';

export interface ScheduleRequest {
  mode: ScheduleMode;
  /** The day, `YYYY-MM-DD`, in the viewer's own time zone. */
  date: string;
}

/** The hours a pre-filled interview starts and ends, local time. The scheduler changes them; the day is what the drop chose. */
export const DEFAULT_START_TIME = '09:00';
export const DEFAULT_END_TIME = '10:00';

const DATE_PATTERN = /^\d{4}-\d{2}-\d{2}$/;

/** True for a real calendar day written `YYYY-MM-DD`. */
export function isDayKey(value: string | null | undefined): value is string {
  if (!value || !DATE_PATTERN.test(value)) return false;
  const [y, m, d] = value.split('-').map(Number);
  const date = new Date(y, m - 1, d);
  return date.getFullYear() === y && date.getMonth() === m - 1 && date.getDate() === d;
}

/** Reads `schedule` and `date` from the query string; anything missing or malformed is no request. */
export function readScheduleRequest(get: (name: string) => string | null): ScheduleRequest | null {
  const mode = get('schedule');
  const date = get('date');
  if ((mode !== 'panel' && mode !== 'offer') || !isDayKey(date)) return null;
  return { mode, date };
}

/** The query parameters that make a link carry a request. */
export function scheduleQueryParams(mode: ScheduleMode, date: string): Record<string, string> {
  return { schedule: mode, date };
}

/** The `datetime-local` value (`YYYY-MM-DDTHH:mm`) for the request's day at the given local time. */
export function dateTimeValue(date: string, time: string): string {
  return `${date}T${time}`;
}
