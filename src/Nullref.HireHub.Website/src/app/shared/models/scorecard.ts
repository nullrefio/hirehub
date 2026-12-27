/** Matches ScorecardModel (…Features.Job.Models). */
export interface Scorecard {
  id: string;
  jobId: string;
  name: string;
  categories: ScorecardCategory[];
}

/** Matches SaveScorecardModel — body for POST/PUT /jobs/{id}/scorecard. */
export interface SaveScorecardPayload {
  name: string;
}

/** Matches ScorecardCategoryModel (…Features.Job.Models). */
export interface ScorecardCategory {
  id: string;
  scorecardId: string;
  name: string;
  displayOrder: number;
  attributes: ScorecardAttribute[];
}

/** Matches SaveScorecardCategoryModel — body for POST/PUT
 * /jobs/{id}/scorecard/categories[/{categoryId}]. */
export interface SaveScorecardCategoryPayload {
  name: string;
  displayOrder: number;
}

/** Matches ScorecardAttributeModel (…Features.Job.Models). */
export interface ScorecardAttribute {
  id: string;
  scorecardCategoryId: string;
  name: string;
  displayOrder: number;
}

/** Matches SaveScorecardAttributeModel — body for POST
 * /jobs/{id}/scorecard/categories/{categoryId}/attributes and
 * PUT /jobs/{id}/scorecard/attributes/{attributeId}. */
export interface SaveScorecardAttributePayload {
  name: string;
  displayOrder: number;
}
