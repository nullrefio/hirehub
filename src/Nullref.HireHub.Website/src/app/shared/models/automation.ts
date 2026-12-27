import { AutomationActionKindConstants } from '../../api/models/automation-action-kind-constants';
import { AutomationTriggerKindConstants } from '../../api/models/automation-trigger-kind-constants';
import { FilterFieldConstants } from '../../api/models/filter-field-constants';
import { FilterNodeTypeConstants } from '../../api/models/filter-node-type-constants';
import { FilterOperatorConstants } from '../../api/models/filter-operator-constants';

/**
 * Mirrors AutomationRuleModel/AutomationActionModel/AutomationActionConfigModel/AutomationRunModel/
 * AutomationRunActionResultModel (Nullref.HireHub.Services.Core.Features.Automation.Models,
 * Nullref.HireHub.Infrastructure), TIER0-CHUNK17-SPEC.md §4/§7/§8, member-for-member -- confirmed
 * directly against the real C# source and the already-generated api/models/automation-*.ts files
 * (ng-openapi-gen output from a build that already picked up this chunk's backend) before writing
 * this file, not assumed. AutomationTriggerKindConstants/AutomationActionKindConstants/
 * FilterFieldConstants/FilterOperatorConstants/FilterNodeTypeConstants are imported directly from
 * api/models/ rather than redeclared -- the same precedented exception to "feature code never
 * imports api/" that shared/models/pipeline.ts's StageKindConstants and
 * shared/models/workflow.ts's own six enum imports already establish for this app.
 *
 * NotifyReferrer (one of AutomationActionKindConstants' six members) is a documented backend
 * stub -- it reads no AutomationActionConfig field at all, and no internal staff-notification
 * mechanism exists anywhere in this codebase. features/admin/automations/automations.ts excludes
 * it from the selectable ActionKind picker entirely (rather than offering it as a working option)
 * and shows a one-line note near the picker instead -- see that file's own SELECTABLE_ACTION_KINDS.
 *
 * DELIBERATE SCOPE-DOWN, already decided (not re-litigated here, just documented): AutomationRule.
 * Condition reuses the exact same FilterNodeModel AST as SavedView.FilterAst (Chunk 5's full
 * recursive And/Or/Not/Compare/StageHistory tree), but no filter-builder UI exists anywhere in
 * this app yet (SavedView itself is still Angular-design-only), so there is no precedent
 * component to reuse and Chunk 5's own filter feature is out of scope here. The condition builder
 * this chunk ships supports only a FLAT LIST of Compare clauses, implicitly AND'ed together -- no
 * Or, no Not, no StageHistory, no nested And. ConditionRow/FlatCondition below are this scoped-
 * down UI's own row shape; FilterNode below is the minimal wire-shaped type needed to build that
 * payload and to detect (never silently mangle) a condition this editor can't represent -- see
 * features/admin/automations/automations.ts's parseCondition()/buildCondition() for the exact
 * null/single-Compare/And-of-Compares/unsupported cases this maps to.
 */

/** Mirrors AutomationActionConfigModel (Nullref.HireHub.Infrastructure) field-for-field. Every
 * field is optional/nullable, matching the C# all-nullable-fields jsonb payload shape. */
export interface AutomationActionConfig {
  /** SendEmail. */
  emailTemplateId?: string | null;
  /** SetCustomField. */
  customFieldId?: string | null;
  /** SetCustomField (the value), AddNote (note text), AddTag (tag text). */
  value?: string | null;
  /** MoveStage. */
  targetStageId?: string | null;
  /** PostToChat: the Slack / Teams channel to post to. */
  chatChannelId?: string | null;
  /** PostToChat also reads `value` as an optional message template ({candidate}, {job}, {stage}). */
}

/** Mirrors AutomationActionModel. */
export interface AutomationAction {
  id: string;
  automationRuleId: string;
  actionKind: AutomationActionKindConstants;
  config: AutomationActionConfig;
  /** Execution order among this rule's actions. */
  ordinal: number;
}

/** Body for POST /automations/{automationRuleId}/actions. */
export interface CreateActionPayload {
  actionKind: AutomationActionKindConstants;
  config: AutomationActionConfig;
  ordinal: number;
}

/** Body for PUT /automations/actions/{actionId}. Same shape as CreateActionPayload today
 * (UpdateAutomationActionModel mirrors CreateAutomationActionModel field-for-field on the
 * backend), kept as its own named type since the two models are independent C# classes that
 * could diverge -- same convention shared/models/workflow.ts's Update*Payload types follow. */
