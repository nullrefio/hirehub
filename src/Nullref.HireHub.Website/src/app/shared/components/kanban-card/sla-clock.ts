import { BoardDueStateConstants } from '../../../api/models/board-due-state-constants';
import { IconName } from '../icon/icon';

/**
 * The SLA clock as a person reads it (Chunk 60a): "Due in 6h", "Due today", "Late 2d". Pure: the clock is a parameter. The state rule is the server's
 * (SlaClock.State in Services.Core): late once the due moment has passed, due soon when less than 24 hours remain, otherwise on track. The state is
 * worked out here again from the due time and the viewer's clock, so a board left open for hours keeps counting down instead of showing what the
 * server saw when it was loaded. The words and the icon always come together: a clock is never colour alone.
 */

const MINUTE_MS = 60_000;
const HOUR_MS = 3_600_000;
const DAY_MS = 86_400_000;

/** `stage` is the ticket's time in its stage; `reply` is the client's answer to a submittal. */
export type SlaSubject = 'stage' | 'reply';

export interface SlaClock {
  state: BoardDueStateConstants;
  /** Short text for a pill or a grid cell: "Due in 6h", "Late 2d". */
  text: string;
  /** Tooltip and accessible label: the same in full, with the due time. */
  title: string;
  tone: 'danger' | 'warning' | 'neutral';
  icon: IconName;
}

/** Server timestamps are UTC; a string with no zone is read as UTC so `new Date` never takes it for local time. */
export function parseDueAt(value: string | null | undefined): Date | null {
  if (!value) return null;
  const hasZone = /(Z|[+-]\d{2}:?\d{2})$/i.test(value);
  const date = new Date(hasZone || !value.includes('T') ? value : value + 'Z');
  return Number.isNaN(date.getTime()) ? null : date;
}

/** The server's boundaries: late only after the due moment, due soon below 24 hours remaining (exactly 24 hours is still on track). */
export function dueStateAt(due: Date, now: Date): BoardDueStateConstants {
  const remaining = due.getTime() - now.getTime();
  if (remaining < 0) return BoardDueStateConstants.Late;
  return remaining < DAY_MS ? BoardDueStateConstants.DueSoon : BoardDueStateConstants.OnTrack;
}

function sameLocalDay(a: Date, b: Date): boolean {
  return a.getFullYear() === b.getFullYear() && a.getMonth() === b.getMonth() && a.getDate() === b.getDate();
}

function whenText(due: Date): string {
  return `${due.toLocaleDateString('en-US', { month: 'short', day: 'numeric' })}, ${due.toLocaleTimeString('en-US', { hour: 'numeric', minute: '2-digit' })}`;
}

/** The clock for a due time, or null when there is none (a stage with no target, an on-hold or closed stage, an answered submittal). */
export function slaClock(dueAt: string | null | undefined, now: Date = new Date(), subject: SlaSubject = 'stage'): SlaClock | null {
  const due = parseDueAt(dueAt);
  if (!due) return null;

  const state = dueStateAt(due, now);
  const remaining = due.getTime() - now.getTime();
  const label = subject === 'reply' ? 'Reply' : '';
  const prefix = (word: string) => (label ? `${label} ${word.toLowerCase()}` : word);
  const what = subject === 'reply' ? "The client's answer" : 'This ticket';

  if (state === BoardDueStateConstants.Late) {
    const late = -remaining;
    const days = Math.floor(late / DAY_MS);
    const hours = Math.floor(late / HOUR_MS);
    const text = days >= 1 ? `${days}d` : hours >= 1 ? `${hours}h` : `${Math.max(1, Math.floor(late / MINUTE_MS))}m`;
    return {
      state,
      text: `${prefix('Late')} ${text}`,
      title: `${what} was due ${whenText(due)}, ${text} ago`,
      tone: 'danger',
      icon: 'alert-triangle',
    };
  }

  if (state === BoardDueStateConstants.DueSoon) {
    let text: string;
    if (remaining === 0) text = 'now';
    else if (remaining < HOUR_MS) text = `in ${Math.ceil(remaining / MINUTE_MS)}m`;
    else if (remaining <= 6 * HOUR_MS) text = `in ${Math.ceil(remaining / HOUR_MS)}h`;
    else text = sameLocalDay(due, now) ? 'today' : 'tomorrow';
    return { state, text: `${prefix('Due')} ${text}`, title: `${what} is due ${whenText(due)}`, tone: 'warning', icon: 'hourglass' };
  }

  const days = Math.floor(remaining / DAY_MS);
  return { state, text: `${prefix('Due')} in ${days}d`, title: `${what} is due ${whenText(due)}`, tone: 'neutral', icon: 'hourglass' };
}

/** Only the clocks worth interrupting a card for: due within 24 hours, or late. */
export function isUrgentClock(clock: SlaClock | null): clock is SlaClock {
  return !!clock && clock.state !== BoardDueStateConstants.OnTrack;
}
