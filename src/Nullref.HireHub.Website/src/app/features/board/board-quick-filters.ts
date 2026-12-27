import { BoardStageTimeStateConstants } from '../../api/models/board-stage-time-state-constants';
import { KanbanCardTicket } from '../../shared/components/kanban-card/kanban-card';
import { SavedView } from '../../shared/models/saved-view';

/** The four default chips (Chunk 52e). They are built in and work on the loaded tickets and their signals in the browser, not saved views:
 * the saved-view filter language has no "me" and no per-stage target, so a shared view could not say any of them. */
export type BuiltInChipId = 'my-tickets' | 'past-target' | 'waiting-on-me' | 'feedback-due';

export interface BuiltInChip {
  id: BuiltInChipId;
  label: string;
  /** What the chip keeps, in words (its tooltip). */
  title: string;
}

export const BUILT_IN_CHIPS: readonly BuiltInChip[] = [
  { id: 'my-tickets', label: 'My tickets', title: 'Cards assigned to you' },
  { id: 'past-target', label: 'Past target', title: 'Cards that have reached or passed their stage target time' },
  { id: 'waiting-on-me', label: 'Waiting on me', title: 'Cards with a candidate message you have not read' },
  { id: 'feedback-due', label: 'Feedback due', title: 'Cards where interview feedback is outstanding after the interview' },
];

export function isBuiltInChip(value: string): value is BuiltInChipId {
  return BUILT_IN_CHIPS.some((c) => c.id === value);
}

/** Whether a built-in chip keeps this ticket. The signal-based chips keep nothing when the signals did not load. */
export function matchesBuiltInChip(id: BuiltInChipId, ticket: KanbanCardTicket, currentUserId: string | null | undefined): boolean {
  const signals = ticket.signals;
  switch (id) {
    case 'my-tickets':
      return !!currentUserId && ticket.assignedToUserId === currentUserId;
    case 'past-target':
      return signals?.stageTimeState === BoardStageTimeStateConstants.AtTarget || signals?.stageTimeState === BoardStageTimeStateConstants.Over;
    case 'waiting-on-me':
      return (signals?.unreadMessageCount ?? 0) > 0;
    case 'feedback-due':
      return (
        !!signals &&
        (signals.feedbackOverdue ||
          (signals.feedbackExpected != null && signals.feedbackSubmitted != null && signals.feedbackExpected > signals.feedbackSubmitted))
      );
  }
}

/** How many saved-view chips show in the row before the rest go under "More". */
export const MAX_VIEW_CHIPS = 6;

/** The viewer's saved views as chips: only board views, the viewer's own first and then the company-shared ones, each by name. The first
 * {@link MAX_VIEW_CHIPS} are chips; the rest are "More". */
export function splitViewChips(
  views: readonly SavedView[],
  currentUserId: string | null | undefined,
  max: number = MAX_VIEW_CHIPS,
): { chips: SavedView[]; more: SavedView[] } {
  const boardViews = views.filter((v) => v.subject === 'TicketBoard');
  const mine = (v: SavedView) => !!currentUserId && v.ownerUserId === currentUserId;
  const ordered = [...boardViews].sort((a, b) => Number(!mine(a)) - Number(!mine(b)) || a.name.localeCompare(b.name) || a.id.localeCompare(b.id));
  return { chips: ordered.slice(0, max), more: ordered.slice(max) };
}

/** The quick filter that is on: "all", a saved view, or a built-in chip. One at a time. */
export type QuickFilter = 'all' | `view:${string}` | `builtin:${BuiltInChipId}`;

export const viewFilter = (id: string): QuickFilter => `view:${id}`;
export const builtInFilter = (id: BuiltInChipId): QuickFilter => `builtin:${id}`;

export function quickFilterViewId(filter: QuickFilter): string | null {
  return filter.startsWith('view:') ? filter.slice('view:'.length) : null;
}

export function quickFilterBuiltIn(filter: QuickFilter): BuiltInChipId | null {
  if (!filter.startsWith('builtin:')) return null;
  const id = filter.slice('builtin:'.length);
  return isBuiltInChip(id) ? id : null;
}
