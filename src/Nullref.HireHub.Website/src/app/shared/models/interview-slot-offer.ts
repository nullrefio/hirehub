import { InterviewSlotOfferStatusConstants } from '../../api/models/interview-slot-offer-status-constants';

/** Matches InterviewSlotOptionModel (…Features.Interview.Models). */
export interface InterviewSlotOption {
  id: string;
  start: string;
  end: string;
  wasSelected: boolean;
}

/** Matches InterviewSlotOfferModel — TicketController's /tickets/{id}/interview-slot-offers
 * surface (TIER0-CHUNK10-SPEC.md §0 Decision 9/§7). token is always present here (staff-facing);
 * the anonymous PublicInterviewSlotOfferModel withholds it (the URL already carries it). */
export interface InterviewSlotOffer {
  id: string;
  ticketId: string;
  token: string;
  status: InterviewSlotOfferStatusConstants;
  expiresAt: string;
  createdByUserId: string;
  participantUserIds: string[];
  options: InterviewSlotOption[];
}

/** One candidate-facing time option's input shape, matches InterviewSlotOptionInputModel. */
export interface InterviewSlotOptionInput {
  start: string;
  end: string;
}

/** Body for POST /tickets/{id}/interview-slot-offers — matches SaveInterviewSlotOfferModel.
 * Server validates expiresAt in the future, at least one participant, no duplicate participant
 * ids, 1-10 options, and every option's end > start. */
export interface SaveInterviewSlotOfferPayload {
  expiresAt: string;
  participantUserIds: string[];
  options: InterviewSlotOptionInput[];
}
