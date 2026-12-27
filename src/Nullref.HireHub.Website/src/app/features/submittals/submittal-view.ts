import { ClientContactModel } from '../../api/models/client-contact-model';
import { SubmittalStatusConstants } from '../../api/models/submittal-status-constants';
import { IconName } from '../../shared/components/icon/icon';

/**
 * Pure helpers behind the Submitted-to-client dialog, the ticket drawer's Submittals section and the kanban card's one-line summary (Chunk 58a).
 * A status is always words plus an icon, never colour alone.
 */

export interface SubmittalStatusView {
  label: string;
  icon: IconName;
  /** One short sentence for the tooltip and screen readers. */
  hint: string;
}

const STATUS: Record<SubmittalStatusConstants, SubmittalStatusView> = {
  [SubmittalStatusConstants.Sent]: { label: 'Sent', icon: 'send', hint: 'Sent to the client. No answer yet.' },
  [SubmittalStatusConstants.ClientReviewing]: { label: 'Client reviewing', icon: 'hourglass', hint: 'The client has it and is looking at it.' },
  [SubmittalStatusConstants.InterviewRequested]: { label: 'Interview requested', icon: 'calendar', hint: 'The client wants to interview the candidate.' },
  [SubmittalStatusConstants.Declined]: { label: 'Declined', icon: 'x', hint: 'The client passed on the candidate.' },
  [SubmittalStatusConstants.Withdrawn]: { label: 'Withdrawn', icon: 'arrow-left', hint: 'We took the candidate back; the client did not answer.' },
  [SubmittalStatusConstants.Accepted]: { label: 'Accepted', icon: 'thumbs-up', hint: 'The client accepted the candidate.' },
};

export function statusView(status: SubmittalStatusConstants): SubmittalStatusView {
  return STATUS[status];
}

/** The statuses a person can set from the drawer, in the order a submittal usually moves through them. */
export const STATUS_OPTIONS: readonly SubmittalStatusConstants[] = [
  SubmittalStatusConstants.Sent,
  SubmittalStatusConstants.ClientReviewing,
  SubmittalStatusConstants.InterviewRequested,
  SubmittalStatusConstants.Accepted,
  SubmittalStatusConstants.Declined,
  SubmittalStatusConstants.Withdrawn,
];

/** Still waiting for the client: sent, or the client has it and has not answered. */
export function isAwaitingClient(status: SubmittalStatusConstants): boolean {
  return status === SubmittalStatusConstants.Sent || status === SubmittalStatusConstants.ClientReviewing;
}

export function contactLabel(contact: Pick<ClientContactModel, 'firstName' | 'lastName' | 'title' | 'facilityName' | 'isPrimary'>): string {
  const parts = [`${contact.firstName} ${contact.lastName}`.trim()];
  if (contact.title) parts.push(contact.title);
  if (contact.facilityName) parts.push(contact.facilityName);
  return parts.join(', ') + (contact.isPrimary ? ' (primary)' : '');
}

export function money(value: number | null | undefined): string {
  return value === null || value === undefined ? '—' : `$${value.toFixed(2)}`;
}

/** An optional rate field: empty is null, anything else a non-negative number, or `invalid` when it is not one. */
export function parseRate(raw: string | number | null | undefined): { value: number | null; invalid: boolean } {
  if (raw === null || raw === undefined || String(raw).trim() === '') return { value: null, invalid: false };
  const n = Number(raw);
  return Number.isFinite(n) && n >= 0 ? { value: n, invalid: false } : { value: null, invalid: true };
}
