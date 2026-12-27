import { CompensationPeriodConstants } from '../../api/models/compensation-period-constants';

/**
 * Mirrors JobPostingSnapshotModel (Nullref.HireHub.Services.Core.Features.Job.Models,
 * TIER0-CHUNK21-SPEC.md), member-for-member -- confirmed directly against the real generated
 * api/models/job-posting-snapshot-model.ts before writing this file, not assumed.
 * CompensationPeriodConstants is imported directly from api/models/ rather than redeclared -- the
 * same precedented exception to "feature code never imports api/" that shared/models/
 * record-keeping.ts's LegalHoldScopeConstants/RecordClassConstants and shared/models/
 * automation.ts's own enum imports already establish for this app.
 *
 * One append-only row captured every time a job's Posted event fires (JobService.RecordEvent),
 * preserving the job posting's title/description/location/compensation as it appeared at that
 * moment for compliance purposes. Read-only -- no create/update/delete payload exists for this
 * type; JobService.GetPostingHistory is the only route that ever returns it. The compensation
 * fields were added to the real model by a later chunk than JobPostingSnapshot itself, so older
 * snapshots (and jobs with no compensation range configured at capture time) may carry none of
 * them.
 */
export interface JobPostingSnapshot {
  id: string;
  jobId: string;
  capturedAt: string;
  title: string;
  description?: string | null;
  location?: string | null;
  compensationMin?: number | null;
  compensationMax?: number | null;
  compensationCurrency?: string | null;
  compensationPeriod?: CompensationPeriodConstants | null;
}
