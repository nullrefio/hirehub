import { EffectKindConstants } from '../../api/models/effect-kind-constants';
import { FilterOperatorConstants } from '../../api/models/filter-operator-constants';
import { JobRoleConstants } from '../../api/models/job-role-constants';
import { NotSameActorAsSourceConstants } from '../../api/models/not-same-actor-as-source-constants';
import { RuleKindConstants } from '../../api/models/rule-kind-constants';
import { RulePhaseConstants } from '../../api/models/rule-phase-constants';

/**
 * Mirrors TransitionRuleConfigModel/TransitionEffectConfigModel (Nullref.HireHub.Infrastructure)
 * and StageTransitionModel/TransitionRuleModel/TransitionEffectModel/AvailableTransitionModel
 * (Nullref.HireHub.Services.Core.Features.Workflow.Models), TIER0-CHUNK16-SPEC.md
 * §4/§7, member-for-member.
 *
 * RuleKindConstants/RulePhaseConstants/EffectKindConstants/NotSameActorAsSourceConstants/
 * JobRoleConstants/FilterOperatorConstants were already generated under api/models/ when this
 * file was written (ng-openapi-gen output from a build that has already picked up Chunk 16's
 * endpoints) — imported directly here rather than hand-redeclared, the same precedented
 * exception to "feature code never imports api/" that shared/models/pipeline.ts's own
 * StageKindConstants import already establishes for this app.
 *
 * NOTE on NotSameActorAs's config fields — resolved by reading the real evaluator, not either
 * doc: TransitionRuleConfigModel.cs's own doc comment claims its `JobRole` field is read by
 * "ActorHasJobRole, NotSameActorAs", and TIER0-CHUNK16-SPEC.md §4/§5 instead documents
 * NotSameActorAs as reading `Config.CompareTo` (NotSameActorAsSourceConstants). Neither matches
 * the real code: TransitionRuleEvaluationService.EvaluateRule dispatches
 * `RuleKindConstants.NotSameActorAs => await EvaluateNotSameActorAs(ticket, actorUserId)` — no
 * `rule.Config` argument is passed at all — and EvaluateNotSameActorAs's own body never reads
 * `JobRole` or `CompareTo`; it hardcodes "actorUserId must not equal any InterviewerUserId on a
 * Submitted ScorecardSubmission for this ticket" (the only meaning
 * NotSameActorAsSourceConstants.ScorecardSubmitter, its one member, could have anyway). So
 * NotSameActorAs reads NO config fields whatsoever — same as AllInterviewsComplete/
 * OpeningApproved/HasAttachment — see features/admin/pipelines/pipelines.ts's rule-config-field
 * visibility (`ruleKindNeedsConfig`) for how this is reflected in the UI.
 */

/** Mirrors TransitionRuleConfigModel (Nullref.HireHub.Infrastructure) field-for-field. Every
 * field is optional/nullable, matching the C# all-nullable-fields jsonb payload shape. */
export interface TransitionRuleConfig {
  /** ActorHasJobRole only — see this file's own NotSameActorAs note above for why NOT
   * NotSameActorAs, despite TransitionRuleConfigModel.cs's doc comment claiming otherwise. */
  jobRole?: JobRoleConstants | null;
  /** HasPassedStage. */
  stageId?: string | null;
  /** FieldRequired, CustomFieldMatches. */
  customFieldId?: string | null;
  /** CustomFieldMatches. */
  operator?: FilterOperatorConstants | null;
  /** CustomFieldMatches. */
  value?: string | null;
  /** MinScorecards. */
  minCount?: number | null;
  /** DaysInStageAtLeast. */
  days?: number | null;
  /** Present on the model, but NOT read by the real NotSameActorAs evaluator — see this file's
   * own doc comment above. Never sent by the UI (ruleKindNeedsConfig excludes NotSameActorAs). */
  compareTo?: NotSameActorAsSourceConstants | null;
}

