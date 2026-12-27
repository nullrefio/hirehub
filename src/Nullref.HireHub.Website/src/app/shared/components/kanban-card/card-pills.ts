import { CandidatePendingActionKindConstants } from '../../../api/models/candidate-pending-action-kind-constants';
import { CredentialReadinessModel } from '../../../api/models/credential-readiness-model';
import { CredentialReadinessReasonConstants } from '../../../api/models/credential-readiness-reason-constants';
import { OfferStatusConstants } from '../../../api/models/offer-status-constants';
import { BoardCardSignals } from '../../models/board-signals';
import { isUrgentClock, slaClock } from './sla-clock';
import { IconName } from '../icon/icon';

/** `compact` shows no pills at all (name, bar, dots and avatar only); `detailed` shows them. */
export type CardLayout = 'compact' | 'detailed';

export type CardPillId =
  | 'do-not-return'
  | 'blocked'
  | 'feedback-overdue'
  | 'slot-expiring'
  | 'due'
  | 'automation-failed'
  | 'interview'
  | 'offer'
  | 'readiness'
  | 'candidate-move'
  | 'feedback'
  | 'scorecards'
  | 'other-jobs'
  | 'start-date'
  | 'shift'
  | 'fields-missing'
  | 'tags';

export type CardPillTone = 'flag' | 'danger' | 'warning' | 'success' | 'info' | 'neutral';

export interface CardPill {
  id: CardPillId;
  /** Always text: a pill is never colour alone. */
  label: string;
  /** Tooltip and accessible label. */
  title: string;
  tone: CardPillTone;
  icon?: IconName;
  /** Set when the visible text alone is not enough (Chunk 53a: the readiness pill reads "4/6 ready" but means "2 required credentials missing"). */
  ariaLabel?: string;
}

/** Pills shown on a card before the rest collapse into a "+n" chip. */
export const MAX_VISIBLE_PILLS = 3;

const DAY_MS = 86_400_000;
const HOUR_MS = 3_600_000;

/** Server timestamps are UTC; add the zone if the string carries none so `new Date` never reads
 * them as local time. */
function parseUtc(value: string | null | undefined): Date | null {
  if (!value) return null;
  const hasZone = /(Z|[+-]\d{2}:?\d{2})$/i.test(value);
  const date = new Date(hasZone || !value.includes('T') ? value : value + 'Z');
  return Number.isNaN(date.getTime()) ? null : date;
}

function startOfDay(date: Date): number {
  return new Date(date.getFullYear(), date.getMonth(), date.getDate()).getTime();
}

/** Whole calendar days from `now` to `date` in the viewer's local time (0 = today). */
function calendarDaysBetween(now: Date, date: Date): number {
  return Math.round((startOfDay(date) - startOfDay(now)) / DAY_MS);
}

const TIME_FORMAT: Intl.DateTimeFormatOptions = { hour: 'numeric', minute: '2-digit' };

/** "Today 2:30 PM" / "Tomorrow 9:00 AM"; within the next 6 days "Thu 2:30 PM"; otherwise
 * "Oct 12". */
export function formatInterviewWhen(start: Date, now: Date): string {
  const days = calendarDaysBetween(now, start);
  const time = start.toLocaleTimeString('en-US', TIME_FORMAT);
  if (days <= 0) return `Today ${time}`;
  if (days === 1) return `Tomorrow ${time}`;
  if (days <= 6) return `${start.toLocaleDateString('en-US', { weekday: 'short' })} ${time}`;
  return start.toLocaleDateString('en-US', { month: 'short', day: 'numeric' });
}

function formatShortDate(date: Date): string {
  return date.toLocaleDateString('en-US', { month: 'short', day: 'numeric' });
}

function plural(n: number, one: string, many: string): string {
  return n === 1 ? one : many;
}

export const READINESS_REASON_TEXT: Record<CredentialReadinessReasonConstants, string> = {
  [CredentialReadinessReasonConstants.Missing]: 'missing',
  [CredentialReadinessReasonConstants.Expired]: 'expired',
  [CredentialReadinessReasonConstants.Unverified]: 'not verified yet',
  [CredentialReadinessReasonConstants.ExpiresBeforeEnd]: 'expires before the job ends',
};

/** "BLS (missing), TB test (expired)": what is still outstanding, in the order the server sent it. */
export function describeMissingCredentials(readiness: CredentialReadinessModel): string {
  return readiness.missing.map((m) => `${m.name} (${READINESS_REASON_TEXT[m.reason] ?? 'not ready'})`).join(', ');
}

