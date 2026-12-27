import { CalendarEventKindConstants } from '../../api/models/calendar-event-kind-constants';
import { CalendarEventModel } from '../../api/models/calendar-event-model';
import { IconName } from '../../shared/components/icon/icon';

/**
 * Pure helpers for the Calendar (Chunk 61): the six event kinds and how each is shown, the dates of the month and week grids, which day an event belongs to, the words for screen readers, and the arrow-key rules.
 * No Angular, no network and no clock (every function that needs "today" is given it), so each rule is tested without a component.
 *
 * Days are carried as `YYYY-MM-DD` keys in the viewer's own time zone. A timed event (interview, offered time, submittal) lands on the viewer's local day of its start; an all-day event (assignment start or end, credential expiry)
 * is a date the server sent as that date at 00:00 UTC and lands on that same date, never shifted into another zone.
 */

export type CalendarSpan = 'month' | 'week';
export type CalendarLayout = 'grid' | 'list';

export interface CalendarKindMeta {
  kind: CalendarEventKindConstants;
  /** Singular, as the toggle and the screen-reader text say it. */
  label: string;
  /** Plural, for the counts line. */
  plural: string;
  /** A different shape for each kind, so the kind never depends on colour. */
  icon: IconName;
  /** One of the colour tokens in styles.scss; the icon and the label always travel with it. */
  tone: 'primary' | 'success' | 'warning' | 'danger' | 'flag' | 'muted';
}

/** The kinds in the order the toggles show them. */
export const KIND_ORDER: readonly CalendarEventKindConstants[] = [
  CalendarEventKindConstants.Interview,
  CalendarEventKindConstants.SlotOffer,
  CalendarEventKindConstants.Submittal,
  CalendarEventKindConstants.AssignmentStart,
  CalendarEventKindConstants.AssignmentEnd,
  CalendarEventKindConstants.CredentialExpiry,
];

const META: Record<CalendarEventKindConstants, CalendarKindMeta> = {
  [CalendarEventKindConstants.Interview]: { kind: CalendarEventKindConstants.Interview, label: 'Interview', plural: 'interviews', icon: 'users', tone: 'primary' },
  [CalendarEventKindConstants.SlotOffer]: { kind: CalendarEventKindConstants.SlotOffer, label: 'Offered time', plural: 'offered times', icon: 'hourglass', tone: 'muted' },
  [CalendarEventKindConstants.Submittal]: { kind: CalendarEventKindConstants.Submittal, label: 'Submittal', plural: 'submittals', icon: 'send', tone: 'flag' },
  [CalendarEventKindConstants.AssignmentStart]: { kind: CalendarEventKindConstants.AssignmentStart, label: 'Assignment start', plural: 'assignment starts', icon: 'rocket', tone: 'success' },
  [CalendarEventKindConstants.AssignmentEnd]: { kind: CalendarEventKindConstants.AssignmentEnd, label: 'Assignment end', plural: 'assignment ends', icon: 'flag', tone: 'warning' },
  [CalendarEventKindConstants.CredentialExpiry]: { kind: CalendarEventKindConstants.CredentialExpiry, label: 'Credential expiry', plural: 'credential expiries', icon: 'id-card', tone: 'danger' },
};

export function kindMeta(kind: CalendarEventKindConstants): CalendarKindMeta {
  return META[kind];
}

// ---------- days ----------

const pad2 = (n: number): string => String(n).padStart(2, '0');

/** `YYYY-MM-DD` of a date in the viewer's own time zone. */
export function dayKey(date: Date): string {
  return `${date.getFullYear()}-${pad2(date.getMonth() + 1)}-${pad2(date.getDate())}`;
}

/** Local midnight of a `YYYY-MM-DD` key. */
export function parseDayKey(key: string): Date {
  const [y, m, d] = key.split('-').map(Number);
  return new Date(y, m - 1, d);
}

export function addDays(date: Date, days: number): Date {
  return new Date(date.getFullYear(), date.getMonth(), date.getDate() + days);
}

/** The Monday of the week that holds the date (weeks start on Monday, like My Desk's). */
export function startOfWeek(date: Date): Date {
  return addDays(date, -((date.getDay() + 6) % 7));
}

export function startOfMonth(date: Date): Date {
  return new Date(date.getFullYear(), date.getMonth(), 1);
}

/** The days a month grid shows: whole weeks, Monday to Sunday, from the week of the 1st to the week of the last day (28 to 42 days, so always inside the server's 62-day limit). */
export function monthGridDays(anchor: Date): Date[] {
  const first = startOfMonth(anchor);
  const last = new Date(anchor.getFullYear(), anchor.getMonth() + 1, 0);
  const start = startOfWeek(first);
  const end = addDays(startOfWeek(last), 6);
  const days: Date[] = [];
  for (let d = start; d <= end; d = addDays(d, 1)) days.push(d);
  return days;
}

