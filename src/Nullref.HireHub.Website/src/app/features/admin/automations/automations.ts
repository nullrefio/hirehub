import { DatePipe } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { catchError, finalize, of } from 'rxjs';
import { SkeletonListComponent } from '../../../shared/components/skeleton/skeleton-list';
import { SkeletonTableComponent } from '../../../shared/components/skeleton/skeleton-table';
import { ButtonComponent } from '../../../shared/components/button/button';
import { CardComponent } from '../../../shared/components/card/card';
import { ModalComponent } from '../../../shared/components/modal/modal';
import { FormFieldComponent } from '../../../shared/components/form-field/form-field';
import { ToggleComponent } from '../../../shared/components/toggle/toggle';
import { ToastService } from '../../../shared/notifications/toast.service';
import { ConfirmService } from '../../../shared/services/confirm.service';
import { IconComponent } from '../../../shared/components/icon/icon';
import { extractServerErrorMessage } from '../../../shared/utils/http-error';
import {
  FILTER_FIELD_LABELS,
  WITHIN_MILES_OPERATORS,
  describeWithinMiles,
  filterValueHint,
  withinMilesOperatorLabel,
  withinMilesValueError,
} from '../../../shared/utils/within-miles-filter';
import { CustomField } from '../../../shared/models/custom-field';
import { EmailTemplate } from '../../../shared/models/email-template';
import { Job } from '../../../shared/models/job';
import { Pipeline } from '../../../shared/models/pipeline';
import { PaginatedResult } from '../../../shared/models/ticket';
import {
  AutomationAction,
  AutomationActionConfig,
  AutomationRule,
  AutomationRun,
  ConditionRow,
  CreateActionPayload,
  CreateRulePayload,
  FilterNode,
  UpdateActionPayload,
  UpdateRulePayload,
} from '../../../shared/models/automation';
import { AutomationService } from '../../../shared/services/automation.service';
import { EmailTemplateService } from '../../../shared/services/email-template.service';
import { ChatChannelService } from '../../../shared/services/chat-channel.service';
import { ChatChannel } from '../../../shared/models/chat-channel';
import { JobService } from '../../../shared/services/job.service';
import { PipelineService } from '../../../shared/services/pipeline.service';
import { CustomFieldService } from '../custom-fields/custom-field.service';
import { AutomationActionKindConstants } from '../../../api/models/automation-action-kind-constants';
import { AutomationTriggerKindConstants } from '../../../api/models/automation-trigger-kind-constants';
import { FilterFieldConstants } from '../../../api/models/filter-field-constants';
import { FilterNodeTypeConstants } from '../../../api/models/filter-node-type-constants';
import { FilterOperatorConstants } from '../../../api/models/filter-operator-constants';
import { HintComponent } from '../../../shared/components/hint/hint';
import { usePageTour } from '../../../shared/tours';
import { AUTOMATIONS_TOUR } from './automations.tour';
import { PageHelpComponent } from '../../../shared/components/page-help/page-help';
import { PaginatorComponent } from '../../../shared/components/paginator/paginator';
import { DEFAULT_PAGE_SIZE } from '../../../shared/utils/paging';

/** Every AutomationActionKindConstants member except NotifyReferrer -- a documented backend
 * stub that reads no config field and has no real implementation (no internal
 * staff-notification mechanism exists anywhere in this codebase). Excluded from the selectable
 * ActionKind picker entirely rather than offered as a working no-op option -- see this file's
 * own action-form template for the one-line note shown near the picker instead. */
const SELECTABLE_ACTION_KINDS = Object.values(AutomationActionKindConstants).filter(
  (kind) => kind !== AutomationActionKindConstants.NotifyReferrer,
);

interface RuleFormValue {
  name: string;
  jobId: string;
  triggerKind: AutomationTriggerKindConstants;
  triggerStageId: string;
  triggerDays: number;
  isActive: boolean;
}

interface ActionFormValue {
  actionKind: AutomationActionKindConstants;
  ordinal: number;
  emailTemplateId: string;
  customFieldId: string;
  value: string;
  targetStageId: string;
  chatChannelId: string;
}

