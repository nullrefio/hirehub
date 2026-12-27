/** Matches JobKickoffModel (…Features.JobKickoff.Models, TIER0-CHUNK19-SPEC.md) — GET/POST/PUT
 * /jobs/{id}/kickoff and every sign-off action's response shape. `isFullySignedOff` is computed
 * server-side (true iff all three `...ApprovedAt` fields are set) and is purely informational
 * here — JobKickoff gates nothing else in this codebase. */
export interface JobKickoff {
  id: string;
  jobId: string;
  objectives: string;
  qualifications: string;
  hiringManagerApprovedAt?: string | null;
  hiringManagerApprovedByUserId?: string | null;
  recruiterApprovedAt?: string | null;
  recruiterApprovedByUserId?: string | null;
  coordinatorApprovedAt?: string | null;
  coordinatorApprovedByUserId?: string | null;
  isFullySignedOff: boolean;
}

/** Matches SaveJobKickoffModel — body for POST/PUT /jobs/{id}/kickoff. Both fields are required,
 * non-empty (server rejects blank/whitespace-only); no client-side duplicate of that check
 * beyond a plain `Validators.required`, letting a server rejection surface via
 * extractServerErrorMessage like every other write in this app. */
export interface SaveJobKickoffPayload {
  objectives: string;
  qualifications: string;
}