const OFFER_PILLS: Record<OfferStatusConstants, { label: string; tone: CardPillTone }> = {
  [OfferStatusConstants.Draft]: { label: 'Offer draft', tone: 'neutral' },
  [OfferStatusConstants.PendingApproval]: { label: 'Offer pending approval', tone: 'warning' },
  [OfferStatusConstants.Approved]: { label: 'Offer approved', tone: 'info' },
  [OfferStatusConstants.Extended]: { label: 'Offer extended', tone: 'info' },
  [OfferStatusConstants.Accepted]: { label: 'Offer accepted', tone: 'success' },
  [OfferStatusConstants.Declined]: { label: 'Offer declined', tone: 'warning' },
  [OfferStatusConstants.Rescinded]: { label: 'Offer rescinded', tone: 'neutral' },
  [OfferStatusConstants.Rejected]: { label: 'Offer not approved', tone: 'warning' },
};

/**
 * The signal pills for one card, in priority order (BOARD-SIGNALS-PLAN.md, Chunk 52b). Pure: the
 * clock is a parameter. Returns every pill that applies; the card shows the first
 * MAX_VISIBLE_PILLS and a "+n" chip for the rest (see splitCardPills).
 *
 * Priority: 0 Do Not Return (Chunk 67b; always first, never part of a company's pill choice), 1 blocked, 2 feedback overdue, 3 slot pick expiring within 24h, 3b due time (Chunk 60a: due within 24h or late), 4 automation
 * failed, 5 next interview, 6 offer status (6b credential readiness), 7 candidate's move, 8 feedback x/y, 9 scorecard tally,
 * 10 "In N jobs", 11 start date within 30 days, 12 shift, 13 required fields missing, 14 tags.
 *
 * No signal carries demographic data, so no pill can.
 *
 * `companyPills` (Chunk 52d) is the company's chosen layout; when it is set, only those pills show, in that order (see below).
 */
export function pickCardPills(
  signals: BoardCardSignals | null | undefined,
  layout: CardLayout = 'detailed',
  now: Date = new Date(),
  companyPills?: readonly CardPillId[] | null,
): CardPill[] {
  if (!signals || layout === 'compact') return [];
  const all = allCardPills(signals, now);
  // Chunk 67b: a Do Not Return match is a warning no layout may hide, so it leads whichever way the pills are chosen (and still uses one of the visible slots).
  const dnr = all.filter((p) => p.id === 'do-not-return');
  if (!companyPills || companyPills.length === 0) return all;
  // Chunk 52d, the company's own layout: only the pills it chose, in the order it chose them. Blocked is a state a card must never hide
  // (Chunk 52c), so it is shown first whether or not the company listed it.
  const blocked = all.filter((p) => p.id === 'blocked');
  const rest = companyPills
    .filter((id) => id !== 'blocked' && id !== 'do-not-return')
    .map((id) => all.find((p) => p.id === id))
    .filter((p): p is CardPill => !!p);
  return [...dnr, ...blocked, ...rest];
}

/** "Do Not Return at St. Mary's (facility), set 2026-09-12." becomes "DNR at St. Mary's"; "... at any Mercy Health facility (client) ..." becomes "DNR at Mercy Health". */
export function dnrPillLabel(message: string): string {
  const m = /^Do Not Return at (?:any )?(.+?)(?: facility)? \((?:facility|client)\)/i.exec(message.trim());
  return m ? `DNR at ${m[1]}` : 'Do Not Return';
}

