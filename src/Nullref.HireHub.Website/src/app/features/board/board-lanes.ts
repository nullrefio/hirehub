import { BoardStageTimeStateConstants } from '../../api/models/board-stage-time-state-constants';
import { KanbanCardTicket } from '../../shared/components/kanban-card/kanban-card';

/** Chunk 52e: what the board's swimlanes group by. None is the plain board; the rest are client-side groupings of the tickets and signals
 * already loaded. */
export type BoardGroupBy = 'none' | 'job' | 'assignee' | 'source' | 'attention';

export const GROUP_BY_OPTIONS: readonly { id: BoardGroupBy; label: string }[] = [
  { id: 'none', label: 'None' },
  { id: 'job', label: 'Job' },
  { id: 'assignee', label: 'Recruiter / assignee' },
  { id: 'source', label: 'Source' },
  { id: 'attention', label: 'Needs attention' },
];

export function isGroupBy(value: unknown): value is BoardGroupBy {
  return GROUP_BY_OPTIONS.some((o) => o.id === value);
}

/** Why a card needs attention: the four inputs of the "Needs attention" lane. */
export type AttentionReasonId = 'over-target' | 'blocked' | 'feedback-overdue' | 'automation-failed';

export const ATTENTION_REASONS: readonly { id: AttentionReasonId; label: string }[] = [
  { id: 'over-target', label: 'Over target' },
  { id: 'blocked', label: 'Blocked' },
  { id: 'feedback-overdue', label: 'Feedback overdue' },
  { id: 'automation-failed', label: 'Automation failed' },
];

/** The reasons this card needs attention, in the fixed order above; empty when it does not. A ticket with no signals can only be blocked
 * (that is read off the ticket itself). */
export function attentionReasons(ticket: KanbanCardTicket): AttentionReasonId[] {
  const signals = ticket.signals;
  const reasons: AttentionReasonId[] = [];
  if (signals?.stageTimeState === BoardStageTimeStateConstants.Over) reasons.push('over-target');
  if (ticket.blockedReason || signals?.isBlocked) reasons.push('blocked');
  if (signals?.feedbackOverdue) reasons.push('feedback-overdue');
  if (signals?.automationFailed) reasons.push('automation-failed');
  return reasons;
}

/** One swimlane: a titled slice of the board's tickets. Every ticket is in exactly one lane. */
export interface BoardLane {
  /** Stable across reloads (used to remember a collapsed lane). Never contains `--`. */
  key: string;
  label: string;
  tickets: KanbanCardTicket[];
  /** The "Needs attention" lane: always first, and it holds every ticket with a reason, whatever the grouping. */
  attention: boolean;
  /** Text summary of why the tickets are in the attention lane ("3 over target, 1 blocked"); empty for other lanes. */
  summary: string;
}

export const ATTENTION_LANE_KEY = 'attention';
export const REST_LANE_KEY = 'rest';
const UNASSIGNED_LABEL = 'Unassigned';
const NO_SOURCE_LABEL = 'No source';

function summarise(tickets: KanbanCardTicket[]): string {
  const counts = new Map<AttentionReasonId, number>();
  for (const ticket of tickets) {
    for (const reason of attentionReasons(ticket)) counts.set(reason, (counts.get(reason) ?? 0) + 1);
  }
  return ATTENTION_REASONS.filter((r) => counts.has(r.id))
    .map((r) => `${counts.get(r.id)} ${r.label.toLowerCase()}`)
    .join(', ');
}

/** Groups the (already filtered) tickets into lanes. The "Needs attention" lane comes first and takes every ticket with a reason, so a
 * ticket is never in two lanes; the rest are grouped by `groupBy` (for `attention` they are one "Everything else" lane). Lanes are only
 * made for groups that have tickets. `none` gives no lanes: the caller draws the plain board. Other lanes sort by label, with the
 * "no value" lane last. */
