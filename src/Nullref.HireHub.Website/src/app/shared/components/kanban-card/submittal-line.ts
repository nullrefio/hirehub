import { BoardSubmittalSignalModel } from '../../../api/models/board-submittal-signal-model';
import { SubmittalStatusConstants } from '../../../api/models/submittal-status-constants';
import { isUrgentClock, slaClock } from './sla-clock';

/**
 * The kanban card's one line about the newest submittal (Chunk 58a). Pure: the clock is a parameter. Lives with the card, which is a shared component and so may not reach into a feature folder.
 */

/** "Jo Ortiz" becomes "J. Ortiz": the short form the card has room for. A single name stays as it is. */
export function shortName(name: string | null | undefined): string {
  const parts = (name ?? '').trim().split(/\s+/).filter(Boolean);
  if (parts.length === 0) return '';
  if (parts.length === 1) return parts[0];
  return `${parts[0][0].toUpperCase()}. ${parts[parts.length - 1]}`;
}

const DAY_MS = 86_400_000;

/** Whole days from an ISO timestamp (UTC; a missing zone is read as UTC) to `now`, never negative. */
export function daysSince(iso: string, now: Date): number {
  const hasZone = /(Z|[+-]\d{2}:?\d{2})$/i.test(iso);
  const then = new Date(hasZone || !iso.includes('T') ? iso : iso + 'Z');
  if (Number.isNaN(then.getTime())) return 0;
  return Math.max(0, Math.floor((now.getTime() - then.getTime()) / DAY_MS));
}

export interface SubmittalLine {
  /** What the card shows. */
  text: string;
  /** Tooltip: the same in full. */
  title: string;
}

/**
 * The card's one line about the newest submittal: "Sent to J. Ortiz · 3d" while the client has not answered (the days are how long the agency has been waiting), and the answer in words once it has.
 * Null when the application was never sent to a client.
 */
export function submittalLine(latest: BoardSubmittalSignalModel | null | undefined, now: Date = new Date()): SubmittalLine | null {
  if (!latest) return null;
  const who = shortName(latest.contactName);
  const days = daysSince(latest.submittedAt, now);
  const full = latest.contactName ?? 'the client';
  switch (latest.status) {
    case SubmittalStatusConstants.Sent:
    case SubmittalStatusConstants.ClientReviewing: {
      // Chunk 60a: the reply clock joins the line once it is due within 24 hours or late ("Reply due in 4h", "Reply late 1d").
      const clock = slaClock(latest.dueAt, now, 'reply');
      const urgent = isUrgentClock(clock) ? clock : null;
      return {
        text: `Sent to ${who || 'client'} · ${days}d${urgent ? ` · ${urgent.text}` : ''}`,
        title: `Sent to ${full} ${days === 0 ? 'today' : days === 1 ? '1 day ago' : `${days} days ago`}. ${latest.status === SubmittalStatusConstants.ClientReviewing ? 'The client is reviewing.' : 'No answer yet.'}${urgent ? ` ${urgent.title}.` : ''}`,
      };
    }
    case SubmittalStatusConstants.InterviewRequested:
      return { text: `${who || 'Client'} wants to interview`, title: `${full} asked to interview the candidate.` };
    case SubmittalStatusConstants.Accepted:
      return { text: `Accepted by ${who || 'client'}`, title: `${full} accepted the candidate.` };
    case SubmittalStatusConstants.Declined:
      return { text: `Declined by ${who || 'client'}`, title: `${full} passed on the candidate.` };
    case SubmittalStatusConstants.Withdrawn:
      return { text: 'Submittal withdrawn', title: `The submittal to ${full} was withdrawn.` };
    default:
      return null;
  }
}
