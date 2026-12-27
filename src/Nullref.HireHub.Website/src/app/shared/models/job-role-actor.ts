import { JobRoleConstants } from '../../api/models/job-role-constants';

/** Matches JobRoleActorModel (…Features.Job.Models, JobController's GET /jobs/{id}/actors —
 * [HasPermission(ManageJobs)], see shared/services/job-role-actor.service.ts's own doc comment
 * for the permission-scoping gap this implies for a plain-EditCandidates scheduler). */
export interface JobRoleActor {
  id: string;
  jobId: string;
  jobRole: JobRoleConstants;
  userId: string;
}