export function buildLanes(tickets: KanbanCardTicket[], groupBy: BoardGroupBy): BoardLane[] {
  if (groupBy === 'none') return [];

  const attention: KanbanCardTicket[] = [];
  const rest: KanbanCardTicket[] = [];
  for (const ticket of tickets) (attentionReasons(ticket).length > 0 ? attention : rest).push(ticket);

  const lanes: BoardLane[] = [];
  if (attention.length > 0) {
    lanes.push({ key: ATTENTION_LANE_KEY, label: 'Needs attention', tickets: attention, attention: true, summary: summarise(attention) });
  }

  if (groupBy === 'attention') {
    if (rest.length > 0) lanes.push({ key: REST_LANE_KEY, label: 'Everything else', tickets: rest, attention: false, summary: '' });
    return lanes;
  }

  const groups = new Map<string, BoardLane>();
  for (const ticket of rest) {
    const { key, label } = laneFor(ticket, groupBy);
    let lane = groups.get(key);
    if (!lane) {
      lane = { key, label, tickets: [], attention: false, summary: '' };
      groups.set(key, lane);
    }
    lane.tickets.push(ticket);
  }

  const isBlankLabel = (l: BoardLane) => l.label === UNASSIGNED_LABEL || l.label === NO_SOURCE_LABEL;
  const others = [...groups.values()].sort(
    (a, b) => Number(isBlankLabel(a)) - Number(isBlankLabel(b)) || a.label.localeCompare(b.label) || a.key.localeCompare(b.key),
  );
  return [...lanes, ...others];
}

function laneFor(ticket: KanbanCardTicket, groupBy: Exclude<BoardGroupBy, 'none' | 'attention'>): { key: string; label: string } {
  switch (groupBy) {
    case 'job':
      return { key: `job:${ticket.jobId}`, label: ticket.roleTitle };
    case 'assignee':
      return ticket.assignedToUserId
        ? { key: `assignee:${ticket.assignedToUserId}`, label: ticket.assigneeName ?? 'Unknown user' }
        : { key: 'assignee:none', label: UNASSIGNED_LABEL };
    case 'source': {
      const source = ticket.source?.trim();
      return source ? { key: `source:${source}`, label: source } : { key: 'source:none', label: NO_SOURCE_LABEL };
    }
  }
}

/** The tickets of a lane in one stage column, by stage id; ids of stages the board has no column for go to `unmapped`. */
export function splitByStage(
  tickets: KanbanCardTicket[],
  stageIds: readonly string[],
): { byStage: Map<string, KanbanCardTicket[]>; unmapped: KanbanCardTicket[] } {
  const byStage = new Map<string, KanbanCardTicket[]>(stageIds.map((id) => [id, []]));
  const unmapped: KanbanCardTicket[] = [];
  for (const ticket of tickets) {
    const column = byStage.get(ticket.currentStageId);
    if (column) column.push(ticket);
    else unmapped.push(ticket);
  }
  return { byStage, unmapped };
}

// --- Per-viewer choices, remembered in localStorage (every access guarded: it can be blocked or empty) ---

export const GROUP_BY_STORAGE_KEY = 'hirehub.board.group-by';
export const COLLAPSED_LANES_STORAGE_KEY = 'hirehub.board.collapsed-lanes';

export function readStoredGroupBy(): BoardGroupBy {
  try {
    const stored = localStorage.getItem(GROUP_BY_STORAGE_KEY);
    return isGroupBy(stored) ? stored : 'none';
  } catch {
    return 'none';
  }
}

export function writeStoredGroupBy(groupBy: BoardGroupBy): void {
  try {
    localStorage.setItem(GROUP_BY_STORAGE_KEY, groupBy);
  } catch {
    // Storage unavailable: the choice still applies for this page view.
  }
}

export function readCollapsedLanes(): Set<string> {
  try {
    const parsed: unknown = JSON.parse(localStorage.getItem(COLLAPSED_LANES_STORAGE_KEY) ?? '[]');
    return new Set(Array.isArray(parsed) ? parsed.filter((k): k is string => typeof k === 'string') : []);
  } catch {
    return new Set();
  }
}

export function writeCollapsedLanes(keys: ReadonlySet<string>): void {
  try {
    localStorage.setItem(COLLAPSED_LANES_STORAGE_KEY, JSON.stringify([...keys]));
  } catch {
    // Storage unavailable: the lanes stay collapsed for this page view.
  }
}
