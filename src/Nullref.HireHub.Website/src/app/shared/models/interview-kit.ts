/** Matches InterviewKitModel (…Features.Scorecard.Models, InterviewKitController — route
 * `interview-panels/{panelId}/kit`, ManageJobs-gated for write, panel-scoped ViewCandidates for
 * read). Keyed by panelId in the route, but carries its own `id` — every ScorecardSubmission
 * write is keyed by THIS `id` (see shared/services/scorecard-submission.service.ts), not by
 * panelId. */
export interface InterviewKit {
  id: string;
  interviewPanelId: string;
  name?: string | null;
  focusAttributeIds: string[];
  customQuestions: CustomQuestion[];
}

/** Body for POST/PUT /interview-panels/{panelId}/kit — matches SaveInterviewKitModel. Server
 * rejects more than SaveInterviewKitModel.MaxFocusAttributes (6) focus attribute ids, duplicate
 * ids, and any id that doesn't belong to the job's own scorecard. */
export interface SaveInterviewKitPayload {
  name?: string;
  focusAttributeIds: string[];
  customQuestions: SaveCustomQuestion[];
}

/** Matches CustomQuestionModel. */
export interface CustomQuestion {
  id: string;
  interviewKitId: string;
  text: string;
  scorecardAttributeId?: string | null;
}

/** Matches SaveCustomQuestionModel — scorecardAttributeId is optional: a purely free-form
 * question with no attribute tag is valid. */
export interface SaveCustomQuestion {
  text: string;
  scorecardAttributeId?: string;
}

/** Matches ScorecardAttributeCoverageModel (GET
 * /tickets/{ticketId}/scorecard-attribute-coverage) — informational only, never a hard
 * validation gate. */
export interface ScorecardAttributeCoverage {
  scorecardAttributeId: string;
  name: string;
  coverageCount: number;
}