/** Every pill that applies to the card, in the default priority order. */
function allCardPills(signals: BoardCardSignals, now: Date): CardPill[] {
  const pills: CardPill[] = [];

  // 0. Do Not Return (Chunk 67b): the label names the first match, the tooltip lists them all. Danger tone with the ban icon and the words "DNR at": never colour alone.
  const dnrMessages = signals.doNotReturn ?? [];
  if (dnrMessages.length > 0) {
    pills.push({
      id: 'do-not-return',
      label: dnrPillLabel(dnrMessages[0]),
      title: dnrMessages.join('\n'),
      ariaLabel: dnrMessages.join(' '),
      tone: 'danger',
      icon: 'alert-triangle',
    });
  }

  // 1. Blocked (Chunk 52c): a flag pill that shows the reason. Its own tone (--color-flag-soft), so it can never be
  // mistaken for the neutral "Flagged" integrity badge or for a danger pill.
  if (signals.blockedReason) {
    pills.push({
      id: 'blocked',
      label: `Blocked: ${signals.blockedReason}`,
      title: `Blocked: ${signals.blockedReason}`,
      tone: 'flag',
      icon: 'flag',
    });
  }

  // 2. Feedback overdue.
  if (signals.feedbackOverdue) {
    const missing = Math.max(0, (signals.feedbackExpected ?? 0) - (signals.feedbackSubmitted ?? 0));
    const reminders = signals.feedbackRemindersSent;
    const parts = [`${missing} ${plural(missing, 'scorecard is', 'scorecards are')} outstanding`];
    if (reminders > 0) parts.push(`${reminders} ${plural(reminders, 'reminder', 'reminders')} sent`);
    pills.push({
      id: 'feedback-overdue',
      label: 'Feedback overdue',
      title: `Interview feedback overdue: ${parts.join(', ')}`,
      tone: 'danger',
      icon: 'hourglass',
    });
  }

  // 3. Slot pick expiring within 24 hours.
  const slotExpires = parseUtc(signals.slotOfferExpiresAt);
  if (slotExpires) {
    const msLeft = slotExpires.getTime() - now.getTime();
    if (msLeft <= DAY_MS) {
      const hours = Math.max(1, Math.ceil(msLeft / HOUR_MS));
      pills.push({
        id: 'slot-expiring',
        label: msLeft <= 0 ? 'Slot pick expired' : `Slot pick expires in ${hours}h`,
        title:
          msLeft <= 0
            ? 'The candidate has not picked an interview time and the offered slots have expired'
            : `The candidate has not picked an interview time yet; the offered slots expire in about ${hours} ${plural(hours, 'hour', 'hours')}`,
        tone: 'warning',
        icon: 'hourglass',
      });
    }
  }

  // 3b. The SLA clock (Chunk 60a): only when the ticket is due to leave its stage within 24 hours or is late. "Due in 6h", "Due today", "Late 2d": text and an icon, never colour alone.
  const clock = slaClock(signals.dueAt, now);
  if (isUrgentClock(clock)) {
    pills.push({
      id: 'due',
      label: clock.text,
      title: clock.title,
      tone: clock.tone === 'danger' ? 'danger' : 'warning',
      icon: clock.icon,
    });
  }

  // 4. Automation failed.
  if (signals.automationFailed) {
    pills.push({
      id: 'automation-failed',
      label: 'Automation failed',
      title: 'The latest automation run on this card had an action that failed (last 7 days)',
      tone: 'danger',
      icon: 'zap',
    });
  }

  // 5. Next interview.
  const interview = parseUtc(signals.nextInterviewStart);
  if (interview) {
    const when = formatInterviewWhen(interview, now);
    pills.push({
      id: 'interview',
      label: when,
      title: `Next interview: ${when}`,
      tone: 'info',
      icon: 'calendar',
    });
  }

  // 6. Offer status (never the amount: the API does not send it).
  if (signals.offerStatus) {
    const offer = OFFER_PILLS[signals.offerStatus];
    if (offer) {
      pills.push({
        id: 'offer',
        label: offer.label,
        title: offer.label,
        tone: offer.tone,
        icon: 'file-text',
      });
    }
  }

  // 6b. Credential readiness (Chunk 53a): "4/6 ready", with what is missing in the tooltip. Absent when the job requires nothing.
  const readiness = signals.readiness;
  if (readiness && readiness.required > 0) {
    const ready = readiness.satisfied >= readiness.required;
    const outstanding = readiness.required - readiness.satisfied;
    const title = ready
      ? `All ${readiness.required} required ${plural(readiness.required, 'credential is', 'credentials are')} ready`
      : `${readiness.satisfied} of ${readiness.required} required credentials ready. Outstanding: ${describeMissingCredentials(readiness)}`;
    pills.push({
      id: 'readiness',
      label: `${readiness.satisfied}/${readiness.required} ready`,
      title,
      ariaLabel: ready ? title : `${outstanding} required ${plural(outstanding, 'credential', 'credentials')} not ready. ${title}`,
      tone: ready ? 'success' : 'warning',
      icon: ready ? 'shield-check' : 'alert-triangle',
    });
  }

  // 7. Candidate's move.
  if (signals.pendingCandidateAction) {
    const picking = signals.pendingCandidateAction === CandidatePendingActionKindConstants.ScheduleInterview;
    pills.push({
      id: 'candidate-move',
      label: picking ? 'Candidate to pick a time' : 'Candidate to answer offer',
      title: picking
        ? "Waiting on the candidate: they have interview slots to choose from"
        : 'Waiting on the candidate: they have an offer to respond to',
      tone: 'neutral',
      icon: 'user-arrow',
    });
  }

  // 8. Feedback x/y.
  const expected = signals.feedbackExpected ?? 0;
  if (expected > 0) {
    const submitted = signals.feedbackSubmitted ?? 0;
    pills.push({
      id: 'feedback',
      label: `Feedback ${submitted}/${expected}`,
      title: `${submitted} of ${expected} interviewer ${plural(expected, 'scorecard', 'scorecards')} submitted`,
      tone: submitted >= expected ? 'success' : 'neutral',
      icon: 'clipboard',
    });
  }

  // 9. Scorecard tally (the server withholds it when the viewer may not see it).
  const yes = signals.scorecardYesCount;
  const no = signals.scorecardNoCount;
  if (yes != null && no != null) {
    pills.push({
      id: 'scorecards',
      label: `${yes} yes / ${no} no`,
      title: `Scorecard recommendations: ${yes} yes, ${no} no`,
      tone: yes > no ? 'success' : no > yes ? 'danger' : 'neutral',
      icon: 'thumbs-up',
    });
  }

  // 10. "In N jobs": this card plus the candidate's other live applications.
  if (signals.otherActiveApplicationCount > 0) {
    const others = signals.otherActiveApplicationCount;
    pills.push({
      id: 'other-jobs',
      label: `In ${others + 1} jobs`,
      title: `This candidate is also active on ${others} other ${plural(others, 'job', 'jobs')}`,
      tone: 'neutral',
      icon: 'layers',
    });
  }

  // 11. Start date within 30 days (the offer's date wins over the job's).
  const start = parseUtc(signals.offerStartDate) ?? parseUtc(signals.jobStartDate);
  if (start) {
    const days = calendarDaysBetween(now, start);
    if (days >= 0 && days <= 30) {
      const when = formatShortDate(start);
      pills.push({
        id: 'start-date',
        label: `Starts ${when}`,
        title: days === 0 ? 'Start date is today' : `Start date ${when} (in ${days} ${plural(days, 'day', 'days')})`,
        tone: 'neutral',
        icon: 'rocket',
      });
    }
  }

  // 12. Shift.
  const shift = signals.jobShift?.trim();
  if (shift) {
    pills.push({
      id: 'shift',
      label: shift,
      title: `Shift: ${shift}`,
      tone: 'neutral',
      icon: /night|noc|overnight|evening/i.test(shift) ? 'moon' : 'sun',
    });
  }

  // 13. Required fields missing.
  if (signals.requiredFieldsMissingCount > 0) {
    const n = signals.requiredFieldsMissingCount;
    pills.push({
      id: 'fields-missing',
      label: `${n} ${plural(n, 'field', 'fields')} missing`,
      title: `${n} required ${plural(n, 'field is', 'fields are')} empty on this card`,
      tone: 'warning',
      icon: 'file-x',
    });
  }

  // 14. Tags (one pill: the first tag, "+k" for the rest).
  if (signals.tags.length > 0) {
    const extra = signals.tags.length - 1 + Math.max(0, signals.tagOverflowCount);
    pills.push({
      id: 'tags',
      label: extra > 0 ? `${signals.tags[0]} +${extra}` : signals.tags[0],
      title: `Tags: ${signals.tags.join(', ')}${signals.tagOverflowCount > 0 ? ` and ${signals.tagOverflowCount} more` : ''}`,
      tone: 'neutral',
    });
  }

  return pills;
}

export interface SplitPills {
  visible: CardPill[];
  overflow: CardPill[];
  /** Label of the "+n" chip; empty when nothing overflows. */
  overflowLabel: string;
  /** Tooltip of the "+n" chip: lists the hidden pills. */
  overflowTitle: string;
}

/** Takes the first `max` pills and describes the "+n" chip for the rest. */
export function splitCardPills(pills: CardPill[], max: number = MAX_VISIBLE_PILLS): SplitPills {
  const visible = pills.slice(0, max);
  const overflow = pills.slice(max);
  return {
    visible,
    overflow,
    overflowLabel: overflow.length > 0 ? `+${overflow.length}` : '',
    overflowTitle: overflow.map((p) => p.title).join('\n'),
  };
}