/**
 * Admin rule-builder + per-rule run/audit-log view for Automation Rules (TIER0-CHUNK17-SPEC.md
 * §4/§7/§8, Website/AGENTS.md's Chunk 17 design notes). Structured like
 * features/admin/pipelines/pipelines.ts (this chunk's closest structural precedent): signal-
 * based list + inline create/edit form, never a modal, nested one level deep (rule -> actions),
 * plus a run-history table shown alongside a rule's actions rather than behind its own tab
 * switcher (both fit under one "expanded" section with no extra navigation).
 *
 * Expand/collapse: a single `expandedRuleId` signal (not one per row) -- only one rule's
 * actions + run history are shown at a time, collapsing whichever was open before, same
 * discipline as pipelines.ts's own `expandedTransitionId`.
 *
 * Unlike pipelines.ts's transitions (an unpaged per-pipeline list), the rules list here is a
 * real paginated endpoint (AutomationRuleQueryModel derives from PagingCriteriaModel) -- list
 * state/pagination follows features/candidates/candidate-list/candidate-list.ts's
 * page/pageSize/totalItems/totalPages signal + goToPage()/changePageSize() (shared `app-paginator`) pattern instead, reused a second
 * time for the nested per-rule run-history table (its own runsPage/runsTotalItems/
 * runsTotalPages signals, scoped to whichever single rule is expanded).
 *
 * Condition editor: see shared/models/automation.ts's own top doc comment for the deliberate,
 * already-decided scope-down to a flat, implicitly-AND'ed list of Compare clauses (no Or, Not,
 * StageHistory, or nested And) -- parseCondition()/buildCondition() below are that editor's
 * read/write halves. conditionRows is a plain signal, not a FormArray -- this app has no
 * FormArray precedent anywhere (confirmed by a repo-wide search before writing this file), and
 * these rows are ephemeral sub-state of the single ruleForm submit, not their own CRUD
 * collection the way rules/actions are.
 */
@Component({
  selector: 'app-automations',
  standalone: true,
  imports: [PageHelpComponent, PaginatorComponent, ReactiveFormsModule, DatePipe, IconComponent, ButtonComponent, CardComponent, ModalComponent, FormFieldComponent, ToggleComponent, SkeletonListComponent, SkeletonTableComponent, HintComponent],
  templateUrl: './automations.html',
  styleUrl: './automations.scss',
})
export class AutomationsComponent {
  private readonly fb = inject(FormBuilder);
  private readonly automationService = inject(AutomationService);
  private readonly jobService = inject(JobService);
  private readonly pipelineService = inject(PipelineService);
  private readonly customFieldService = inject(CustomFieldService);
  private readonly emailTemplateService = inject(EmailTemplateService);
  private readonly chatChannelService = inject(ChatChannelService);
  private readonly toastService = inject(ToastService);
  private readonly confirmService = inject(ConfirmService);


  // Exposed so the template can compare against these enums' members directly, the same
  // convention pipelines.ts already uses for RuleKindConstants/EffectKindConstants.
  readonly AutomationTriggerKindConstants = AutomationTriggerKindConstants;
  readonly AutomationActionKindConstants = AutomationActionKindConstants;

  readonly triggerKinds = Object.values(AutomationTriggerKindConstants);
  readonly actionKinds = SELECTABLE_ACTION_KINDS;
  readonly filterFields = Object.values(FilterFieldConstants);
  readonly filterOperators = Object.values(FilterOperatorConstants);

  readonly rules = signal<AutomationRule[]>([]);
  readonly page = signal(1);
  readonly pageSize = signal(DEFAULT_PAGE_SIZE);
  readonly totalItems = signal(0);
  readonly totalPages = signal(0);
  readonly loading = signal(true);
  readonly loadError = signal(false);

  readonly jobs = signal<Job[]>([]);
  readonly pipelines = signal<Pipeline[]>([]);
  readonly customFields = signal<CustomField[]>([]);
  readonly emailTemplates = signal<EmailTemplate[]>([]);
  /** Slack / Teams channels for the PostToChat action's picker. */
  readonly chatChannels = signal<ChatChannel[]>([]);

  /** Only one rule's actions + run history is expanded at a time -- see this class's own doc
   * comment for why. */
  readonly expandedRuleId = signal<string | null>(null);