/** Mirrors TransitionEffectConfigModel (Nullref.HireHub.Infrastructure) field-for-field. */
export interface TransitionEffectConfig {
  /** SendEmail. */
  emailTemplateId?: string | null;
  /** SetCustomField. */
  customFieldId?: string | null;
  /** SetCustomField, AddNote (the note text). */
  value?: string | null;
}

/** Mirrors TransitionRuleModel. */
export interface TransitionRule {
  id: string;
  stageTransitionId: string;
  ruleKind: RuleKindConstants;
  phase: RulePhaseConstants;
  config: TransitionRuleConfig;
  ordinal: number;
  /** Overrides the rule kind's default failure message when set. */
  errorMessage?: string | null;
}

/** Mirrors TransitionEffectModel. */
export interface TransitionEffect {
  id: string;
  stageTransitionId: string;
  effectKind: EffectKindConstants;
  config: TransitionEffectConfig;
  ordinal: number;
}

/** Mirrors StageTransitionModel — the shape ListForPipeline/Get return, rules and effects
 * included. */
export interface StageTransition {
  id: string;
  pipelineId: string;
  /** Null means a global transition — matches from any stage in the pipeline. */
  fromStageId?: string | null;
  toStageId: string;
  name: string;
  isActive: boolean;
  rules: TransitionRule[];
  effects: TransitionEffect[];
}

/** Body for POST /pipelines/{pipelineId}/transitions. Deliberately does NOT carry pipelineId —
 * PipelineController.CreateTransition's own doc comment says the route's {pipelineId} is
 * authoritative and overwrites whatever the body sends (`model.PipelineId = pipelineId;` before
 * the service call), so the client never needs to, or should, send it. */
export interface CreateStageTransitionPayload {
  fromStageId?: string | null;
  toStageId: string;
  name: string;
  isActive: boolean;
}

/** Body for PUT /pipelines/transitions/{transitionId}. A transition's pipeline is fixed at
 * creation — UpdateStageTransitionModel carries no PipelineId either, matching Create's own
 * "identity fields aren't editable" convention. */
export interface UpdateStageTransitionPayload {
  fromStageId?: string | null;
  toStageId: string;
  name: string;
  isActive: boolean;
}

/** Body for POST /pipelines/transitions/{transitionId}/rules. */
export interface CreateTransitionRulePayload {
  ruleKind: RuleKindConstants;
  phase: RulePhaseConstants;
  config: TransitionRuleConfig;
  ordinal: number;
  errorMessage?: string | null;
}

/** Body for PUT /pipelines/rules/{ruleId}. Same shape as CreateTransitionRulePayload today
 * (UpdateTransitionRuleModel mirrors CreateTransitionRuleModel field-for-field on the backend),
 * kept as its own named type since the two models are independent C# classes that could diverge. */
export interface UpdateTransitionRulePayload {
  ruleKind: RuleKindConstants;
  phase: RulePhaseConstants;
  config: TransitionRuleConfig;
  ordinal: number;
  errorMessage?: string | null;
}

/** Body for POST /pipelines/transitions/{transitionId}/effects. */
export interface CreateTransitionEffectPayload {
  effectKind: EffectKindConstants;
  config: TransitionEffectConfig;
  ordinal: number;
}

/** Body for PUT /pipelines/effects/{effectId}. Same shape as CreateTransitionEffectPayload today,
 * kept as its own named type for the same reason as UpdateTransitionRulePayload above. */
export interface UpdateTransitionEffectPayload {
  effectKind: EffectKindConstants;
  config: TransitionEffectConfig;
  ordinal: number;
}

/** Mirrors AvailableTransitionModel — one row of GET /tickets/{id}/available-transitions'
 * response. Not used by this file's own Part A admin editor UI; included here as the natural home
 * for it (one models file per domain concept, matching this app's existing convention) for the
 * board/ticket-detail affordance dispatched as a separate piece of work. */
export interface AvailableTransition {
  stageId: string;
  stageName: string;
  /** Null when no StageTransition is configured for this (pipeline, from, to) pair — the move is
   * then unconditionally available. */
  stageTransitionId?: string | null;
  transitionName?: string | null;
  isAvailable: boolean;
  disabledReasons: string[];
}
