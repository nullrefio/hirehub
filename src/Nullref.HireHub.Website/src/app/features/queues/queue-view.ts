import { DeskTodoKindConstants } from '../../api/models/desk-todo-kind-constants';
import { QueueCountsModel } from '../../api/models/queue-counts-model';
import { QueueItemModel } from '../../api/models/queue-item-model';
import { QueueKindConstants } from '../../api/models/queue-kind-constants';
import { IconName } from '../../shared/components/icon/icon';
import { SlaClock, slaClock } from '../../shared/components/kanban-card/sla-clock';

/**
 * Pure helpers for the Queues page (Chunk 60b): what each queue is called and says, the address a queue lives at, the link from a My Desk group into it, and the words of a row's due time.
 * No Angular, no clock and no network, so every rule is tested without a component.
 */

export interface QueueMeta {
  kind: QueueKindConstants;
  label: string;
  /** One sentence: the rule, in plain words. Shown under the queue's name. */
  rule: string;
  /** Words for an empty queue. */
  empty: string;
  icon: IconName;
}

/** The fixed queues in the order the rail shows them (the server sends the counts in the same order). */
export const QUEUE_ORDER: readonly QueueKindConstants[] = [
  QueueKindConstants.NotContacted,
  QueueKindConstants.AwaitingClient,
  QueueKindConstants.PastTarget,
  QueueKindConstants.InterviewsNotScheduled,
  QueueKindConstants.FeedbackOwed,
  QueueKindConstants.CredentialsExpiring,
  QueueKindConstants.EndingSoon,
  QueueKindConstants.ClearToStart,
];

const META: Record<QueueKindConstants, QueueMeta> = {
  [QueueKindConstants.NotContacted]: {
    kind: QueueKindConstants.NotContacted,
    label: 'Not contacted (24h)',
    rule: 'Open applications more than 24 hours old with no e-mail, no message from staff and no stage move by a person.',
    empty: 'Everyone who applied has heard from someone.',
    icon: 'mail',
  },
  [QueueKindConstants.AwaitingClient]: {
    kind: QueueKindConstants.AwaitingClient,
    label: 'Awaiting client',
    rule: "Submittals the client has not answered within the company's feedback window.",
    empty: 'No client is overdue on a submittal.',
    icon: 'send',
  },
  [QueueKindConstants.PastTarget]: {
    kind: QueueKindConstants.PastTarget,
    label: 'Past target',
    rule: "Tickets that have been in their stage longer than the stage's target days.",
    empty: 'Nothing is past its stage target.',
    icon: 'hourglass',
  },
  [QueueKindConstants.InterviewsNotScheduled]: {
    kind: QueueKindConstants.InterviewsNotScheduled,
    label: 'Interviews not scheduled',
    rule: 'Tickets in an interview or onsite stage with no interview booked and no open slot offer.',
    empty: 'Every ticket in an interview stage has a time or an open offer.',
    icon: 'calendar',
  },
  [QueueKindConstants.FeedbackOwed]: {
    kind: QueueKindConstants.FeedbackOwed,
    label: 'Feedback owed',
    rule: 'Interviews that ended at least a reminder period ago where an interviewer has not submitted feedback.',
    empty: 'All interview feedback is in.',
    icon: 'clipboard',
  },
  [QueueKindConstants.CredentialsExpiring]: {
    kind: QueueKindConstants.CredentialsExpiring,
    label: 'Credentials expiring (30d)',
    rule: 'Clinicians with a credential that expires within 30 days, or expired and has not been renewed.',
    empty: 'No live candidate has a credential expiring in the next 30 days.',
    icon: 'id-card',
  },
  [QueueKindConstants.EndingSoon]: {
    kind: QueueKindConstants.EndingSoon,
    label: 'Ending soon',
    rule: 'Assignments that end within four weeks where nobody has logged a follow-up.',
    empty: 'No assignment ends in the next four weeks without a follow-up.',
    icon: 'briefcase',
  },
  [QueueKindConstants.ClearToStart]: {
    kind: QueueKindConstants.ClearToStart,
    label: 'Not clear to start',
    rule: 'Assignments that start within 14 days where a credential the job requires is missing, expired or not yet verified.',
    empty: 'Every assignment starting in the next 14 days has its required credentials verified.',
    icon: 'id-card',
  },
};

export function queueMeta(kind: QueueKindConstants): QueueMeta {
  return META[kind];
}

/** A queue the page can show: one of the fixed queues, or a saved view the viewer pinned. */
export type QueueSelection = { type: 'kind'; kind: QueueKindConstants } | { type: 'view'; id: string };

const VIEW_PREFIX = 'view:';