  // --- Rule inline create/edit form (only one open at a time) ---
  readonly showRuleForm = signal(false);
  readonly editingRuleId = signal<string | null>(null);
  readonly ruleForm = this.fb.nonNullable.group({
    name: ['', Validators.required],
    jobId: [''],
    triggerKind: [AutomationTriggerKindConstants.TicketEnteredStage, Validators.required],
    triggerStageId: [''],
    triggerDays: [1],
    isActive: [true],
  });

  /** Flat condition-row state for the ruleForm currently open -- see this class's own doc
   * comment. */
  readonly conditionRows = signal<ConditionRow[]>([]);
  /** True when the rule being edited has a Condition shape this flat-row editor cannot
   * represent -- see parseCondition()'s own doc comment for exactly which shapes. */
  readonly conditionUnsupported = signal(false);
  /** The untouched original Condition, held only while conditionUnsupported() is true, so
   * submitRule() can send it back unchanged unless the person clicks "Clear condition". */
  private unsupportedConditionRaw: FilterNode | null = null;

  // --- Action inline create/edit form (only one open at a time, scoped to one rule) ---
  readonly activeActionRuleId = signal<string | null>(null);
  readonly editingActionId = signal<string | null>(null);
  readonly actionForm = this.fb.nonNullable.group({
    actionKind: [AutomationActionKindConstants.SendEmail, Validators.required],
    ordinal: [0],
    emailTemplateId: [''],
    customFieldId: [''],
    value: [''],
    targetStageId: [''],
    chatChannelId: [''],
  });

  // --- Run history (scoped to whichever single rule is expanded) ---
  readonly runs = signal<AutomationRun[]>([]);
  readonly runsPage = signal(1);
  readonly runsPageSize = signal(DEFAULT_PAGE_SIZE);
  readonly runsTotalItems = signal(0);
  readonly runsTotalPages = signal(0);
  readonly runsLoading = signal(false);
  readonly runsLoadError = signal(false);

  /** True while this form's request is in flight; blocks double submit. */
  readonly savingRule = signal(false);
  /** True while this form's request is in flight; blocks double submit. */
  readonly savingAction = signal(false);

  constructor() {
    usePageTour(AUTOMATIONS_TOUR);
    this.load();

    this.jobService
      .list()
      .pipe(catchError(() => of<Job[]>([])))
      .subscribe((jobs) => this.jobs.set(jobs));

    this.pipelineService
      .list()
      .pipe(catchError(() => of<Pipeline[]>([])))
      .subscribe((pipelines) => this.pipelines.set(pipelines));

    this.customFieldService
      .list()
      .pipe(catchError(() => of<CustomField[]>([])))
      .subscribe((fields) => this.customFields.set(fields));

    this.emailTemplateService
      .list()
      .pipe(catchError(() => of<EmailTemplate[]>([])))
      .subscribe((templates) => this.emailTemplates.set(templates));

    this.chatChannelService
      .list()
      .pipe(catchError(() => of<ChatChannel[]>([])))
      .subscribe((channels) => this.chatChannels.set(channels));
  }

  // --- List + pagination ---

  private load(): void {
    this.loading.set(true);
    this.loadError.set(false);
    const currentPage = this.page();

    this.automationService
      .list(undefined, currentPage, this.pageSize())
      .pipe(
        catchError(() => {
          this.loadError.set(true);
          return of<PaginatedResult<AutomationRule>>({
            items: [],
            totalItems: 0,
            pageNumber: currentPage,
            pageSize: this.pageSize(),
            totalPages: 0,
          });
        }),
      )
      .subscribe((result) => {
        this.rules.set(result.items.map((r) => this.normalizeRule(r)));
        this.totalItems.set(result.totalItems);
        this.totalPages.set(result.totalPages);
        this.loading.set(false);
      });
  }

  /** `app-paginator`'s (pageChange) for the rules list. */
  goToPage(page: number): void {
    if (page < 1 || page > this.totalPages() || page === this.page()) {
      return;
    }
    this.page.set(page);
    this.load();
  }

  /** `app-paginator`'s (pageSizeChange) for the rules list: a new size restarts at page 1. */
  changePageSize(size: number): void {
    this.pageSize.set(size);
    this.page.set(1);
    this.load();
  }