export function weekDays(anchor: Date): Date[] {
  const start = startOfWeek(anchor);
  return Array.from({ length: 7 }, (_, i) => addDays(start, i));
}

/** The days the grid for this span and anchor shows. */
export function daysFor(span: CalendarSpan, anchor: Date): Date[] {
  return span === 'month' ? monthGridDays(anchor) : weekDays(anchor);
}

/** The first and last day (both included) to ask the server for. */
export function rangeFor(span: CalendarSpan, anchor: Date): { from: string; to: string } {
  const days = daysFor(span, anchor);
  return { from: dayKey(days[0]), to: dayKey(days[days.length - 1]) };
}

/** Previous (-1) or next (+1) month or week. A month moves to the 1st so a 31st never skips a short month. */
export function moveAnchor(span: CalendarSpan, anchor: Date, delta: number): Date {
  return span === 'month' ? new Date(anchor.getFullYear(), anchor.getMonth() + delta, 1) : addDays(anchor, 7 * delta);
}

/** Rows of seven for the grid. */
export function chunkWeeks<T>(days: T[]): T[][] {
  const weeks: T[][] = [];
  for (let i = 0; i < days.length; i += 7) weeks.push(days.slice(i, i + 7));
  return weeks;
}

export const WEEKDAY_LABELS: readonly { short: string; long: string }[] = [
  { short: 'Mon', long: 'Monday' },
  { short: 'Tue', long: 'Tuesday' },
  { short: 'Wed', long: 'Wednesday' },
  { short: 'Thu', long: 'Thursday' },
  { short: 'Fri', long: 'Friday' },
  { short: 'Sat', long: 'Saturday' },
  { short: 'Sun', long: 'Sunday' },
];

const MONTHS = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December'];

/** "October 2026", or "5 to 11 October 2026" for a week (the months and years are spelled out when the week crosses them). */
export function periodLabel(span: CalendarSpan, anchor: Date): string {
  if (span === 'month') return `${MONTHS[anchor.getMonth()]} ${anchor.getFullYear()}`;
  const days = weekDays(anchor);
  const first = days[0];
  const last = days[6];
  if (first.getFullYear() !== last.getFullYear()) return `${first.getDate()} ${MONTHS[first.getMonth()]} ${first.getFullYear()} to ${last.getDate()} ${MONTHS[last.getMonth()]} ${last.getFullYear()}`;
  if (first.getMonth() !== last.getMonth()) return `${first.getDate()} ${MONTHS[first.getMonth()]} to ${last.getDate()} ${MONTHS[last.getMonth()]} ${last.getFullYear()}`;
  return `${first.getDate()} to ${last.getDate()} ${MONTHS[last.getMonth()]} ${last.getFullYear()}`;
}

/** "Wednesday 7 October 2026". */
export function dayHeading(date: Date): string {
  return `${WEEKDAY_LABELS[(date.getDay() + 6) % 7].long} ${date.getDate()} ${MONTHS[date.getMonth()]} ${date.getFullYear()}`;
}

export function isPastDay(key: string, todayKeyValue: string): boolean {
  return key < todayKeyValue;
}

// ---------- events ----------

/** The day an event is shown on (see the note at the top). */
export function eventDayKey(event: CalendarEventModel): string {
  return event.isAllDay ? event.start.slice(0, 10) : dayKey(new Date(event.start));
}

const kindRank = (kind: CalendarEventKindConstants): number => KIND_ORDER.indexOf(kind);

/** All-day events first, then by start time, kind and title. */
export function compareEvents(a: CalendarEventModel, b: CalendarEventModel): number {
  if (a.isAllDay !== b.isAllDay) return a.isAllDay ? -1 : 1;
  const byStart = new Date(a.start).getTime() - new Date(b.start).getTime();
  if (byStart !== 0) return byStart;
  return kindRank(a.kind) - kindRank(b.kind) || a.title.localeCompare(b.title);
}

/** Events by day, the hidden kinds left out, each day in display order. */
export function groupByDay(events: readonly CalendarEventModel[], hidden: ReadonlySet<CalendarEventKindConstants> = new Set()): Map<string, CalendarEventModel[]> {
  const byDay = new Map<string, CalendarEventModel[]>();
  for (const event of events) {
    if (hidden.has(event.kind)) continue;
    const key = eventDayKey(event);
    const list = byDay.get(key);
    if (list) list.push(event);
    else byDay.set(key, [event]);
  }
  for (const list of byDay.values()) list.sort(compareEvents);
  return byDay;
}

const timeFormat = (date: Date): string => date.toLocaleTimeString([], { hour: 'numeric', minute: '2-digit' });

/** "9:00 AM", "9:00 AM to 10:00 AM", or "" for an all-day event. */
export function timeText(event: CalendarEventModel): string {
  if (event.isAllDay) return '';
  const start = timeFormat(new Date(event.start));
  return event.end ? `${start} to ${timeFormat(new Date(event.end))}` : start;
}

