/** Matches CandidateModel (…Features.Candidate.Models). */
export interface Candidate {
  id: string;
  firstName: string;
  lastName: string;
  email?: string | null;
  phone?: string | null;
  source?: string | null;
  resumeUrl?: string | null;
  /** Original uploaded filename, for display — ResumeUrl alone is an opaque storage key. */
  resumeFileName?: string | null;
  /** Free-text, tenant-defined labels. Only ever mutated via addTag/removeTag, never via
   * update() (CandidateModel.Tags, TIER0-CHUNK8-SPEC.md §0 Decisions 9/10). */
  tags: string[];
  /** Chunk 68a: where the candidate lives. City, state and ZIP only, never a street address; the ZIP gives the map point, it never fills or checks the state. */
  homeCity?: string | null;
  homeState?: string | null;
  homePostalCode?: string | null;
  /** True when the ZIP was found, so distances and maps can include the candidate. There are no coordinates on the wire. */
  hasHomePoint: boolean;
  /** Only filled by the radius search (Chunk 68c). */
  distanceMiles?: number | null;
}

/** Body for PUT /candidates/{id}/home-location (Chunk 68a): replaces all three; blank clears. */
export interface SetHomeLocationPayload {
  homeCity?: string | null;
  homeState?: string | null;
  homePostalCode?: string | null;
}

/** Body for PUT /candidates/{id} — full replace. Every field must be sent on every call, or the
 * server clears whatever is omitted (UpdateCandidateModel has no partial-update semantics). */
export interface UpdateCandidatePayload {
  firstName: string;
  lastName: string;
  email?: string | null;
  phone?: string | null;
  source?: string | null;
  resumeUrl?: string | null;
}

/** Body for POST /candidates/refer (TIER0-CHUNK14-SPEC.md §0 Decisions 7-9, Chunk 14
 * Part B) -- deliberately carries no `source` field: the server always sets
 * Candidate.Source = "Referral" unconditionally for this endpoint, never caller-supplied
 * (CandidateService.Refer). See shared/services/candidate.service.ts's refer() for why this
 * one call is not gated behind any permission, unlike every other method on that service. */
export interface ReferCandidatePayload {
  firstName: string;
  lastName: string;
  email?: string;
  phone?: string;
  note?: string;
}

/** Matches CandidateNoteModel. One append-only note on a candidate (GET/POST
 * /candidates/{id}/notes). */
export interface CandidateNote {
  id: string;
  candidateId: string;
  authorUserId: string;
  body: string;
  createdTimestamp: string;
}

/** Matches CandidateTimelineEventTypeConstants — serialized as its string name, not its
 * underlying ordinal, per the global JsonStringEnumConverter registered in Program.cs. */
export type CandidateTimelineEventType = 'Created' | 'SourceChanged' | 'Applied' | 'StageChanged';

/** Matches CandidateTimelineEventModel (GET /candidates/{id}/timeline, already chronologically
 * ordered). Description is already human-readable server-side — don't rebuild it client-side. */
export interface CandidateTimelineEvent {
  occurredAt: string;
  eventType: CandidateTimelineEventType;
  description: string;
  jobId?: string | null;
  jobTitle?: string | null;
  ticketId?: string | null;
}

/** Matches ParsedResumeFieldsModel — best-effort fields extracted from an uploaded resume.
 * Any/all may be absent; a resume upload never fails just because parsing did. */
export interface ParsedResumeFields {
  firstName?: string | null;
  lastName?: string | null;
  email?: string | null;
  phone?: string | null;
  homeCity?: string | null;
  homeState?: string | null;
  homePostalCode?: string | null;
}

/** Matches CandidateResumeUploadResultModel (POST /candidates/{id}/resume response). */
export interface CandidateResumeUploadResult {
  candidate: Candidate;
  parsedFields?: ParsedResumeFields | null;
}