  /** Actions arrive nullable on the wire (AutomationRuleModel.Actions carries no [Required] --
   * CONVENTIONS.md A9, a reference-typed collection, not a non-nullable scalar) even though the
   * service always populates it as an empty list at worst. Defaulting to [] here keeps every
   * template @for below simple -- same reasoning as pipelines.ts's own normalizeTransition(). */
  private normalizeRule(r: AutomationRule): AutomationRule {
    return { ...r, actions: r.actions ?? [] };
  }

  // --- Lookups for display ---

  jobLabel(jobId: string | null | undefined): string {
    if (!jobId) {
      return 'Tenant-wide (all jobs)';
    }
    return this.jobs().find((j) => j.id === jobId)?.title ?? 'Unknown job';
  }

  /** Flattened "{pipeline} — {stage}" label for a stage id, searched across every pipeline --
   * an AutomationRule isn't scoped to one pipeline the way a StageTransition is, so
   * TriggerStageId/TargetStageId can point at a stage in any of them. Returns null for a null/
   * undefined id (the "any stage" / not-yet-set case), distinct from the "Unknown stage"
   * fallback for an id that doesn't resolve. */
  stageLabel(stageId: string | null | undefined): string | null {
    if (!stageId) {
      return null;
    }
    for (const pipeline of this.pipelines()) {
      const stage = pipeline.stages.find((s) => s.id === stageId);
      if (stage) {
        return `${pipeline.name} — ${stage.name}`;
      }
    }
    return 'Unknown stage';
  }

  customFieldName(customFieldId: string | null | undefined): string {
    if (!customFieldId) {
      return '(none)';
    }
    return this.customFields().find((f) => f.id === customFieldId)?.name ?? 'Unknown field';
  }

  chatChannelName(channelId: string | null | undefined): string {
    if (!channelId) {
      return 'no channel';
    }
    return this.chatChannels().find((c) => c.id === channelId)?.name ?? 'unknown channel';
  }

  emailTemplateName(templateId: string | null | undefined): string {
    if (!templateId) {
      return '(none)';
    }
    return this.emailTemplates().find((t) => t.id === templateId)?.name ?? 'Unknown template';
  }

  triggerDescription(rule: AutomationRule): string {
    switch (rule.triggerKind) {
      case AutomationTriggerKindConstants.TicketEnteredStage:
        return `Ticket enters ${this.stageLabel(rule.triggerStageId) ?? 'any stage'}`;
      case AutomationTriggerKindConstants.TicketCreated:
        return 'Ticket created';
      case AutomationTriggerKindConstants.CandidateCreated:
        return 'Candidate created';
      case AutomationTriggerKindConstants.TagApplied:
        return 'Tag applied to candidate';
      case AutomationTriggerKindConstants.DaysInStageAtLeast:
        return `At least ${rule.triggerDays ?? '?'} days in current stage`;
      case AutomationTriggerKindConstants.AssignmentEndingInDays:
        return `Assignment has ${rule.triggerDays ?? '?'} days or fewer left`;
      case AutomationTriggerKindConstants.SubmittalAwaitingFeedback:
        return 'Client has not answered a submittal in time';
      default:
        return '';
    }
  }

  /** Chunk 68c: the readable wording of a rule's distance conditions ("Lives within 50 mi of the job's facility"); empty for any other condition. */
  conditionDetails(rule: AutomationRule): string[] {
    if (!rule.condition) return [];
    const parsed = this.parseCondition(rule.condition);
    if (parsed.unsupported) return [];
    return parsed.rows.filter((r) => r.field === FilterFieldConstants.WithinMilesOf).map((r) => describeWithinMiles(r.operator, r.value));
  }

  conditionSummary(rule: AutomationRule): string {
    if (!rule.condition) {
      return 'Unconditional';
    }
    const parsed = this.parseCondition(rule.condition);
    if (parsed.unsupported) {
      return 'Complex condition (not editable here)';
    }
    return `${parsed.rows.length} condition${parsed.rows.length === 1 ? '' : 's'}`;
  }

