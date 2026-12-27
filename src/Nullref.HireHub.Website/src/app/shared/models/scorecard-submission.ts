import { ScorecardRatingConstants } from '../../api/models/scorecard-rating-constants';
import { ScorecardSubmissionStatusConstants } from '../../api/models/scorecard-submission-status-constants';

/** Matches ScorecardSubmissionModel (…Features.Scorecard.Models,
 * ScorecardSubmissionController — route `interview-kits/{kitId}/submissions`, keyed by the
 * InterviewKit's own `id`, not by panelId). */
export interface ScorecardSubmission {
  id: string;
  interviewKitId: string;
  interviewerUserId: string;
  status: ScorecardSubmissionStatusConstants;
  overallRecommendation?: ScorecardRatingConstants | null;
  generalNotes?: string | null;
  /** ISO timestamp, UTC. Set once Status === Submitted. */
  submittedAt?: string | null;
  ratings: ScorecardSubmissionRating[];
  answers: ScorecardSubmissionAnswer[];
}

/** Body for PUT /interview-kits/{kitId}/submissions/mine — matches
 * SaveScorecardSubmissionModel. Idempotent upsert while Status == Draft; the server rejects it
 * once the caller's submission is already Submitted. */
export interface SaveScorecardSubmissionPayload {
  overallRecommendation?: ScorecardRatingConstants;
  generalNotes?: string;
  ratings: ScorecardSubmissionRating[];
  answers: ScorecardSubmissionAnswer[];
}

/** Matches ScorecardSubmissionRatingModel. */
export interface ScorecardSubmissionRating {
  scorecardAttributeId: string;
  rating: ScorecardRatingConstants;
}

/** Matches ScorecardSubmissionAnswerModel. */
export interface ScorecardSubmissionAnswer {
  customQuestionId: string;
  answerText: string;
}
