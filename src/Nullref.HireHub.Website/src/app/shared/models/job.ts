import { CompensationPeriodConstants } from '../../api/models/compensation-period-constants';

/** Matches JobModel (…Features.Job.Models). */
export interface Job {
  id: string;
  title: string;
  isOpen: boolean;
  isConfidential: boolean;
  pipelineId: string;
  description?: string | null;
  location?: string | null;
  /** The clinical specialty as free text (Chunk 55d reads it to filter the job list). */
  specialty?: string | null;
  isPosted: boolean;
  postedAt?: string | null;
  recruiterUserId?: string | null;
  /** Chunk 52d: the job's colour on the board, a palette key (violet, cyan, ...), or null for none. */
  color?: string | null;
  compensationMin?: number | null;
  compensationMax?: number | null;
  compensationCurrency?: string | null;
  compensationPeriod?: CompensationPeriodConstants | null;
  /** Set when an integration client owns the job (its content, status and posting come from the client's pushes). */
  integrationClientId?: string | null;
  integrationClientName?: string | null;
  /** Where the job is applied for when it is not applied for through HireHub. */
  externalUrl?: string | null;
  /** Chunk 57a: the facility's name as text (older jobs may have only this) and the facility record with its client. */
  facility?: string | null;
  facilityId?: string | null;
  clientId?: string | null;
  clientName?: string | null;
}

/** Body for POST /jobs (JobController.Create). Mirrors CreateJobModel
 * (…Features.Job.Models) member-for-member -- pipelineId/isConfidential exist only here,
 * never on UpdateJobPayload below: both are immutable after creation server-side
 * (CreateJobModel/UpdateJobModel confirmed directly against the real C# source). Leaving
 * pipelineId unset means "use the tenant's default pipeline" server-side. */
export interface CreateJobPayload {
  title: string;
  pipelineId?: string | null;
  isConfidential: boolean;
  description?: string | null;
  location?: string | null;
  compensationMin?: number | null;
  compensationMax?: number | null;
  compensationCurrency?: string | null;
  compensationPeriod?: CompensationPeriodConstants | null;
  /** Filled from a setup-wizard sample job (CreateJobModel accepts them on create only; UpdateJobModel has neither). */
  summary?: string | null;
  employmentType?: string | null;
  /** Palette key, or null for none (Chunk 52d). */
  color?: string | null;
  /** Chunk 57a: the facility the job is at (a facility record; the server writes its name into the job's text facility). */
  facilityId?: string | null;
}

/** Body for PUT /jobs/{id} (JobController.Update). Mirrors UpdateJobModel
 * (…Features.Job.Models) member-for-member -- no pipelineId/isConfidential (see
 * CreateJobPayload above). Both CreateJobModel.Validate() and UpdateJobModel.Validate() enforce
 * that compensationMin/Max/Currency/Period are set together or all left null, Min <= Max, both
 * >= 0, and Currency exactly 3 characters when set -- mirrored client-side in job-form.ts
 * rather than relied on server-side alone, per Website/AGENTS.md's Chunk 23 design note. */
export interface UpdateJobPayload {
  title: string;
  description?: string | null;
  location?: string | null;
  /** Palette key, or null for none (Chunk 52d). The update replaces the colour, so the form always sends it. */
  color?: string | null;
  compensationMin?: number | null;
  compensationMax?: number | null;
  compensationCurrency?: string | null;
  compensationPeriod?: CompensationPeriodConstants | null;
  /** Chunk 57a: null leaves the job's facility as it is (so an older client never wipes it); `clearFacility` removes it. */
  facilityId?: string | null;
  clearFacility?: boolean;
}

/** A sample job of the first-run setup wizard (JobTemplateModel). The pay range is deliberately absent. */
export interface JobTemplate {
  key: string;
  /** Key of the pipeline template (industry) the sample belongs to. */
  pipelineTemplateKey: string;
  title: string;
  summary: string;
  /** Plain text. */
  description: string;
  employmentType: string;
}