  actionDescription(action: AutomationAction): string {
    const c = action.config ?? {};
    switch (action.actionKind) {
      case AutomationActionKindConstants.SendEmail:
        return `sends email "${this.emailTemplateName(c.emailTemplateId)}"`;
      case AutomationActionKindConstants.SetCustomField:
        return `sets "${this.customFieldName(c.customFieldId)}" to "${c.value ?? ''}"`;
      case AutomationActionKindConstants.AddNote:
        return `adds note: "${c.value ?? ''}"`;
      case AutomationActionKindConstants.AddTag:
        return `adds tag: "${c.value ?? ''}"`;
      case AutomationActionKindConstants.MoveStage:
        return `moves ticket to ${this.stageLabel(c.targetStageId) ?? 'unknown stage'}`;
      case AutomationActionKindConstants.EmailHiringManagerForReview:
        return 'emails the hiring managers a one-click link to advance the candidate';
      case AutomationActionKindConstants.PostToChat:
        return `posts to chat channel "${this.chatChannelName(c.chatChannelId)}"`;
      case AutomationActionKindConstants.NotifyReferrer:
        return 'notify referrer — not yet implemented (no staff-notification mechanism exists)';
      default:
        return '';
    }
  }

  // --- Expand/collapse ---

  toggleExpanded(rule: AutomationRule): void {
    if (this.expandedRuleId() === rule.id) {
      this.expandedRuleId.set(null);
      return;
    }
    this.expandedRuleId.set(rule.id);
    this.cancelActionForm();
    this.runsPage.set(1);
    this.loadRuns(rule.id);
  }

  // --- Condition row helpers ---

  /** Reads an AutomationRule.Condition into this editor's flat-row state, per shared/models/
   * automation.ts's own scope-down doc comment: null -> no rows; a lone Compare node -> one
   * row; an And node whose every clause is itself a bare Compare -> one row per clause.
   * Anything else (Or/Not/StageHistory anywhere, a nested And, or an And with a non-Compare
   * clause) is left completely alone -- flagged unsupported, never dropped or mangled. */
  private parseCondition(condition: FilterNode | null): {
    rows: ConditionRow[];
    unsupported: boolean;
  } {
    if (!condition) {
      return { rows: [], unsupported: false };
    }

    const isBareCompare = (node: FilterNode): boolean =>
      node.nodeType === FilterNodeTypeConstants.Compare && !!node.field && !!node.operator;

    if (isBareCompare(condition)) {
      return {
        rows: [
          {
            field: condition.field as FilterFieldConstants,
            operator: condition.operator as FilterOperatorConstants,
            value: condition.value ?? '',
          },
        ],
        unsupported: false,
      };
    }

    if (
      condition.nodeType === FilterNodeTypeConstants.And &&
      Array.isArray(condition.clauses) &&
      condition.clauses.length > 0 &&
      condition.clauses.every(isBareCompare)
    ) {
      return {
        rows: condition.clauses.map((c) => ({
          field: c.field as FilterFieldConstants,
          operator: c.operator as FilterOperatorConstants,
          value: c.value ?? '',
        })),
        unsupported: false,
      };
    }

    return { rows: [], unsupported: true };
  }

  /** Builds the wire Condition from this editor's flat rows: 0 rows -> null (unconditional);
   * 1 row -> a lone Compare node (no wrapping And needed -- a bare Compare is itself a valid
   * FilterNode); 2+ rows -> an And node wrapping one Compare clause per row. */
  private buildCondition(rows: ConditionRow[]): FilterNode | null {
    if (rows.length === 0) {
      return null;
    }
    const clauses: FilterNode[] = rows.map((r) => ({
      nodeType: FilterNodeTypeConstants.Compare,
      field: r.field,
      operator: r.operator,
      value: r.value === '' ? null : r.value,
    }));
    if (clauses.length === 1) {
      return clauses[0];
    }
    return { nodeType: FilterNodeTypeConstants.And, clauses };
  }

  addConditionRow(): void {
    this.conditionRows.update((rows) => [
      ...rows,
      { field: FilterFieldConstants.JobId, operator: FilterOperatorConstants.Equals, value: '' },
    ]);
  }

  removeConditionRow(index: number): void {
    this.conditionRows.update((rows) => rows.filter((_, i) => i !== index));
  }

  onConditionFieldChange(index: number, event: Event): void {
    const field = (event.target as HTMLSelectElement).value as FilterFieldConstants;
    this.conditionRows.update((rows) =>
      rows.map((r, i) => {
        if (i !== index) return r;
        // A distance condition only has "within" and "farther than"; carry a now-invalid operator over to the first one.
        const operator = this.operatorsFor(field).includes(r.operator) ? r.operator : this.operatorsFor(field)[0];
        return { ...r, field, operator };
      }),
    );
  }

