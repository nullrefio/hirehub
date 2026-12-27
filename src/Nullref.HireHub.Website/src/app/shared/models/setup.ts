/** GET /setup/status (SetupStatusModel): every flag is computed server-side from existing data. */
export interface SetupStatus {
  companyProfileDone: boolean;
  pipelineReady: boolean;
  firstJobCreated: boolean;
  firstJobPosted: boolean;
  teammateAdded: boolean;
  /** The tenant's career site, or null/absent when the deployment has no PublicSiteBaseUrl. */
  careerSiteUrl?: string | null;
}
