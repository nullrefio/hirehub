import { OfferStatusConstants } from '../../api/models/offer-status-constants';

/** Matches OfferModel -- TicketController's /tickets/{id}/offers surface
 * (TIER0-CHUNK11B-SPEC.md §7). compensationAmount/compensationCurrency come back null when the
 * caller lacks Permission.ViewCompensation (server-side masking, not "not entered yet") --
 * render that as an explicit "Hidden" state, never "$null" or "$0". renderedSubject/
 * renderedBody/token are only ever set once status is Extended (the letter is rendered and the
 * candidate token issued at that transition, not before). */
export interface Offer {
  id: string;
  ticketId: string;
  status: OfferStatusConstants;
  compensationAmount: number | null;
  compensationCurrency: string | null;
  startDate: string;
  offerLetterTemplateId: string | null;
  renderedSubject: string | null;
  renderedBody: string | null;
  token: string | null;
  submittedForApprovalAt: string | null;
  approvedByUserId: string | null;
  approvedAt: string | null;
  rejectedByUserId: string | null;
  rejectedAt: string | null;
  rejectionReason: string | null;
  extendedAt: string | null;
  signedByName: string | null;
  signedAt: string | null;
  offerDeclineReasonId: string | null;
  declinedAt: string | null;
  rescindedAt: string | null;
  rescindedReason: string | null;
}

/** Body for POST/PUT .../offers[/{offerId}] -- matches SaveOfferModel. Update (PUT) only
 * succeeds server-side while the offer is still Draft. */
export interface SaveOfferPayload {
  compensationAmount: number;
  compensationCurrency: string;
  startDate: string;
  offerLetterTemplateId?: string | null;
}

/** Matches PendingApprovalOfferModel -- GET /tickets/pending-approval-offers, the tenant-wide
 * offer-approvals queue (staff-facing follow-up, 2026-09-25). compensationAmount/
 * compensationCurrency are masked the same way Offer's own fields are above. Server orders this
 * list oldest-submitted-first (FIFO queue order) -- callers should keep that order, not re-sort
 * it. */
export interface PendingApprovalOffer {
  offerId: string;
  ticketId: string;
  candidateId: string;
  candidateDisplayName: string;
  jobId: string;
  jobTitle: string;
  compensationAmount: number | null;
  compensationCurrency: string | null;
  startDate: string;
  submittedForApprovalAt: string;
}

/** The minimal shape TicketService.getOfferLetterTemplateOptions() exposes for a picker --
 * deliberately not the full OfferLetterTemplateModel (body/subject/version), since a full
 * hand-rolled offer-letter-template model/service is being built separately in parallel. */
export interface OfferLetterTemplateOption {
  id: string;
  name: string;
}