  /** The operators a field offers: the distance field has only two. */
  operatorsFor(field: FilterFieldConstants): readonly FilterOperatorConstants[] {
    return field === FilterFieldConstants.WithinMilesOf ? WITHIN_MILES_OPERATORS : this.filterOperators;
  }

  fieldLabel(field: FilterFieldConstants): string {
    return FILTER_FIELD_LABELS[field] ?? field;
  }

  operatorLabel(field: FilterFieldConstants, operator: FilterOperatorConstants): string {
    return field === FilterFieldConstants.WithinMilesOf ? withinMilesOperatorLabel(operator) : operator;
  }

  valueHint(field: FilterFieldConstants): string | null {
    return filterValueHint(field);
  }

  /** What is wrong with a distance row's value, or null (also null for any other field). */
  rowError(row: ConditionRow): string | null {
    return row.field === FilterFieldConstants.WithinMilesOf ? withinMilesValueError(row.value) : null;
  }

  rowDescription(row: ConditionRow): string | null {
    return row.field === FilterFieldConstants.WithinMilesOf && !this.rowError(row) ? describeWithinMiles(row.operator, row.value) : null;
  }

  onConditionOperatorChange(index: number, event: Event): void {
    const operator = (event.target as HTMLSelectElement).value as FilterOperatorConstants;
    this.conditionRows.update((rows) =>
      rows.map((r, i) => (i === index ? { ...r, operator } : r)),
    );
  }

  onConditionValueChange(index: number, event: Event): void {
    const value = (event.target as HTMLInputElement).value;
    this.conditionRows.update((rows) => rows.map((r, i) => (i === index ? { ...r, value } : r)));
  }

  clearUnsupportedCondition(): void {
    this.conditionUnsupported.set(false);
    this.unsupportedConditionRaw = null;
    this.conditionRows.set([]);
  }

  // --- Rule CRUD ---

  startCreateRule(): void {
    this.editingRuleId.set(null);
    this.ruleForm.reset({
      name: '',
      jobId: '',
      triggerKind: AutomationTriggerKindConstants.TicketEnteredStage,
      triggerStageId: '',
      triggerDays: 1,
      isActive: true,
    });
    this.conditionRows.set([]);
    this.conditionUnsupported.set(false);
    this.unsupportedConditionRaw = null;
    this.showRuleForm.set(true);
  }

  startEditRule(rule: AutomationRule): void {
    this.editingRuleId.set(rule.id);
    this.ruleForm.reset({
      name: rule.name,
      jobId: rule.jobId ?? '',
      triggerKind: rule.triggerKind,
      triggerStageId: rule.triggerStageId ?? '',
      triggerDays: rule.triggerDays ?? 1,
      isActive: rule.isActive,
    });
    const parsed = this.parseCondition(rule.condition);
    this.conditionRows.set(parsed.rows);
    this.conditionUnsupported.set(parsed.unsupported);
    this.unsupportedConditionRaw = parsed.unsupported ? rule.condition : null;
    this.showRuleForm.set(true);
  }

  cancelRuleForm(): void {
    this.showRuleForm.set(false);
    this.editingRuleId.set(null);
  }

