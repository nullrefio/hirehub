import { InterviewPanelStatusConstants } from '../../api/models/interview-panel-status-constants';

/** Matches InterviewPanelModel (…Features.Interview.Models, TicketController's
 * /tickets/{id}/interview-panels surface, TIER0-CHUNK10-SPEC.md §0 Decision 9). */
export interface InterviewPanel {
  id: string;
  ticketId: string;
  status: InterviewPanelStatusConstants;
  /** ISO timestamp, UTC. */
  scheduledStart: string;
  /** ISO timestamp, UTC. */
  scheduledEnd: string;
  location?: string | null;
  notes?: string | null;
  interviewSlotOfferId?: string | null;
  participantUserIds: string[];
}

/** Body for POST/PUT /tickets/{id}/interview-panels[/{panelId}] — matches
 * SaveInterviewPanelModel. Server validates scheduledEnd > scheduledStart, at least one
 * participant, no duplicate participant ids, and that every participant's JobRole on the
 * ticket's job is Interviewer or HiringManager. */
export interface SaveInterviewPanelPayload {
  scheduledStart: string;
  scheduledEnd: string;
  location?: string;
  notes?: string;
  participantUserIds: string[];
}
