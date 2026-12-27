import { StageKindConstants } from '../../api/models/stage-kind-constants';

/**
 * Mirrors StageMilestoneConstants / PipelineModel (Nullref.HireHub.Infrastructure and
 * ...Features.Pipeline.Models) member-for-member. `kind` uses the generated
 * StageKindConstants string enum rather than a hand-written numeric one — the RestApi has a
 * global JsonStringEnumConverter configured (see Program.cs), so PipelineStage.kind serializes
 * as its string name ('Active', 'Rejected', ...), not an integer. See
 * features/analytics/analytics.ts / features/portal/candidate-portal.ts for the same fix
 * applied earlier to their own local reads of this field.
 */

/** The canonical hiring milestone a tenant-defined stage maps onto. The API writes the NAME on the wire (a global string enum converter), so these are strings:
 * until Chunk 58a this enum held the C# integers and a comparison such as `milestone === StageMilestone.Offer` was never true for a stage loaded from the server. */
export enum StageMilestone {
  Sourced = 'Sourced',
  Applied = 'Applied',
  ApplicationReview = 'ApplicationReview',
  Screen = 'Screen',
  Assessment = 'Assessment',
  Interview = 'Interview',
  Onsite = 'Onsite',
  Offer = 'Offer',
  Hired = 'Hired',
  Archived = 'Archived',
  /** Chunk 58a: "Submitted to client" -- the candidate is sent to the client's hiring manager. Sits between Assessment and Interview in the funnel. */
  ClientSubmitted = 'ClientSubmitted',
}

export interface PipelineStage {
  id: string;
  pipelineId: string;
  name: string;
  candidateFacingName?: string | null;
  ordinal: number;
  /** The machine-readable lifecycle category of a stage. Branch on this, never on stage.name —
   * a tenant may rename any stage at any time. */
  kind: StageKindConstants;
  milestone: StageMilestone;
  isSelectionProcedure: boolean;
  /** SLA target in days; null means no target and therefore no ageing colour. */
  targetDays?: number | null;
  /** Chunk 52c: soft lower limit on the tickets in this column; null means none. The board only
   * hints "below minimum". */
  minTickets?: number | null;
  /** Chunk 52c: soft upper limit; null means none. The board shows the count over it in amber;
   * a move into a full column is still allowed. */
  maxTickets?: number | null;
}

export interface Pipeline {
  id: string;
  name: string;
  description?: string | null;
  isDefault: boolean;
  isActive: boolean;
  /** Always returned ordered by ordinal. */
  stages: PipelineStage[];
}

/** A starter pipeline of the first-run setup wizard (PipelineTemplateModel). Static server-side data. */
export interface PipelineTemplate {
  key: string;
  name: string;
  description: string;
  stages: PipelineTemplateStage[];
  /** 'medical' for the starter wizard's pipelines, 'general' for the older generic ones. Absent from an older server. */
  sector?: 'medical' | 'general';
  /** The wizard ticks this template at first. */
  preselected?: boolean;
}

export interface PipelineTemplateStage {
  name: string;
  kind: StageKindConstants;
  milestone: StageMilestone;
  isSelectionProcedure: boolean;
  /** SLA target in days; absent on a stage with no target. */
  targetDays?: number | null;
}

/** Body for POST /pipelines/from-template (CreatePipelineFromTemplateModel). */
export interface CreatePipelineFromTemplatePayload {
  templateKey: string;
  /** Blank means the template's own name. */
  name?: string | null;
  makeDefault: boolean;
}