  submitRule(): void {
    if (this.ruleForm.invalid) {
      this.ruleForm.markAllAsTouched();
      return;
    }

    if (this.savingRule()) {
      return;
    }
    if (!this.conditionUnsupported() && this.conditionRows().some((r) => this.rowError(r))) {
      this.toastService.error('Fix the distance condition first: use a number of miles, or miles@ZIP.');
      return;
    }
    this.savingRule.set(true);

    const raw: RuleFormValue = this.ruleForm.getRawValue();
    const condition = this.conditionUnsupported()
      ? this.unsupportedConditionRaw
      : this.buildCondition(this.conditionRows());

    const payload: CreateRulePayload | UpdateRulePayload = {
      name: raw.name,
      jobId: raw.jobId === '' ? null : raw.jobId,
      triggerKind: raw.triggerKind,
      triggerStageId:
        raw.triggerKind === AutomationTriggerKindConstants.TicketEnteredStage &&
        raw.triggerStageId !== ''
          ? raw.triggerStageId
          : null,
      triggerDays:
        raw.triggerKind === AutomationTriggerKindConstants.DaysInStageAtLeast ||
        raw.triggerKind === AutomationTriggerKindConstants.AssignmentEndingInDays
          ? raw.triggerDays
          : null,
      isActive: raw.isActive,
      condition,
    };
    const editingId = this.editingRuleId();

    if (editingId) {
      this.automationService.update(editingId, payload).pipe(finalize(() => this.savingRule.set(false))).subscribe({
        next: (updated) => {
          const normalized = this.normalizeRule(updated);
          this.rules.update((list) =>
            list.map((r) => (r.id === normalized.id ? normalized : r)),
          );
          this.toastService.success('Rule updated.');
          this.cancelRuleForm();
        },
        error: (err) =>
          this.toastService.error(
            extractServerErrorMessage(err, "Couldn't update rule. Please try again."),
          ),
      });
      return;
    }

    this.automationService.create(payload).pipe(finalize(() => this.savingRule.set(false))).subscribe({
      next: () => {
        this.toastService.success('Rule created.');
        this.cancelRuleForm();
        this.page.set(1);
        this.load();
      },
      error: (err) =>
        this.toastService.error(
          extractServerErrorMessage(err, "Couldn't create rule. Please try again."),
        ),
    });
  }

  /** Reloads the current page after a successful delete rather than splicing the array locally
   * the way pipelines.ts's deleteTransition() does -- that list is unpaged, so a local splice
   * can't drift from the server's own count/page the way this paginated list's totalItems/
   * totalPages could if a row were just removed client-side. */
  async deleteRule(rule: AutomationRule): Promise<void> {
    if (!(await this.confirmService.confirmDelete(`automation "${rule.name}"`))) {
      return;
    }
    this.automationService.delete(rule.id).subscribe({
      next: () => {
        if (this.expandedRuleId() === rule.id) {
          this.expandedRuleId.set(null);
        }
        this.toastService.success(`Deleted "${rule.name}".`);
        this.load();
      },
      error: (err) =>
        this.toastService.error(
          extractServerErrorMessage(err, `Couldn't delete "${rule.name}". Please try again.`),
        ),
    });
  }

  // --- Action CRUD ---

  startCreateAction(rule: AutomationRule): void {
    this.activeActionRuleId.set(rule.id);
    this.editingActionId.set(null);
    this.actionForm.reset({
      actionKind: AutomationActionKindConstants.SendEmail,
      ordinal: rule.actions.length,
      emailTemplateId: '',
      customFieldId: '',
      value: '',
      targetStageId: '',
      chatChannelId: '',
    });
  }

  startEditAction(rule: AutomationRule, action: AutomationAction): void {
    this.activeActionRuleId.set(rule.id);
    this.editingActionId.set(action.id);
    const c = action.config ?? {};
    this.actionForm.reset({
      actionKind: action.actionKind,
      ordinal: action.ordinal,
      emailTemplateId: c.emailTemplateId ?? '',
      customFieldId: c.customFieldId ?? '',
      value: c.value ?? '',
      targetStageId: c.targetStageId ?? '',
      chatChannelId: c.chatChannelId ?? '',
    });
  }

  cancelActionForm(): void {
    this.activeActionRuleId.set(null);
    this.editingActionId.set(null);
  }

  private buildActionConfig(raw: ActionFormValue): AutomationActionConfig {
    switch (raw.actionKind) {
      case AutomationActionKindConstants.SendEmail:
        return { emailTemplateId: raw.emailTemplateId || null };
      case AutomationActionKindConstants.SetCustomField:
        return { customFieldId: raw.customFieldId || null, value: raw.value || null };
      case AutomationActionKindConstants.AddNote:
        return { value: raw.value || null };
      case AutomationActionKindConstants.AddTag:
        return { value: raw.value || null };
      case AutomationActionKindConstants.MoveStage:
        return { targetStageId: raw.targetStageId || null };
      case AutomationActionKindConstants.PostToChat:
        return { chatChannelId: raw.chatChannelId || null, value: raw.value || null };
      // NotifyReferrer is never selectable from this form's own actionKinds list (see
      // SELECTABLE_ACTION_KINDS above) -- kept exhaustive here only so a pre-existing
      // NotifyReferrer action (created outside this UI) never crashes this switch if it's ever
      // re-saved through some future path.
      default:
        return {};
    }
  }