/** The selection as it is written in the address (`?queue=PastTarget`, `?queue=view:<id>`). */
export function selectionKey(selection: QueueSelection): string {
  return selection.type === 'kind' ? selection.kind : `${VIEW_PREFIX}${selection.id}`;
}

/** Reads `?queue=`; anything that is not a queue name or `view:<id>` gives null. */
export function parseSelection(raw: string | null | undefined): QueueSelection | null {
  const text = raw?.trim();
  if (!text) return null;
  if (text.startsWith(VIEW_PREFIX)) {
    const id = text.slice(VIEW_PREFIX.length).trim();
    return id ? { type: 'view', id } : null;
  }
  const kind = QUEUE_ORDER.find((k) => k === text);
  return kind ? { type: 'kind', kind } : null;
}

export function sameSelection(a: QueueSelection | null, b: QueueSelection | null): boolean {
  if (!a || !b) return a === b;
  return selectionKey(a) === selectionKey(b);
}

/** What the address says: the queue, whether it is limited to the viewer's own tickets, and the client narrowing is read separately by the shared client-scope helper. */
export interface QueueParams {
  selection: QueueSelection | null;
  mine: boolean;
}

export function readQueueParams(get: ((name: string) => string | null) | null | undefined): QueueParams {
  return { selection: parseSelection(get?.('queue')), mine: get?.('mine') === '1' };
}

export function queueQueryParams(selection: QueueSelection | null, mine: boolean): Record<string, string> {
  const params: Record<string, string> = {};
  if (selection) params['queue'] = selectionKey(selection);
  if (mine) params['mine'] = '1';
  return params;
}

/** The count of a fixed queue in the rail, or null when the server did not send it (the viewer may not work that queue). */
export function countOf(counts: QueueCountsModel | null, kind: QueueKindConstants): number | null {
  return counts?.items.find((x) => x.kind === kind)?.count ?? null;
}

/** The queue to open when the address names none: the first one with something in it, else the first one the viewer has. */
export function defaultSelection(counts: QueueCountsModel): QueueSelection | null {
  const withWork = counts.items.find((x) => x.count > 0);
  const first = withWork ?? counts.items[0];
  return first ? { type: 'kind', kind: first.kind } : counts.pinned[0] ? { type: 'view', id: counts.pinned[0].savedViewId } : null;
}

/** Whether the selection still exists in the counts the server sent (a queue the viewer cannot work, or a view they unpinned, does not). */
export function isAvailable(counts: QueueCountsModel, selection: QueueSelection): boolean {
  return selection.type === 'kind' ? counts.items.some((x) => x.kind === selection.kind) : counts.pinned.some((x) => x.savedViewId === selection.id);
}

/** "12 tickets", "1 ticket". */
export function ticketCount(count: number): string {
  return count === 1 ? '1 ticket' : `${count} tickets`;
}

/** The accessible name of a rail entry: "Past target, 23 tickets". */
export function railLabel(name: string, count: number | null): string {
  return count === null ? name : `${name}, ${ticketCount(count)}`;
}

/** Where a My Desk group sends the viewer: the queue that holds the same kind of work, narrowed to their own tickets. Unread messages have no queue. */
export function deskQueueLink(kind: DeskTodoKindConstants): { route: string[]; queryParams: Record<string, string> } | null {
  const queue: QueueKindConstants | null =
    kind === DeskTodoKindConstants.Stalled
      ? QueueKindConstants.PastTarget
      : kind === DeskTodoKindConstants.ScorecardOwed
        ? QueueKindConstants.FeedbackOwed
        : kind === DeskTodoKindConstants.EndingSoon
          ? QueueKindConstants.EndingSoon
          : kind === DeskTodoKindConstants.AwaitingClient
            ? QueueKindConstants.AwaitingClient
            : null;
  return queue ? { route: ['/queues'], queryParams: queueQueryParams({ type: 'kind', kind: queue }, true) } : null;
}

/** The due time of a row as words with an icon ("Late 2d", "Due in 6h"), or null for a row with no due time. The state is worked out again from the viewer's clock. */
export function dueClock(item: QueueItemModel, now: Date): SlaClock | null {
  return slaClock(item.dueAt, now);
}

/** What the table says in the Due column, for the text of the cell and the export of the column's value. */
export function dueText(item: QueueItemModel, now: Date): string {
  return dueClock(item, now)?.text ?? 'No due time';
}

/** The sentence under the table's name: how many tickets, and whether it is the viewer's own or everyone's. */
export function summaryText(total: number, mine: boolean): string {
  if (total === 0) return mine ? 'Nothing here for your tickets.' : 'Nothing here.';
  return `${ticketCount(total)}${mine ? ' of yours' : ''}, most urgent first.`;
}