export interface UpdateActionPayload {
  actionKind: AutomationActionKindConstants;
  config: AutomationActionConfig;
  ordinal: number;
}

/** One row of this chunk's scoped-down flat condition editor -- see this file's own top doc
 * comment. Value is a single plain-text field with no client-side type parsing; the server
 * validates it against Field's real type (Guid, date, StageKindConstants name, comma-separated
 * list for In, ignored entirely for IsNull/IsNotNull) and extractServerErrorMessage surfaces any
 * rejection, same as every other write path in this app. */
export interface ConditionRow {
  field: FilterFieldConstants;
  operator: FilterOperatorConstants;
  value: string;
}

/** An AutomationRule's condition as this editor's flat, implicitly-AND'ed row list. */
export type FlatCondition = ConditionRow[];

/** Minimal wire shape of FilterNodeModel (Nullref.HireHub.Infrastructure) needed to build/read
 * an AutomationRule.Condition through this chunk's scoped-down flat editor -- NOT a full mirror
 * of FilterNodeModel (its StageHistory-only fields -- historyMode, stageId, occurredAfter,
 * occurredBefore, stageKind -- are deliberately left out, since this editor never constructs a
 * StageHistory node and only needs to recognize one well enough to flag it unsupported, never to
 * render or edit it). A condition read from the server may carry those extra fields at runtime
 * even though this type doesn't declare them -- harmless, since this editor's own parseCondition()
 * never reads them, only nodeType/clauses/field/operator/value. */
export interface FilterNode {
  nodeType: FilterNodeTypeConstants;
  field?: FilterFieldConstants | null;
  operator?: FilterOperatorConstants | null;
  value?: string | null;
  clauses?: FilterNode[] | null;
}

/** Mirrors AutomationRuleModel -- the shape List/Get return, Actions included. */
export interface AutomationRule {
  id: string;
  name: string;
  /** Null means tenant-wide -- applies across every job/pipeline. */
  jobId?: string | null;
  triggerKind: AutomationTriggerKindConstants;
  /** TicketEnteredStage only: null = "any stage". Ignored by every other trigger kind (SubmittalAwaitingFeedback uses the company's SubmittalFeedbackHours instead). */
  triggerStageId?: string | null;
  /** DaysInStageAtLeast (days in the stage) and AssignmentEndingInDays (days left on the assignment, 1 to 90). Ignored by every other trigger kind. */
  triggerDays?: number | null;
  /** Null = unconditional -- every matching-trigger ticket fires. */
  condition: FilterNode | null;
  isActive: boolean;
  actions: AutomationAction[];
}

/** Body for POST /automations. Every field stays editable on update too (see
 * UpdateRulePayload's own doc comment) -- unlike a StageTransition's PipelineId, an
 * AutomationRule has no identity field fixed at creation; JobId is a mutable scope filter, not
 * a config object's parent. */
export interface CreateRulePayload {
  name: string;
  jobId?: string | null;
  triggerKind: AutomationTriggerKindConstants;
  triggerStageId?: string | null;
  triggerDays?: number | null;
  condition: FilterNode | null;
  isActive: boolean;
}

/** Body for PUT /automations/{id}. Same field set as CreateRulePayload -- see that type's own
 * doc comment for why every field, including TriggerKind/JobId, stays editable on update. */
export interface UpdateRulePayload {
  name: string;
  jobId?: string | null;
  triggerKind: AutomationTriggerKindConstants;
  triggerStageId?: string | null;
  triggerDays?: number | null;
  condition: FilterNode | null;
  isActive: boolean;
}

/** Mirrors AutomationRunActionResultModel -- one action's outcome within a single AutomationRun. */
export interface AutomationRunActionResult {
  actionKind: AutomationActionKindConstants;
  succeeded: boolean;
  error?: string | null;
}

/** Mirrors AutomationRunModel -- one row of GET /automations/{id}/runs' response (a rule's own
 * execution/audit history). Read-only; no create/update/delete payload exists for this type. */
export interface AutomationRun {
  id: string;
  automationRuleId: string;
  /** Null only for CandidateCreated/TagApplied firings (those fire on Candidate, not Ticket). */
  ticketId?: string | null;
  candidateId?: string | null;
  triggerKind: AutomationTriggerKindConstants;
  triggeredAt: string;
  conditionPassed: boolean;
  /** Empty when conditionPassed is false (no actions ran). */
  actionResults: AutomationRunActionResult[];
  /** The batch-cap rejection message, or an unexpected failure before any per-action try/catch
   * ran. */
  error?: string | null;
}