  submitAction(rule: AutomationRule): void {
    if (this.actionForm.invalid) {
      this.actionForm.markAllAsTouched();
      return;
    }

    if (this.savingAction()) {
      return;
    }
    this.savingAction.set(true);

    const raw: ActionFormValue = this.actionForm.getRawValue();
    const payload: CreateActionPayload | UpdateActionPayload = {
      actionKind: raw.actionKind,
      ordinal: raw.ordinal,
      config: this.buildActionConfig(raw),
    };
    const editingId = this.editingActionId();

    if (editingId) {
      this.automationService.updateAction(editingId, payload).pipe(finalize(() => this.savingAction.set(false))).subscribe({
        next: (updated) => {
          this.replaceAction(rule.id, updated);
          this.toastService.success('Action updated.');
          this.cancelActionForm();
        },
        error: (err) =>
          this.toastService.error(
            extractServerErrorMessage(err, "Couldn't update action. Please try again."),
          ),
      });
      return;
    }

    this.automationService.addAction(rule.id, payload).pipe(finalize(() => this.savingAction.set(false))).subscribe({
      next: (created) => {
        this.addActionToState(rule.id, created);
        this.toastService.success('Action added.');
        this.cancelActionForm();
      },
      error: (err) =>
        this.toastService.error(
          extractServerErrorMessage(err, "Couldn't add action. Please try again."),
        ),
    });
  }

  async deleteAction(rule: AutomationRule, action: AutomationAction): Promise<void> {
    if (!(await this.confirmService.confirmDelete('this action'))) {
      return;
    }
    this.automationService.deleteAction(action.id).subscribe({
      next: () => {
        this.removeActionFromState(rule.id, action.id);
        this.toastService.success('Action deleted.');
      },
      error: (err) =>
        this.toastService.error(
          extractServerErrorMessage(err, "Couldn't delete action. Please try again."),
        ),
    });
  }

  private replaceAction(ruleId: string, updated: AutomationAction): void {
    this.rules.update((list) =>
      list.map((r) =>
        r.id === ruleId
          ? { ...r, actions: r.actions.map((a) => (a.id === updated.id ? updated : a)) }
          : r,
      ),
    );
  }

  private addActionToState(ruleId: string, created: AutomationAction): void {
    this.rules.update((list) =>
      list.map((r) => (r.id === ruleId ? { ...r, actions: [...r.actions, created] } : r)),
    );
  }

  private removeActionFromState(ruleId: string, actionId: string): void {
    this.rules.update((list) =>
      list.map((r) =>
        r.id === ruleId ? { ...r, actions: r.actions.filter((a) => a.id !== actionId) } : r,
      ),
    );
  }

  // --- Run history ---

  private loadRuns(ruleId: string): void {
    this.runsLoading.set(true);
    this.runsLoadError.set(false);
    const currentPage = this.runsPage();

    this.automationService
      .listRuns(ruleId, currentPage, this.runsPageSize())
      .pipe(
        catchError(() => {
          this.runsLoadError.set(true);
          return of<PaginatedResult<AutomationRun>>({
            items: [],
            totalItems: 0,
            pageNumber: currentPage,
            pageSize: this.runsPageSize(),
            totalPages: 0,
          });
        }),
      )
      .subscribe((result) => {
        this.runs.set(result.items);
        this.runsTotalItems.set(result.totalItems);
        this.runsTotalPages.set(result.totalPages);
        this.runsLoading.set(false);
      });
  }

  /** `app-paginator`'s (pageChange) for the expanded rule's run history. */
  goToRunsPage(rule: AutomationRule, page: number): void {
    if (page < 1 || page > this.runsTotalPages() || page === this.runsPage()) {
      return;
    }
    this.runsPage.set(page);
    this.loadRuns(rule.id);
  }

  /** `app-paginator`'s (pageSizeChange) for the run history: a new size restarts at page 1. */
  changeRunsPageSize(rule: AutomationRule, size: number): void {
    this.runsPageSize.set(size);
    this.runsPage.set(1);
    this.loadRuns(rule.id);
  }
}