/** What a screen reader says for one event: the kind in words first, then the title and the time. */
export function eventLabel(event: CalendarEventModel): string {
  const time = timeText(event);
  return `${kindMeta(event.kind).label}: ${event.title}, ${time || 'all day'}`;
}

/** Where an event's title links to: its application (the interview, offer, submittal and assignment sections live in the ticket panel), else the candidate, else nowhere. */
export function eventLink(event: CalendarEventModel): { route: string[]; label: string } | null {
  if (event.ticketId) return { route: ['/tickets', event.ticketId], label: 'Open the application' };
  if (event.candidateId) return { route: ['/candidates', event.candidateId], label: 'Open the candidate' };
  return null;
}

export function countsByKind(events: readonly CalendarEventModel[]): Map<CalendarEventKindConstants, number> {
  const counts = new Map<CalendarEventKindConstants, number>();
  for (const event of events) counts.set(event.kind, (counts.get(event.kind) ?? 0) + 1);
  return counts;
}

/** The sentence a screen reader hears after a load or a change: how many events, and of which kinds. */
export function summaryText(events: readonly CalendarEventModel[], hidden: ReadonlySet<CalendarEventKindConstants>, period: string, mine: boolean): string {
  const shown = events.filter((e) => !hidden.has(e.kind));
  const who = mine ? 'your own' : 'all';
  if (shown.length === 0) return `No events in ${period} (${who} tickets).`;
  const counts = countsByKind(shown);
  const parts = KIND_ORDER.filter((k) => counts.has(k)).map((k) => `${counts.get(k)} ${counts.get(k) === 1 ? kindMeta(k).label.toLowerCase() : kindMeta(k).plural}`);
  return `${shown.length} ${shown.length === 1 ? 'event' : 'events'} in ${period} (${who} tickets): ${parts.join(', ')}.`;
}

// ---------- keyboard ----------

/**
 * Where an arrow key moves the focused day: left and right one day, up and down one week, Home and End the start and end of the week. PageUp and PageDown are handled by the page (they change the period).
 * Returns null for any other key.
 */
export function moveFocusedDay(current: string, key: string): string | null {
  const date = parseDayKey(current);
  switch (key) {
    case 'ArrowLeft':
      return dayKey(addDays(date, -1));
    case 'ArrowRight':
      return dayKey(addDays(date, 1));
    case 'ArrowUp':
      return dayKey(addDays(date, -7));
    case 'ArrowDown':
      return dayKey(addDays(date, 7));
    case 'Home':
      return dayKey(startOfWeek(date));
    case 'End':
      return dayKey(addDays(startOfWeek(date), 6));
    default:
      return null;
  }
}

// ---------- remembered choices and the address ----------

export interface CalendarPrefs {
  span: CalendarSpan;
  layout: CalendarLayout;
  /** Kinds the viewer switched off. */
  hidden: CalendarEventKindConstants[];
}

export const PREFS_KEY = 'hirehub.calendar.prefs';
export const DEFAULT_PREFS: CalendarPrefs = { span: 'month', layout: 'grid', hidden: [] };

/** The remembered span, layout and hidden kinds; anything missing, unreadable or unknown is the default. Storage can be missing or throw (private windows), so every read is guarded. */
export function readPrefs(storage: Pick<Storage, 'getItem'> | null | undefined): CalendarPrefs {
  try {
    const raw = storage?.getItem(PREFS_KEY);
    if (!raw) return { ...DEFAULT_PREFS, hidden: [] };
    const parsed = JSON.parse(raw) as Partial<CalendarPrefs>;
    return {
      span: parsed.span === 'week' ? 'week' : 'month',
      layout: parsed.layout === 'list' ? 'list' : 'grid',
      hidden: Array.isArray(parsed.hidden) ? parsed.hidden.filter((k): k is CalendarEventKindConstants => KIND_ORDER.includes(k as CalendarEventKindConstants)) : [],
    };
  } catch {
    return { ...DEFAULT_PREFS, hidden: [] };
  }
}

export function writePrefs(storage: Pick<Storage, 'setItem'> | null | undefined, prefs: CalendarPrefs): void {
  try {
    storage?.setItem(PREFS_KEY, JSON.stringify(prefs));
  } catch {
    // Not remembering is fine: the page works the same.
  }
}

/** `?mine=1&span=week&date=2026-10-14` on the address: whose tickets, how wide and which day to start on. A bad value is ignored. */
export function readCalendarParams(get: (name: string) => string | null, fallbackSpan: CalendarSpan): { mine: boolean; span: CalendarSpan; anchor: Date | null } {
  const span = get('span') === 'week' ? 'week' : get('span') === 'month' ? 'month' : fallbackSpan;
  const date = get('date');
  const valid = !!date && /^\d{4}-\d{2}-\d{2}$/.test(date) && dayKey(parseDayKey(date)) === date;
  return { mine: get('mine') === '1' || get('mine') === 'true', span, anchor: valid ? parseDayKey(date) : null };
}
