import { Component, computed, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { catchError, finalize, of } from 'rxjs';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton';
import { SkeletonListComponent } from '../../../shared/components/skeleton/skeleton-list';
import { ButtonComponent } from '../../../shared/components/button/button';
import { CardComponent } from '../../../shared/components/card/card';
import { ModalComponent } from '../../../shared/components/modal/modal';
import { FormFieldComponent } from '../../../shared/components/form-field/form-field';
import { ToggleComponent } from '../../../shared/components/toggle/toggle';
import { ToastService } from '../../../shared/notifications/toast.service';
import { ConfirmService } from '../../../shared/services/confirm.service';
import { IconComponent } from '../../../shared/components/icon/icon';
import { extractServerErrorMessage } from '../../../shared/utils/http-error';
import { CustomField } from '../../../shared/models/custom-field';
import { EmailTemplate } from '../../../shared/models/email-template';
import { Pipeline, PipelineStage } from '../../../shared/models/pipeline';
import {
  StageTransition,
  TransitionEffect,
  TransitionEffectConfig,
  TransitionRule,
  TransitionRuleConfig,
} from '../../../shared/models/workflow';
import { PipelineService } from '../../../shared/services/pipeline.service';
import { EmailTemplateService } from '../../../shared/services/email-template.service';
import { WorkflowService } from '../../../shared/services/workflow.service';
import { CustomFieldService } from '../custom-fields/custom-field.service';
import { EffectKindConstants } from '../../../api/models/effect-kind-constants';
import { FilterOperatorConstants } from '../../../api/models/filter-operator-constants';
import { JobRoleConstants } from '../../../api/models/job-role-constants';
import { RuleKindConstants } from '../../../api/models/rule-kind-constants';
import { RulePhaseConstants } from '../../../api/models/rule-phase-constants';
import { HintComponent } from '../../../shared/components/hint/hint';
import { usePageTour } from '../../../shared/tours';
import { PIPELINES_TOUR } from './pipelines.tour';
import { PageHelpComponent } from '../../../shared/components/page-help/page-help';

/** Rule kinds whose config sub-form has at least one field. The other four (NotSameActorAs,
 * AllInterviewsComplete, OpeningApproved, HasAttachment) show a short explanatory line instead of
 * an empty form — see shared/models/workflow.ts's own doc comment for why NotSameActorAs belongs
 * in this "no config" set despite what either TransitionRuleConfigModel.cs's doc comment or
 * TIER0-CHUNK16-SPEC.md §4/§5 claims: the real evaluator (TransitionRuleEvaluationService)
 * reads no Config field at all for NotSameActorAs. */
const RULE_KINDS_WITH_CONFIG = new Set<RuleKindConstants>([
  RuleKindConstants.ActorHasJobRole,
  RuleKindConstants.HasPassedStage,
  RuleKindConstants.FieldRequired,
  RuleKindConstants.CustomFieldMatches,
  RuleKindConstants.MinScorecards,
  RuleKindConstants.DaysInStageAtLeast,
]);

interface RuleFormValue {
  ruleKind: RuleKindConstants;
  phase: RulePhaseConstants;
  ordinal: number;
  errorMessage: string;
  jobRole: JobRoleConstants | '';
  stageId: string;
  customFieldId: string;
  operator: FilterOperatorConstants | '';
  value: string;
  minCount: number;
  days: number;
}

interface EffectFormValue {
  effectKind: EffectKindConstants;
  ordinal: number;
  emailTemplateId: string;
  customFieldId: string;
  value: string;
}

/**
 * Per-pipeline admin editor for StageTransitions and their Rules/Effects (TIER0-CHUNK16-SPEC.md
 * §4/§7/§8, Website/AGENTS.md's Chunk 16 design notes). Structured like CustomFieldsComponent/
 * JobScorecardComponent: signal-based lists plus showForm/editingId-shaped inline create/edit
 * forms, never a modal — nested two levels deep (transition -> rule/effect) the same way
 * JobScorecardComponent nests category -> attribute.
 *
 * Expand/collapse: a single `expandedTransitionId` signal (not one signal per row) — only one
 * transition's rules/effects are shown at a time, collapsing whichever was open before. This
 * keeps the page from growing unbounded as transitions accumulate, matching the "one inline form
 * open at a time" discipline every other admin screen in this app already follows for its own
 * create/edit forms.
 *
 * This is "Part A" only (TIER0-CHUNK16-SPEC.md's Angular design notes, Website/AGENTS.md Chunk
 * 16 entry) — the board/ticket-detail available-transitions affordance is separate, dispatched
 * work, not built here.
 */
@Component({
  selector: 'app-pipelines',
  standalone: true,
  imports: [PageHelpComponent, ReactiveFormsModule, IconComponent, ButtonComponent, CardComponent, ModalComponent, FormFieldComponent, ToggleComponent, SkeletonComponent, SkeletonListComponent, HintComponent],
  templateUrl: './pipelines.html',
  styleUrl: './pipelines.scss',
})
export class PipelinesComponent {
  private readonly fb = inject(FormBuilder);
  private readonly pipelineService = inject(PipelineService);
  private readonly workflowService = inject(WorkflowService);
  private readonly customFieldService = inject(CustomFieldService);
  private readonly emailTemplateService = inject(EmailTemplateService);
  private readonly toastService = inject(ToastService);
  private readonly confirmService = inject(ConfirmService);

  // Exposed so the template can compare against these enums' members directly, the same
  // convention features/analytics/analytics.ts already uses for ReportTypeConstants.
  readonly RuleKindConstants = RuleKindConstants;
  readonly EffectKindConstants = EffectKindConstants;

  readonly ruleKinds = Object.values(RuleKindConstants);
  readonly rulePhases = Object.values(RulePhaseConstants);
  readonly effectKinds = Object.values(EffectKindConstants);
  readonly jobRoles = Object.values(JobRoleConstants);
  readonly filterOperators = Object.values(FilterOperatorConstants);

  readonly pipelines = signal<Pipeline[]>([]);
  readonly selectedPipelineId = signal<string | null>(null);
  readonly selectedPipeline = computed(
    () => this.pipelines().find((p) => p.id === this.selectedPipelineId()) ?? null,
  );

  readonly transitions = signal<StageTransition[]>([]);
  readonly pipelinesLoading = signal(true);
  readonly loadingTransitions = signal(false);
  readonly loadError = signal(false);

  readonly customFields = signal<CustomField[]>([]);
  readonly emailTemplates = signal<EmailTemplate[]>([]);

  /** Only one transition's rules/effects section is expanded at a time — see this class's own
   * doc comment for why. */
  readonly expandedTransitionId = signal<string | null>(null);

  // --- Transition inline create/edit form (only one open at a time) ---
  readonly showTransitionForm = signal(false);
  readonly editingTransitionId = signal<string | null>(null);
  readonly transitionForm = this.fb.nonNullable.group({
    fromStageId: [''],
    toStageId: ['', Validators.required],
    name: ['', Validators.required],
    isActive: [true],
  });

  // --- Rule inline create/edit form (only one open at a time, scoped to one transition) ---
  readonly activeRuleTransitionId = signal<string | null>(null);
  readonly editingRuleId = signal<string | null>(null);
  readonly ruleForm = this.fb.nonNullable.group({
    ruleKind: [RuleKindConstants.ActorHasJobRole, Validators.required],
    phase: [RulePhaseConstants.Condition, Validators.required],
    ordinal: [0],
    errorMessage: [''],
    jobRole: ['' as JobRoleConstants | ''],
    stageId: [''],
    customFieldId: [''],
    operator: ['' as FilterOperatorConstants | ''],
    value: [''],
    minCount: [0],
    days: [0],
  });

  // --- Effect inline create/edit form (only one open at a time, scoped to one transition) ---
  readonly activeEffectTransitionId = signal<string | null>(null);
  readonly editingEffectId = signal<string | null>(null);
  readonly effectForm = this.fb.nonNullable.group({
    effectKind: [EffectKindConstants.SendEmail, Validators.required],
    ordinal: [0],
    emailTemplateId: [''],
    customFieldId: [''],
    value: [''],
  });

  // --- Stage limits (Chunk 52c): soft per-column ticket limits, edited inline per stage ---
  /** Unsaved min/max text per stage id; a stage with no entry shows its saved limits. */
  readonly limitDrafts = signal<Record<string, { min: string; max: string }>>({});
  /** Stage ids whose limits are being saved (blocks double submit). */
  readonly savingLimits = signal<ReadonlySet<string>>(new Set());

  /** True while this form's request is in flight; blocks double submit. */
  readonly savingTransition = signal(false);
  /** True while this form's request is in flight; blocks double submit. */
  readonly savingRule = signal(false);
  /** True while this form's request is in flight; blocks double submit. */
  readonly savingEffect = signal(false);

  constructor() {
    usePageTour(PIPELINES_TOUR);
    this.pipelineService
      .list()
      .pipe(catchError(() => of<Pipeline[]>([])))
      .subscribe((pipelines) => {
        this.pipelines.set(pipelines);
        this.pipelinesLoading.set(false);
        const defaultPipeline = pipelines.find((p) => p.isDefault) ?? pipelines[0] ?? null;
        if (defaultPipeline) {
          this.selectPipeline(defaultPipeline.id);
        }
      });

    this.customFieldService
      .list()
      .pipe(catchError(() => of<CustomField[]>([])))
      .subscribe((fields) => this.customFields.set(fields));

    this.emailTemplateService
      .list()
      .pipe(catchError(() => of<EmailTemplate[]>([])))
      .subscribe((templates) => this.emailTemplates.set(templates));
  }

  // --- Pipeline selection ---

  onPipelineChange(event: Event): void {
    this.selectPipeline((event.target as HTMLSelectElement).value);
  }

  private selectPipeline(pipelineId: string): void {
    this.selectedPipelineId.set(pipelineId);
    this.limitDrafts.set({});
    this.expandedTransitionId.set(null);
    this.cancelTransitionForm();
    this.loadTransitions(pipelineId);
  }

  private loadTransitions(pipelineId: string): void {
    this.loadingTransitions.set(true);
    this.loadError.set(false);
    this.workflowService.listForPipeline(pipelineId).subscribe({
      next: (transitions) => {
        this.transitions.set(transitions.map((t) => this.normalizeTransition(t)));
        this.loadingTransitions.set(false);
      },
      error: () => {
        this.transitions.set([]);
        this.loadingTransitions.set(false);
        this.loadError.set(true);
      },
    });
  }

  /** Rules/Effects come back typed nullable on the wire (StageTransitionModel.Rules/Effects
   * carry no [Required], per CONVENTIONS.md A9 — they're reference-typed collections, not
   * non-nullable scalars) even though the service always populates them as an empty list at
   * worst. Defaulting to [] here keeps every template `@for` below simple. */
  private normalizeTransition(t: StageTransition): StageTransition {
    return { ...t, rules: t.rules ?? [], effects: t.effects ?? [] };
  }

  // --- Stage limits ---

  /** The text shown in a stage's Min/Max boxes: the unsaved draft, else the saved limit. */
  limitText(stage: PipelineStage, which: 'min' | 'max'): string {
    const draft = this.limitDrafts()[stage.id];
    if (draft) {
      return draft[which];
    }
    const saved = which === 'min' ? stage.minTickets : stage.maxTickets;
    return saved == null ? '' : String(saved);
  }

  onLimitInput(stage: PipelineStage, which: 'min' | 'max', event: Event): void {
    const value = (event.target as HTMLInputElement).value;
    const current = { min: this.limitText(stage, 'min'), max: this.limitText(stage, 'max') };
    this.limitDrafts.update((d) => ({ ...d, [stage.id]: { ...current, [which]: value } }));
  }

  /** Blank means no limit; otherwise a whole number of 0 or more. `undefined` marks unparseable text. */
  private parseLimit(text: string): number | null | undefined {
    const trimmed = text.trim();
    if (trimmed === '') {
      return null;
    }
    return /^\d{1,6}$/.test(trimmed) ? Number(trimmed) : undefined;
  }

  /** The parsed limits of a stage's boxes, or null when either box holds something that is not a whole number. */
  private parsedLimits(stage: PipelineStage): { minTickets: number | null; maxTickets: number | null } | null {
    const min = this.parseLimit(this.limitText(stage, 'min'));
    const max = this.parseLimit(this.limitText(stage, 'max'));
    return min === undefined || max === undefined ? null : { minTickets: min, maxTickets: max };
  }

  /** Mirrors the server's rule: whole numbers, 0 <= Min <= Max. Null while the boxes are fine. */
  limitError(stage: PipelineStage): string | null {
    const limits = this.parsedLimits(stage);
    if (!limits) {
      return 'Use whole numbers of 0 or more, or leave a box empty for no limit.';
    }
    if (limits.minTickets !== null && limits.maxTickets !== null && limits.minTickets > limits.maxTickets) {
      return 'The minimum can not be higher than the maximum.';
    }
    return null;
  }

  limitsDirty(stage: PipelineStage): boolean {
    return (
      this.limitText(stage, 'min') !== (stage.minTickets == null ? '' : String(stage.minTickets)) ||
      this.limitText(stage, 'max') !== (stage.maxTickets == null ? '' : String(stage.maxTickets))
    );
  }

  saveLimits(stage: PipelineStage): void {
    const limits = this.parsedLimits(stage);
    if (!limits || this.limitError(stage) || this.savingLimits().has(stage.id)) {
      return;
    }
    this.savingLimits.update((s) => new Set(s).add(stage.id));
    this.pipelineService.updateStage(stage, limits).subscribe({
      next: () => {
        this.finishLimitSave(stage.id);
        this.limitDrafts.update((drafts) => {
          const rest = { ...drafts };
          delete rest[stage.id];
          return rest;
        });
        this.pipelines.update((all) =>
          all.map((p) => ({ ...p, stages: p.stages.map((s) => (s.id === stage.id ? { ...s, ...limits } : s)) })),
        );
        this.toastService.success(`Limits saved for ${stage.name}.`);
      },
      error: (err) => {
        this.finishLimitSave(stage.id);
        this.toastService.error(extractServerErrorMessage(err, "Couldn't save the stage limits. Please try again."));
      },
    });
  }

  private finishLimitSave(stageId: string): void {
    this.savingLimits.update((s) => {
      const next = new Set(s);
      next.delete(stageId);
      return next;
    });
  }

  // --- Lookups for display ---

  stagesFor(pipeline: Pipeline | null): PipelineStage[] {
    return pipeline?.stages ?? [];
  }

  stageName(stageId: string | null | undefined): string {
    if (!stageId) return '(Any stage)';
    return this.selectedPipeline()?.stages.find((s) => s.id === stageId)?.name ?? 'Unknown stage';
  }

  customFieldName(customFieldId: string | null | undefined): string {
    if (!customFieldId) return '(none)';
    return this.customFields().find((f) => f.id === customFieldId)?.name ?? 'Unknown field';
  }

  emailTemplateName(templateId: string | null | undefined): string {
    if (!templateId) return '(none)';
    return this.emailTemplates().find((t) => t.id === templateId)?.name ?? 'Unknown template';
  }

  // --- Transition CRUD ---

  startCreateTransition(): void {
    this.editingTransitionId.set(null);
    this.transitionForm.reset({ fromStageId: '', toStageId: '', name: '', isActive: true });
    this.showTransitionForm.set(true);
  }

  startEditTransition(transition: StageTransition): void {
    this.editingTransitionId.set(transition.id);
    this.transitionForm.reset({
      fromStageId: transition.fromStageId ?? '',
      toStageId: transition.toStageId,
      name: transition.name,
      isActive: transition.isActive,
    });
    this.showTransitionForm.set(true);
  }

  cancelTransitionForm(): void {
    this.showTransitionForm.set(false);
    this.editingTransitionId.set(null);
  }

  submitTransition(): void {
    if (this.transitionForm.invalid) {
      this.transitionForm.markAllAsTouched();
      return;
    }
    const pipelineId = this.selectedPipelineId();
    if (!pipelineId) return;

    const raw = this.transitionForm.getRawValue();
    const payload = {
      fromStageId: raw.fromStageId === '' ? null : raw.fromStageId,
      toStageId: raw.toStageId,
      name: raw.name,
      isActive: raw.isActive,
    };
    const editingId = this.editingTransitionId();

    if (editingId) {
      this.workflowService.updateTransition(editingId, payload).pipe(finalize(() => this.savingTransition.set(false))).subscribe({
        next: (updated) => {
          const normalized = this.normalizeTransition(updated);
          this.transitions.update((list) =>
            list.map((t) => (t.id === normalized.id ? normalized : t)),
          );
          this.toastService.success('Transition updated.');
          this.cancelTransitionForm();
        },
        error: (err) =>
          this.toastService.error(
            extractServerErrorMessage(err, "Couldn't update transition. Please try again."),
          ),
      });
      return;
    }

    if (this.savingTransition()) {
      return;
    }
    this.savingTransition.set(true);

    this.workflowService.createTransition(pipelineId, payload).pipe(finalize(() => this.savingTransition.set(false))).subscribe({
      next: (created) => {
        this.transitions.update((list) => [...list, this.normalizeTransition(created)]);
        this.toastService.success('Transition created.');
        this.cancelTransitionForm();
      },
      error: (err) =>
        this.toastService.error(
          extractServerErrorMessage(err, "Couldn't create transition. Please try again."),
        ),
    });
  }

  async deleteTransition(transition: StageTransition): Promise<void> {
    if (!(await this.confirmService.confirmDelete(`transition "${transition.name}"`))) {
      return;
    }
    const previous = this.transitions();
    this.transitions.update((list) => list.filter((t) => t.id !== transition.id));
    if (this.expandedTransitionId() === transition.id) {
      this.expandedTransitionId.set(null);
    }

    this.workflowService.deleteTransition(transition.id).subscribe({
      next: () => this.toastService.success(`Deleted "${transition.name}".`),
      error: (err) => {
        this.transitions.set(previous);
        this.toastService.error(
          extractServerErrorMessage(err, `Couldn't delete "${transition.name}". Please try again.`),
        );
      },
    });
  }

  // --- Expand/collapse ---

  toggleExpanded(transition: StageTransition): void {
    this.expandedTransitionId.set(
      this.expandedTransitionId() === transition.id ? null : transition.id,
    );
  }

  // --- Rule display helpers ---

  ruleKindNeedsConfig(kind: RuleKindConstants): boolean {
    return RULE_KINDS_WITH_CONFIG.has(kind);
  }

  ruleDescription(rule: TransitionRule): string {
    const c = rule.config ?? {};
    switch (rule.ruleKind) {
      case RuleKindConstants.ActorHasJobRole:
        return `actor holds job role "${c.jobRole ?? '?'}"`;
      case RuleKindConstants.HasPassedStage:
        return `candidate has passed stage "${this.stageName(c.stageId)}"`;
      case RuleKindConstants.FieldRequired:
        return `field "${this.customFieldName(c.customFieldId)}" is required`;
      case RuleKindConstants.CustomFieldMatches:
        return `field "${this.customFieldName(c.customFieldId)}" ${c.operator ?? '?'} "${c.value ?? ''}"`;
      case RuleKindConstants.MinScorecards:
        return `at least ${c.minCount ?? '?'} submitted scorecards`;
      case RuleKindConstants.NotSameActorAs:
        return 'the mover must not be the ticket\'s scorecard submitter';
      case RuleKindConstants.AllInterviewsComplete:
        return "every scheduled interview's window has passed";
      case RuleKindConstants.OpeningApproved:
        return 'the job has an approved, open, unfilled opening';
      case RuleKindConstants.DaysInStageAtLeast:
        return `at least ${c.days ?? '?'} days in the current stage`;
      case RuleKindConstants.HasAttachment:
        return "candidate has a resume attached";
      default:
        return '';
    }
  }

  // --- Effect display helpers ---

  effectDescription(effect: TransitionEffect): string {
    const c = effect.config ?? {};
    switch (effect.effectKind) {
      case EffectKindConstants.SendEmail:
        return `sends email "${this.emailTemplateName(c.emailTemplateId)}"`;
      case EffectKindConstants.SetCustomField:
        return `sets "${this.customFieldName(c.customFieldId)}" to "${c.value ?? ''}"`;
      case EffectKindConstants.AddNote:
        return `adds note: "${c.value ?? ''}"`;
      case EffectKindConstants.CreateAssignment:
        return 'records the placement (assignment) from the job dates';
      case EffectKindConstants.CreateSubmittal:
        return 'records the submittal to the client contact';
      default:
        return '';
    }
  }

  // --- Rule CRUD ---

  startCreateRule(transition: StageTransition): void {
    this.activeRuleTransitionId.set(transition.id);
    this.editingRuleId.set(null);
    this.ruleForm.reset({
      ruleKind: RuleKindConstants.ActorHasJobRole,
      phase: RulePhaseConstants.Condition,
      ordinal: transition.rules.length,
      errorMessage: '',
      jobRole: '',
      stageId: '',
      customFieldId: '',
      operator: '',
      value: '',
      minCount: 0,
      days: 0,
    });
  }

  startEditRule(transition: StageTransition, rule: TransitionRule): void {
    this.activeRuleTransitionId.set(transition.id);
    this.editingRuleId.set(rule.id);
    const c = rule.config ?? {};
    this.ruleForm.reset({
      ruleKind: rule.ruleKind,
      phase: rule.phase,
      ordinal: rule.ordinal,
      errorMessage: rule.errorMessage ?? '',
      jobRole: c.jobRole ?? '',
      stageId: c.stageId ?? '',
      customFieldId: c.customFieldId ?? '',
      operator: c.operator ?? '',
      value: c.value ?? '',
      minCount: c.minCount ?? 0,
      days: c.days ?? 0,
    });
  }

  cancelRuleForm(): void {
    this.activeRuleTransitionId.set(null);
    this.editingRuleId.set(null);
  }

  private buildRuleConfig(raw: RuleFormValue): TransitionRuleConfig {
    switch (raw.ruleKind) {
      case RuleKindConstants.ActorHasJobRole:
        return { jobRole: raw.jobRole || null };
      case RuleKindConstants.HasPassedStage:
        return { stageId: raw.stageId || null };
      case RuleKindConstants.FieldRequired:
        return { customFieldId: raw.customFieldId || null };
      case RuleKindConstants.CustomFieldMatches:
        return {
          customFieldId: raw.customFieldId || null,
          operator: raw.operator || null,
          value: raw.value || null,
        };
      case RuleKindConstants.MinScorecards:
        return { minCount: raw.minCount };
      case RuleKindConstants.DaysInStageAtLeast:
        return { days: raw.days };
      // NotSameActorAs/AllInterviewsComplete/OpeningApproved/HasAttachment read no config field
      // at all — see this file's own RULE_KINDS_WITH_CONFIG comment and shared/models/workflow.ts.
      default:
        return {};
    }
  }

  submitRule(transition: StageTransition): void {
    if (this.ruleForm.invalid) {
      this.ruleForm.markAllAsTouched();
      return;
    }

    if (this.savingRule()) {
      return;
    }
    this.savingRule.set(true);

    const raw = this.ruleForm.getRawValue();
    const payload = {
      ruleKind: raw.ruleKind,
      phase: raw.phase,
      ordinal: raw.ordinal,
      errorMessage: raw.errorMessage === '' ? null : raw.errorMessage,
      config: this.buildRuleConfig(raw),
    };
    const editingId = this.editingRuleId();

    if (editingId) {
      this.workflowService.updateRule(editingId, payload).pipe(finalize(() => this.savingRule.set(false))).subscribe({
        next: (updated) => {
          this.replaceRule(transition.id, updated);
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

    this.workflowService.addRule(transition.id, payload).pipe(finalize(() => this.savingRule.set(false))).subscribe({
      next: (created) => {
        this.addRuleToState(transition.id, created);
        this.toastService.success('Rule added.');
        this.cancelRuleForm();
      },
      error: (err) =>
        this.toastService.error(
          extractServerErrorMessage(err, "Couldn't add rule. Please try again."),
        ),
    });
  }

  async deleteRule(transition: StageTransition, rule: TransitionRule): Promise<void> {
    if (!(await this.confirmService.confirmDelete('this rule'))) {
      return;
    }
    this.workflowService.deleteRule(rule.id).subscribe({
      next: () => {
        this.removeRuleFromState(transition.id, rule.id);
        this.toastService.success('Rule deleted.');
      },
      error: (err) =>
        this.toastService.error(
          extractServerErrorMessage(err, "Couldn't delete rule. Please try again."),
        ),
    });
  }

  private replaceRule(transitionId: string, updated: TransitionRule): void {
    this.transitions.update((list) =>
      list.map((t) =>
        t.id === transitionId
          ? { ...t, rules: t.rules.map((r) => (r.id === updated.id ? updated : r)) }
          : t,
      ),
    );
  }

  private addRuleToState(transitionId: string, created: TransitionRule): void {
    this.transitions.update((list) =>
      list.map((t) => (t.id === transitionId ? { ...t, rules: [...t.rules, created] } : t)),
    );
  }

  private removeRuleFromState(transitionId: string, ruleId: string): void {
    this.transitions.update((list) =>
      list.map((t) =>
        t.id === transitionId ? { ...t, rules: t.rules.filter((r) => r.id !== ruleId) } : t,
      ),
    );
  }

  // --- Effect CRUD ---

  startCreateEffect(transition: StageTransition): void {
    this.activeEffectTransitionId.set(transition.id);
    this.editingEffectId.set(null);
    this.effectForm.reset({
      effectKind: EffectKindConstants.SendEmail,
      ordinal: transition.effects.length,
      emailTemplateId: '',
      customFieldId: '',
      value: '',
    });
  }

  startEditEffect(transition: StageTransition, effect: TransitionEffect): void {
    this.activeEffectTransitionId.set(transition.id);
    this.editingEffectId.set(effect.id);
    const c = effect.config ?? {};
    this.effectForm.reset({
      effectKind: effect.effectKind,
      ordinal: effect.ordinal,
      emailTemplateId: c.emailTemplateId ?? '',
      customFieldId: c.customFieldId ?? '',
      value: c.value ?? '',
    });
  }

  cancelEffectForm(): void {
    this.activeEffectTransitionId.set(null);
    this.editingEffectId.set(null);
  }

  private buildEffectConfig(raw: EffectFormValue): TransitionEffectConfig {
    switch (raw.effectKind) {
      case EffectKindConstants.SendEmail:
        return { emailTemplateId: raw.emailTemplateId || null };
      case EffectKindConstants.SetCustomField:
        return { customFieldId: raw.customFieldId || null, value: raw.value || null };
      case EffectKindConstants.AddNote:
        return { value: raw.value || null };
      default:
        return {};
    }
  }

  submitEffect(transition: StageTransition): void {
    if (this.effectForm.invalid) {
      this.effectForm.markAllAsTouched();
      return;
    }

    if (this.savingEffect()) {
      return;
    }
    this.savingEffect.set(true);

    const raw = this.effectForm.getRawValue();
    const payload = {
      effectKind: raw.effectKind,
      ordinal: raw.ordinal,
      config: this.buildEffectConfig(raw),
    };
    const editingId = this.editingEffectId();

    if (editingId) {
      this.workflowService.updateEffect(editingId, payload).pipe(finalize(() => this.savingEffect.set(false))).subscribe({
        next: (updated) => {
          this.replaceEffect(transition.id, updated);
          this.toastService.success('Effect updated.');
          this.cancelEffectForm();
        },
        error: (err) =>
          this.toastService.error(
            extractServerErrorMessage(err, "Couldn't update effect. Please try again."),
          ),
      });
      return;
    }

    this.workflowService.addEffect(transition.id, payload).pipe(finalize(() => this.savingEffect.set(false))).subscribe({
      next: (created) => {
        this.addEffectToState(transition.id, created);
        this.toastService.success('Effect added.');
        this.cancelEffectForm();
      },
      error: (err) =>
        this.toastService.error(
          extractServerErrorMessage(err, "Couldn't add effect. Please try again."),
        ),
    });
  }

  async deleteEffect(transition: StageTransition, effect: TransitionEffect): Promise<void> {
    if (!(await this.confirmService.confirmDelete('this effect'))) {
      return;
    }
    this.workflowService.deleteEffect(effect.id).subscribe({
      next: () => {
        this.removeEffectFromState(transition.id, effect.id);
        this.toastService.success('Effect deleted.');
      },
      error: (err) =>
        this.toastService.error(
          extractServerErrorMessage(err, "Couldn't delete effect. Please try again."),
        ),
    });
  }

  private replaceEffect(transitionId: string, updated: TransitionEffect): void {
    this.transitions.update((list) =>
      list.map((t) =>
        t.id === transitionId
          ? { ...t, effects: t.effects.map((e) => (e.id === updated.id ? updated : e)) }
          : t,
      ),
    );
  }

  private addEffectToState(transitionId: string, created: TransitionEffect): void {
    this.transitions.update((list) =>
      list.map((t) => (t.id === transitionId ? { ...t, effects: [...t.effects, created] } : t)),
    );
  }

  private removeEffectFromState(transitionId: string, effectId: string): void {
    this.transitions.update((list) =>
      list.map((t) =>
        t.id === transitionId ? { ...t, effects: t.effects.filter((e) => e.id !== effectId) } : t,
      ),
    );
  }
}
