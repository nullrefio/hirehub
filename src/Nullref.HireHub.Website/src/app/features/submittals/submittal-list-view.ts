import { SubmittalListItemModel } from '../../api/models/submittal-list-item-model';
import { SubmittalStatusConstants } from '../../api/models/submittal-status-constants';
import { SubmittalListQuery } from './submittal.service';

/**
 * Pure helpers behind the Submittals list (Chunk 58b): the quick filters, the week range, the URL round trip and the words of the "No reply 3d" mark. No Angular, no clock of its own
 * (every function that needs "now" takes it), so it is unit tested on its own. A row is marked with text and an icon, never colour alone.
 */

export interface ListFilters {
  /** Only what I sent, or what sits on my candidates and jobs. */
  mine: boolean;
  /** Still waiting for the client, any age. */
  awaiting: boolean;
  /** Waiting for longer than the company's feedback window. */
  noReply: boolean;
  /** Sent this week (Monday to Sunday, in the browser's time zone). */
  thisWeek: boolean;
  status: SubmittalStatusConstants | '';
  search: string;
}

export const NO_FILTERS: ListFilters = { mine: false, awaiting: false, noReply: false, thisWeek: false, status: '', search: '' };

const STATUS_VALUES = new Set<string>(Object.values(SubmittalStatusConstants));

/** The filters named by the query string of the page (`?mine=1&awaiting=1&status=Sent&q=ortiz`); anything unknown is ignored. */
export function readFilters(get: ((name: string) => string | null) | null | undefined): ListFilters {
  const flag = (name: string) => get?.(name) === '1';
  const status = get?.('status') ?? '';
  return {
    mine: flag('mine'),
    awaiting: flag('awaiting'),
    noReply: flag('noReply'),
    thisWeek: flag('week'),
    status: STATUS_VALUES.has(status) ? (status as SubmittalStatusConstants) : '',
    search: get?.('q')?.trim() ?? '',
  };
}

/** The query parameters that produce the filters (the inverse of {@link readFilters}); unset filters are left out so the address stays short. */
export function filterParams(filters: ListFilters): Record<string, string> {
  const params: Record<string, string> = {};
  if (filters.mine) params['mine'] = '1';
  if (filters.awaiting) params['awaiting'] = '1';
  if (filters.noReply) params['noReply'] = '1';
  if (filters.thisWeek) params['week'] = '1';
  if (filters.status) params['status'] = filters.status;
  if (filters.search.trim()) params['q'] = filters.search.trim();
  return params;
}

export function hasAnyFilter(filters: ListFilters): boolean {
  return filters.mine || filters.awaiting || filters.noReply || filters.thisWeek || filters.status !== '' || filters.search.trim() !== '';
}

/** Monday 00:00 (local time) of the week that contains `now`, up to the next Monday 00:00, as ISO UTC strings: `from` inclusive, `to` exclusive. */
export function weekRange(now: Date): { from: string; to: string } {
  const start = new Date(now.getFullYear(), now.getMonth(), now.getDate());
  const sinceMonday = (start.getDay() + 6) % 7;
  start.setDate(start.getDate() - sinceMonday);
  const end = new Date(start.getFullYear(), start.getMonth(), start.getDate() + 7);
  return { from: start.toISOString(), to: end.toISOString() };
}

/** What the page asks the server for. `clientId` is the client page's own narrowing or the one a link carried. */
export function buildQuery(filters: ListFilters, clientId: string | null, page: { pageNumber: number; pageSize: number }, now: Date): SubmittalListQuery {
  const range = filters.thisWeek ? weekRange(now) : null;
  return {
    mine: filters.mine || undefined,
    awaiting: filters.awaiting || undefined,
    noReply: filters.noReply || undefined,
    status: filters.status || undefined,
    clientId: clientId || undefined,
    from: range?.from,
    to: range?.to,
    search: filters.search.trim() || undefined,
    pageNumber: page.pageNumber,
    pageSize: page.pageSize,
  };
}

/** How long a submittal has waited, in words: "3 days", "1 day", or hours inside the first day ("5 hours"). */
export function waitedText(item: Pick<SubmittalListItemModel, 'daysWaiting' | 'submittedAt'>, now: Date): string {
  const days = item.daysWaiting ?? 0;
  if (days >= 1) return days === 1 ? '1 day' : `${days} days`;
  const hours = Math.max(0, Math.floor((now.getTime() - Date.parse(item.submittedAt)) / 3_600_000));
  return hours === 1 ? '1 hour' : `${hours} hours`;
}

/** The mark on a row the client has not answered within the company's window: "No reply 3d" (or "No reply 20h" inside the first day). Null for any other row. */
export function noReplyText(item: Pick<SubmittalListItemModel, 'isNoReply' | 'daysWaiting' | 'submittedAt'>, now: Date): string | null {
  if (!item.isNoReply) return null;
  const days = item.daysWaiting ?? 0;
  if (days >= 1) return `No reply ${days}d`;
  const hours = Math.max(1, Math.floor((now.getTime() - Date.parse(item.submittedAt)) / 3_600_000));
  return `No reply ${hours}h`;
}

/** Where the job is: "Mercy General (Mercy Health)", just the facility when it has no client, just the client when it has no facility, or an empty string. */
export function placeText(item: Pick<SubmittalListItemModel, 'facilityName' | 'clientName'>): string {
  const facility = item.facilityName?.trim();
  const client = item.clientName?.trim();
  if (facility && client && client !== facility) return `${facility} (${client})`;
  return facility || client || '';
}

/** The sentence that fits the screen reader and the empty state: what the list is showing. */
export function describeResult(total: number, filters: ListFilters): string {
  if (total === 0) return emptyText(filters);
  const noun = total === 1 ? 'submittal' : 'submittals';
  if (filters.noReply) return `${total} ${noun} with no reply from the client.`;
  if (filters.awaiting) return `${total} ${noun} waiting on the client.`;
  return `${total} ${noun}.`;
}

export function emptyText(filters: ListFilters): string {
  if (filters.noReply) return 'No submittal is past the client reply window. Everyone has had an answer, or is still inside the window.';
  if (filters.awaiting) return 'Nothing is waiting on a client.';
  if (hasAnyFilter(filters)) return 'No submittal matches these filters.';
  return 'No candidate has been sent to a client yet. Moving a card into a Submitted to client stage records one.';
}
