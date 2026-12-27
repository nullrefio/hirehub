import { TestBed } from '@angular/core/testing';
import { NEVER, of, throwError } from 'rxjs';
import { EffectKindConstants } from '../../../api/models/effect-kind-constants';
import { FilterOperatorConstants } from '../../../api/models/filter-operator-constants';
import { JobRoleConstants } from '../../../api/models/job-role-constants';
import { RuleKindConstants } from '../../../api/models/rule-kind-constants';
import { RulePhaseConstants } from '../../../api/models/rule-phase-constants';
import { StageKindConstants } from '../../../api/models/stage-kind-constants';
import { ToastService } from '../../../shared/notifications/toast.service';
import { StageTransition, TransitionEffect, TransitionRule } from '../../../shared/models/workflow';
import { StageMilestone } from '../../../shared/models/pipeline';
import { EmailTemplateService } from '../../../shared/services/email-template.service';
import { PipelineService } from '../../../shared/services/pipeline.service';
import { WorkflowService } from '../../../shared/services/workflow.service';
import { CustomFieldService } from '../custom-fields/custom-field.service';
import { PipelinesComponent } from './pipelines';
import { ConfirmService } from '../../../shared/services/confirm.service';

describe('PipelinesComponent', () => {
  const confirmSvc = { confirmDelete: vi.fn().mockResolvedValue(true), confirm: vi.fn().mockResolvedValue(true) };
  const stage = (id: string, name: string) => ({
    id,
    pipelineId: 'p1',
    name,
    ordinal: 0,
    kind: StageKindConstants.Active,
    milestone: StageMilestone.Sourced,
    isSelectionProcedure: false,
  });
  const p1 = { id: 'p1', name: 'Main', isDefault: false, isActive: true, stages: [stage('s1', 'Screen'), stage('s2', 'Offer')] };
  const p2 = { id: 'p2', name: 'Other', isDefault: true, isActive: true, stages: [stage('s9', 'Intake')] };

  const rule1: TransitionRule = {
    id: 'r1',
    ruleKind: RuleKindConstants.MinScorecards,
    phase: RulePhaseConstants.Condition,
    ordinal: 0,
    errorMessage: null,
    config: { minCount: 2 },
  } as TransitionRule;
  const effect1: TransitionEffect = {
    id: 'e1',
    effectKind: EffectKindConstants.SendEmail,
    ordinal: 0,
    config: { emailTemplateId: 't1' },
  } as TransitionEffect;
  const t1 = {
    id: 'tr1',
    fromStageId: null,
    toStageId: 's2',
    name: 'Advance',
    isActive: true,
    rules: [rule1],
    effects: [effect1],
  } as unknown as StageTransition;
  const t2 = {
    id: 'tr2',
    fromStageId: 's1',
    toStageId: 's2',
    name: 'Bare',
    isActive: false,
    rules: undefined,
    effects: undefined,
  } as unknown as StageTransition;

  const pipelineSvc = { list: vi.fn(), updateStage: vi.fn() };
  const workflowSvc = {
    listForPipeline: vi.fn(),
    createTransition: vi.fn(),
    updateTransition: vi.fn(),
    deleteTransition: vi.fn(),
    addRule: vi.fn(),
    updateRule: vi.fn(),
    deleteRule: vi.fn(),
    addEffect: vi.fn(),
    updateEffect: vi.fn(),
    deleteEffect: vi.fn(),
  };
  const fieldSvc = { list: vi.fn() };
  const templateSvc = { list: vi.fn() };
  const toast = { success: vi.fn(), error: vi.fn() };

  let fixture: ReturnType<typeof TestBed.createComponent<PipelinesComponent>>;

  function create() {
    TestBed.configureTestingModule({
      imports: [PipelinesComponent],
      providers: [
        { provide: ConfirmService, useValue: confirmSvc },
        { provide: PipelineService, useValue: pipelineSvc },
        { provide: WorkflowService, useValue: workflowSvc },
        { provide: CustomFieldService, useValue: fieldSvc },
        { provide: EmailTemplateService, useValue: templateSvc },
        { provide: ToastService, useValue: toast },
      ],
    });
    fixture = TestBed.createComponent(PipelinesComponent);
    fixture.detectChanges();
    return { fixture, c: fixture.componentInstance };
  }

  beforeEach(() => {
    Object.values(workflowSvc).forEach((m) => m.mockReset());
    workflowSvc.listForPipeline.mockReturnValue(of([t1, t2]));
    pipelineSvc.list.mockReset().mockReturnValue(of([p1, p2]));
    pipelineSvc.updateStage.mockReset();
    fieldSvc.list.mockReset().mockReturnValue(of([{ id: 'f1', name: 'Salary' }]));
    templateSvc.list.mockReset().mockReturnValue(of([{ id: 't1', name: 'Hello' }]));
    toast.success.mockReset();
    toast.error.mockReset();
  });

  describe('loading and selection', () => {
    it('selects the default pipeline and loads its transitions, normalizing rules/effects', () => {
      const { c } = create();
      expect(c.selectedPipelineId()).toBe('p2');
      expect(c.selectedPipeline()).toEqual(p2);
      expect(workflowSvc.listForPipeline).toHaveBeenCalledWith('p2');
      expect(c.transitions().length).toBe(2);
      expect(c.transitions()[1].rules).toEqual([]);
      expect(c.transitions()[1].effects).toEqual([]);
      expect(c.loadingTransitions()).toBe(false);
      expect(c.loadError()).toBe(false);
      expect(c.customFields().length).toBe(1);
      expect(c.emailTemplates().length).toBe(1);
    });

    it('falls back to the first pipeline when none is default', () => {
      pipelineSvc.list.mockReturnValue(of([{ ...p1 }, { ...p2, isDefault: false }]));
      const { c } = create();
      expect(c.selectedPipelineId()).toBe('p1');
    });

    it('selects nothing and loads nothing when there are no pipelines', () => {
      pipelineSvc.list.mockReturnValue(of([]));
      const { c, fixture } = create();
      expect(c.selectedPipelineId()).toBeNull();
      expect(c.selectedPipeline()).toBeNull();
      expect(workflowSvc.listForPipeline).not.toHaveBeenCalled();
      expect((fixture.nativeElement as HTMLElement).textContent).toContain('No pipelines found.');
    });

    it('treats a failed pipeline list as empty', () => {
      pipelineSvc.list.mockReturnValue(throwError(() => ({ status: 500 })));
      const { c } = create();
      expect(c.pipelines()).toEqual([]);
      expect(c.selectedPipelineId()).toBeNull();
    });

    it('degrades custom fields and email templates to empty on failure', () => {
      fieldSvc.list.mockReturnValue(throwError(() => ({})));
      templateSvc.list.mockReturnValue(throwError(() => ({})));
      const { c } = create();
      expect(c.customFields()).toEqual([]);
      expect(c.emailTemplates()).toEqual([]);
    });

    it('flags loadError and clears transitions when the transition load fails', () => {
      workflowSvc.listForPipeline.mockReturnValue(throwError(() => ({ status: 500 })));
      const { c } = create();
      expect(c.loadError()).toBe(true);
      expect(c.transitions()).toEqual([]);
      expect(c.loadingTransitions()).toBe(false);
    });

    it('onPipelineChange reselects, collapses and closes the transition form', () => {
      const { c } = create();
      c.toggleExpanded(t1);
      c.startCreateTransition();
      workflowSvc.listForPipeline.mockClear();
      c.onPipelineChange({ target: { value: 'p1' } } as unknown as Event);
      expect(c.selectedPipelineId()).toBe('p1');
      expect(c.expandedTransitionId()).toBeNull();
      expect(c.showTransitionForm()).toBe(false);
      expect(workflowSvc.listForPipeline).toHaveBeenCalledWith('p1');
    });
  });

  describe('lookups', () => {
    it('stagesFor', () => {
      const { c } = create();
      expect(c.stagesFor(p1).length).toBe(2);
      expect(c.stagesFor(null)).toEqual([]);
    });

    it('stageName resolves within the selected pipeline only', () => {
      const { c } = create();
      expect(c.stageName(null)).toBe('(Any stage)');
      expect(c.stageName('s9')).toBe('Intake');
      expect(c.stageName('s1')).toBe('Unknown stage');
    });

    it('customFieldName and emailTemplateName', () => {
      const { c } = create();
      expect(c.customFieldName(null)).toBe('(none)');
      expect(c.customFieldName('f1')).toBe('Salary');
      expect(c.customFieldName('x')).toBe('Unknown field');
      expect(c.emailTemplateName(undefined)).toBe('(none)');
      expect(c.emailTemplateName('t1')).toBe('Hello');
      expect(c.emailTemplateName('x')).toBe('Unknown template');
    });

    it('ruleKindNeedsConfig is true for the six configurable kinds only', () => {
      const { c } = create();
      const withConfig = [
        RuleKindConstants.ActorHasJobRole,
        RuleKindConstants.HasPassedStage,
        RuleKindConstants.FieldRequired,
        RuleKindConstants.CustomFieldMatches,
        RuleKindConstants.MinScorecards,
        RuleKindConstants.DaysInStageAtLeast,
      ];
      for (const k of c.ruleKinds) {
        expect(c.ruleKindNeedsConfig(k)).toBe(withConfig.includes(k));
      }
      expect(c.ruleKinds.length).toBe(10);
    });

    it('ruleDescription covers every rule kind', () => {
      const { c } = create();
      const d = (ruleKind: RuleKindConstants, config: TransitionRule['config'] = {}) =>
        c.ruleDescription({ ...rule1, ruleKind, config });
      expect(d(RuleKindConstants.ActorHasJobRole, { jobRole: JobRoleConstants.HiringManager })).toBe(
        `actor holds job role "${JobRoleConstants.HiringManager}"`,
      );
      expect(d(RuleKindConstants.ActorHasJobRole)).toBe('actor holds job role "?"');
      expect(d(RuleKindConstants.HasPassedStage, { stageId: 's9' })).toBe('candidate has passed stage "Intake"');
      expect(d(RuleKindConstants.FieldRequired, { customFieldId: 'f1' })).toBe('field "Salary" is required');
      expect(
        d(RuleKindConstants.CustomFieldMatches, {
          customFieldId: 'f1',
          operator: FilterOperatorConstants.Equals,
          value: '5',
        }),
      ).toBe(`field "Salary" ${FilterOperatorConstants.Equals} "5"`);
      expect(d(RuleKindConstants.MinScorecards, { minCount: 3 })).toBe('at least 3 submitted scorecards');
      expect(d(RuleKindConstants.MinScorecards)).toBe('at least ? submitted scorecards');
      expect(d(RuleKindConstants.DaysInStageAtLeast, { days: 7 })).toBe('at least 7 days in the current stage');
      for (const k of [
        RuleKindConstants.NotSameActorAs,
        RuleKindConstants.AllInterviewsComplete,
        RuleKindConstants.OpeningApproved,
        RuleKindConstants.HasAttachment,
      ]) {
        expect(d(k)).not.toBe('');
      }
    });

    it('ruleDescription tolerates a missing config', () => {
      const { c } = create();
      expect(c.ruleDescription({ ...rule1, config: undefined as never })).toBe('at least ? submitted scorecards');
    });

    it('effectDescription covers every effect kind', () => {
      const { c } = create();
      const d = (effectKind: EffectKindConstants, config: TransitionEffect['config']) =>
        c.effectDescription({ ...effect1, effectKind, config });
      expect(d(EffectKindConstants.SendEmail, { emailTemplateId: 't1' })).toBe('sends email "Hello"');
      expect(d(EffectKindConstants.SetCustomField, { customFieldId: 'f1', value: 'x' })).toBe(
        'sets "Salary" to "x"',
      );
      expect(d(EffectKindConstants.AddNote, { value: 'n' })).toBe('adds note: "n"');
      expect(d(EffectKindConstants.AddNote, {})).toBe('adds note: ""');
      expect(d(EffectKindConstants.CreateAssignment, {})).toBe('records the placement (assignment) from the job dates');
      expect(d(EffectKindConstants.CreateSubmittal, {})).toBe('records the submittal to the client contact');
    });
  });

  describe('transition CRUD', () => {
    it('startCreateTransition resets the form', () => {
      const { c } = create();
      c.startEditTransition(t1);
      c.startCreateTransition();
      expect(c.editingTransitionId()).toBeNull();
      expect(c.showTransitionForm()).toBe(true);
      expect(c.transitionForm.getRawValue()).toEqual({ fromStageId: '', toStageId: '', name: '', isActive: true });
    });

    it('startEditTransition maps a null from-stage to empty', () => {
      const { c } = create();
      c.startEditTransition(t1);
      expect(c.editingTransitionId()).toBe('tr1');
      expect(c.transitionForm.getRawValue()).toEqual({
        fromStageId: '',
        toStageId: 's2',
        name: 'Advance',
        isActive: true,
      });
    });

    it('submitTransition is blocked when name or target stage is missing', () => {
      const { c } = create();
      c.startCreateTransition();
      c.submitTransition();
      expect(workflowSvc.createTransition).not.toHaveBeenCalled();
      expect(c.transitionForm.controls.name.touched).toBe(true);
      c.transitionForm.patchValue({ name: 'X' });
      c.submitTransition();
      expect(workflowSvc.createTransition).not.toHaveBeenCalled();
    });

    it('creates with a null from-stage for "any stage", appends, toasts, closes', () => {
      const created = { ...t1, id: 'tr3', rules: undefined, effects: undefined };
      workflowSvc.createTransition.mockReturnValue(of(created));
      const { c } = create();
      c.startCreateTransition();
      c.transitionForm.patchValue({ name: 'New', toStageId: 's9' });
      c.submitTransition();
      expect(workflowSvc.createTransition).toHaveBeenCalledWith('p2', {
        fromStageId: null,
        toStageId: 's9',
        name: 'New',
        isActive: true,
      });
      expect(c.transitions().map((t) => t.id)).toEqual(['tr1', 'tr2', 'tr3']);
      expect(c.transitions()[2].rules).toEqual([]);
      expect(toast.success).toHaveBeenCalledWith('Transition created.');
      expect(c.showTransitionForm()).toBe(false);
    });

    it('create error shows server message, else a fallback, and keeps the form open', () => {
      const { c } = create();
      c.startCreateTransition();
      c.transitionForm.patchValue({ name: 'N', toStageId: 's9' });
      workflowSvc.createTransition.mockReturnValueOnce(throwError(() => ({ error: 'Duplicate' })));
      c.submitTransition();
      expect(toast.error).toHaveBeenCalledWith('Duplicate');
      workflowSvc.createTransition.mockReturnValueOnce(throwError(() => ({ status: 500 })));
      c.submitTransition();
      expect(toast.error).toHaveBeenLastCalledWith("Couldn't create transition. Please try again.");
      expect(c.showTransitionForm()).toBe(true);
    });

    it('updates in place and toasts', () => {
      workflowSvc.updateTransition.mockReturnValue(of({ ...t1, name: 'Renamed', rules: undefined }));
      const { c } = create();
      c.startEditTransition(t1);
      c.transitionForm.patchValue({ name: 'Renamed', fromStageId: 's1' });
      c.submitTransition();
      expect(workflowSvc.updateTransition).toHaveBeenCalledWith('tr1', {
        fromStageId: 's1',
        toStageId: 's2',
        name: 'Renamed',
        isActive: true,
      });
      expect(c.transitions()[0].name).toBe('Renamed');
      expect(c.transitions()[0].rules).toEqual([]);
      expect(toast.success).toHaveBeenCalledWith('Transition updated.');
      expect(c.showTransitionForm()).toBe(false);
    });

    it('update error toasts', () => {
      workflowSvc.updateTransition.mockReturnValue(throwError(() => ({ status: 500 })));
      const { c } = create();
      c.startEditTransition(t1);
      c.submitTransition();
      expect(toast.error).toHaveBeenCalledWith("Couldn't update transition. Please try again.");
    });

    it('deleteTransition removes optimistically, collapses, and toasts', async () => {
      workflowSvc.deleteTransition.mockReturnValue(of(undefined));
      const { c } = create();
      c.toggleExpanded(t1);
      await c.deleteTransition(t1);
      expect(c.transitions().map((t) => t.id)).toEqual(['tr2']);
      expect(c.expandedTransitionId()).toBeNull();
      expect(toast.success).toHaveBeenCalledWith('Deleted "Advance".');
    });

    it('deleteTransition rolls back on error', async () => {
      workflowSvc.deleteTransition.mockReturnValue(throwError(() => ({ error: { message: 'Has history' } })));
      const { c } = create();
      await c.deleteTransition(t1);
      expect(c.transitions().map((t) => t.id)).toEqual(['tr1', 'tr2']);
      expect(toast.error).toHaveBeenCalledWith('Has history');
    });

    it('toggleExpanded expands one at a time and collapses on repeat', () => {
      const { c } = create();
      c.toggleExpanded(t1);
      expect(c.expandedTransitionId()).toBe('tr1');
      c.toggleExpanded(t2);
      expect(c.expandedTransitionId()).toBe('tr2');
      c.toggleExpanded(t2);
      expect(c.expandedTransitionId()).toBeNull();
    });
  });

  describe('rule CRUD', () => {
    it('startCreateRule defaults ordinal to the current rule count', () => {
      const { c } = create();
      c.startCreateRule(c.transitions()[0]);
      expect(c.activeRuleTransitionId()).toBe('tr1');
      expect(c.editingRuleId()).toBeNull();
      expect(c.ruleForm.getRawValue()).toMatchObject({
        ruleKind: RuleKindConstants.ActorHasJobRole,
        phase: RulePhaseConstants.Condition,
        ordinal: 1,
        errorMessage: '',
      });
    });

    it('startEditRule loads config values', () => {
      const { c } = create();
      c.startEditRule(t1, {
        ...rule1,
        ruleKind: RuleKindConstants.CustomFieldMatches,
        errorMessage: 'Bad',
        config: { customFieldId: 'f1', operator: FilterOperatorConstants.Equals, value: 'v' },
      });
      expect(c.editingRuleId()).toBe('r1');
      expect(c.ruleForm.getRawValue()).toMatchObject({
        errorMessage: 'Bad',
        customFieldId: 'f1',
        operator: FilterOperatorConstants.Equals,
        value: 'v',
        minCount: 0,
        days: 0,
      });
    });

    it('cancelRuleForm clears the active state', () => {
      const { c } = create();
      c.startEditRule(t1, rule1);
      c.cancelRuleForm();
      expect(c.activeRuleTransitionId()).toBeNull();
      expect(c.editingRuleId()).toBeNull();
    });

    const cfg = (ruleKind: RuleKindConstants, patch: Record<string, unknown>) => {
      workflowSvc.addRule.mockReturnValue(of(rule1));
      const { c } = create();
      c.startCreateRule(t1);
      c.ruleForm.patchValue({ ruleKind, ...patch } as never);
      c.submitRule(t1);
      return workflowSvc.addRule.mock.calls[0][1];
    };

    it.each([
      [RuleKindConstants.ActorHasJobRole, { jobRole: JobRoleConstants.HiringManager, stageId: 's1' }, { jobRole: JobRoleConstants.HiringManager }],
      [RuleKindConstants.ActorHasJobRole, {}, { jobRole: null }],
      [RuleKindConstants.HasPassedStage, { stageId: 's1', jobRole: JobRoleConstants.HiringManager }, { stageId: 's1' }],
      [RuleKindConstants.FieldRequired, { customFieldId: 'f1' }, { customFieldId: 'f1' }],
      [
        RuleKindConstants.CustomFieldMatches,
        { customFieldId: 'f1', operator: FilterOperatorConstants.Equals, value: 'v' },
        { customFieldId: 'f1', operator: FilterOperatorConstants.Equals, value: 'v' },
      ],
      [RuleKindConstants.CustomFieldMatches, {}, { customFieldId: null, operator: null, value: null }],
      [RuleKindConstants.MinScorecards, { minCount: 4, days: 9 }, { minCount: 4 }],
      [RuleKindConstants.DaysInStageAtLeast, { days: 9, minCount: 4 }, { days: 9 }],
      [RuleKindConstants.NotSameActorAs, { value: 'x', minCount: 4 }, {}],
      [RuleKindConstants.AllInterviewsComplete, { days: 3 }, {}],
      [RuleKindConstants.OpeningApproved, { days: 3 }, {}],
      [RuleKindConstants.HasAttachment, { days: 3 }, {}],
    ] as [RuleKindConstants, Record<string, unknown>, object][])(
      'addRule for %s sends only its own config',
      (kind, patch, expected) => {
        const payload = cfg(kind, patch);
        expect(payload.config).toEqual(expected);
        expect(payload.ruleKind).toBe(kind);
      },
    );

    it('sends a blank error message as null when none is set', () => {
      expect(cfg(RuleKindConstants.HasAttachment, {}).errorMessage).toBeNull();
    });

    it('sends a set error message verbatim', () => {
      expect(cfg(RuleKindConstants.HasAttachment, { errorMessage: 'Need CV' }).errorMessage).toBe('Need CV');
    });

    it('addRule appends to the transition, toasts and closes', () => {
      const created = { ...rule1, id: 'r2' };
      workflowSvc.addRule.mockReturnValue(of(created));
      const { c } = create();
      c.startCreateRule(t1);
      c.submitRule(t1);
      expect(workflowSvc.addRule).toHaveBeenCalledWith('tr1', expect.objectContaining({ ordinal: 1 }));
      expect(c.transitions()[0].rules.map((r) => r.id)).toEqual(['r1', 'r2']);
      expect(toast.success).toHaveBeenCalledWith('Rule added.');
      expect(c.activeRuleTransitionId()).toBeNull();
    });

    it('addRule error toasts and keeps the form', () => {
      workflowSvc.addRule.mockReturnValue(throwError(() => ({ status: 500 })));
      const { c } = create();
      c.startCreateRule(t1);
      c.submitRule(t1);
      expect(toast.error).toHaveBeenCalledWith("Couldn't add rule. Please try again.");
      expect(c.activeRuleTransitionId()).toBe('tr1');
    });

    it('updateRule replaces in place', () => {
      const updated = { ...rule1, config: { minCount: 5 } };
      workflowSvc.updateRule.mockReturnValue(of(updated));
      const { c } = create();
      c.startEditRule(t1, rule1);
      c.ruleForm.patchValue({ minCount: 5 });
      c.submitRule(t1);
      expect(workflowSvc.updateRule).toHaveBeenCalledWith('r1', expect.objectContaining({ config: { minCount: 5 } }));
      expect(c.transitions()[0].rules[0]).toEqual(updated);
      expect(toast.success).toHaveBeenCalledWith('Rule updated.');
    });

    it('updateRule error toasts', () => {
      workflowSvc.updateRule.mockReturnValue(throwError(() => ({ error: 'Nope' })));
      const { c } = create();
      c.startEditRule(t1, rule1);
      c.submitRule(t1);
      expect(toast.error).toHaveBeenCalledWith('Nope');
    });

    it('deleteRule removes from state; error toasts', async () => {
      workflowSvc.deleteRule.mockReturnValueOnce(of(undefined));
      const { c } = create();
      await c.deleteRule(t1, rule1);
      expect(c.transitions()[0].rules).toEqual([]);
      expect(toast.success).toHaveBeenCalledWith('Rule deleted.');
      workflowSvc.deleteRule.mockReturnValueOnce(throwError(() => ({ status: 500 })));
      await c.deleteRule(t1, rule1);
      expect(toast.error).toHaveBeenCalledWith("Couldn't delete rule. Please try again.");
    });
  });

  describe('effect CRUD', () => {
    it('startCreateEffect defaults ordinal to the effect count', () => {
      const { c } = create();
      c.startCreateEffect(c.transitions()[0]);
      expect(c.activeEffectTransitionId()).toBe('tr1');
      expect(c.effectForm.getRawValue()).toEqual({
        effectKind: EffectKindConstants.SendEmail,
        ordinal: 1,
        emailTemplateId: '',
        customFieldId: '',
        value: '',
      });
    });

    it('startEditEffect loads config; cancel clears', () => {
      const { c } = create();
      c.startEditEffect(t1, effect1);
      expect(c.editingEffectId()).toBe('e1');
      expect(c.effectForm.getRawValue().emailTemplateId).toBe('t1');
      c.cancelEffectForm();
      expect(c.activeEffectTransitionId()).toBeNull();
      expect(c.editingEffectId()).toBeNull();
    });

    it.each([
      [EffectKindConstants.SendEmail, { emailTemplateId: 't1', value: 'x' }, { emailTemplateId: 't1' }],
      [EffectKindConstants.SendEmail, {}, { emailTemplateId: null }],
      [EffectKindConstants.SetCustomField, { customFieldId: 'f1', value: 'v' }, { customFieldId: 'f1', value: 'v' }],
      [EffectKindConstants.SetCustomField, {}, { customFieldId: null, value: null }],
      [EffectKindConstants.AddNote, { value: 'n', customFieldId: 'f1' }, { value: 'n' }],
      [EffectKindConstants.CreateAssignment, { value: 'n', customFieldId: 'f1' }, {}],
      [EffectKindConstants.CreateSubmittal, { value: 'n', customFieldId: 'f1' }, {}],
    ] as [EffectKindConstants, Record<string, string>, object][])(
      'addEffect for %s sends only its own config',
      (effectKind, patch, expected) => {
        workflowSvc.addEffect.mockReturnValue(of(effect1));
        const { c } = create();
        c.startCreateEffect(t1);
        c.effectForm.patchValue({ effectKind, ...patch });
        c.submitEffect(t1);
        expect(workflowSvc.addEffect).toHaveBeenCalledWith('tr1', { effectKind, ordinal: 1, config: expected });
      },
    );

    it('addEffect appends, toasts, closes; error toasts', () => {
      workflowSvc.addEffect.mockReturnValueOnce(of({ ...effect1, id: 'e2' }));
      const { c } = create();
      c.startCreateEffect(t1);
      c.submitEffect(t1);
      expect(c.transitions()[0].effects.map((e) => e.id)).toEqual(['e1', 'e2']);
      expect(toast.success).toHaveBeenCalledWith('Effect added.');
      expect(c.activeEffectTransitionId()).toBeNull();

      workflowSvc.addEffect.mockReturnValueOnce(throwError(() => ({ status: 500 })));
      c.startCreateEffect(t1);
      c.submitEffect(t1);
      expect(toast.error).toHaveBeenCalledWith("Couldn't add effect. Please try again.");
    });

    it('updateEffect replaces in place; error toasts', () => {
      const updated = { ...effect1, config: { emailTemplateId: 't2' } };
      workflowSvc.updateEffect.mockReturnValueOnce(of(updated));
      const { c } = create();
      c.startEditEffect(t1, effect1);
      c.submitEffect(t1);
      expect(workflowSvc.updateEffect).toHaveBeenCalledWith('e1', expect.objectContaining({ effectKind: 'SendEmail' }));
      expect(c.transitions()[0].effects[0]).toEqual(updated);
      expect(toast.success).toHaveBeenCalledWith('Effect updated.');

      workflowSvc.updateEffect.mockReturnValueOnce(throwError(() => ({ error: 'Nope' })));
      c.startEditEffect(t1, effect1);
      c.submitEffect(t1);
      expect(toast.error).toHaveBeenCalledWith('Nope');
    });

    it('deleteEffect removes from state; error toasts', async () => {
      workflowSvc.deleteEffect.mockReturnValueOnce(of(undefined));
      const { c } = create();
      await c.deleteEffect(t1, effect1);
      expect(c.transitions()[0].effects).toEqual([]);
      expect(toast.success).toHaveBeenCalledWith('Effect deleted.');
      workflowSvc.deleteEffect.mockReturnValueOnce(throwError(() => ({ status: 500 })));
      await c.deleteEffect(t1, effect1);
      expect(toast.error).toHaveBeenCalledWith("Couldn't delete effect. Please try again.");
    });
  });

  describe('template', () => {
    function open(kind: RuleKindConstants) {
      const { fixture, c } = create();
      c.toggleExpanded(t1);
      c.startCreateRule(c.transitions()[0]);
      c.ruleForm.patchValue({ ruleKind: kind });
      fixture.detectChanges();
      return { el: fixture.nativeElement as HTMLElement };
    }

    it('lists transitions and the pipeline selector marks the default', () => {
      const { fixture } = create();
      const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
      expect(text).toContain('Advance');
      expect(text).toContain('Bare');
      expect(text).toContain('Other (default)');
    });

    it('shows the job-role select for ActorHasJobRole', () => {
      const { el } = open(RuleKindConstants.ActorHasJobRole);
      expect(el.querySelector('select[formControlName="jobRole"]')).not.toBeNull();
      expect(el.querySelector('.pipelines-page__no-config-note')).toBeNull();
    });

    it('shows the min-count input for MinScorecards and days for DaysInStageAtLeast', () => {
      let { el } = open(RuleKindConstants.MinScorecards);
      expect(el.querySelector('input[formControlName="minCount"]')).not.toBeNull();
      expect(el.querySelector('input[formControlName="days"]')).toBeNull();
      TestBed.resetTestingModule();
      ({ el } = open(RuleKindConstants.DaysInStageAtLeast));
      expect(el.querySelector('input[formControlName="days"]')).not.toBeNull();
    });

    it('shows a no-configuration note for HasAttachment', () => {
      const { el } = open(RuleKindConstants.HasAttachment);
      expect(el.querySelector('.pipelines-page__no-config-note')?.textContent).toContain(
        'takes no configuration',
      );
      expect(el.querySelector('select[formControlName="jobRole"]')).toBeNull();
    });

    it('shows the load-error state text when transitions fail', () => {
      workflowSvc.listForPipeline.mockReturnValue(throwError(() => ({})));
      const { fixture, c } = create();
      expect(c.loadError()).toBe(true);
      expect((fixture.nativeElement as HTMLElement).querySelector('.pipelines-page__load-error')).not.toBeNull();
    });
  });

  describe('stage limits (Chunk 52c)', () => {
    const input = (el: HTMLElement, label: string) => el.querySelector<HTMLInputElement>(`input[aria-label="${label}"]`)!;
    const type = (f: typeof fixture, label: string, value: string) => {
      const box = input(f.nativeElement, label);
      box.value = value;
      box.dispatchEvent(new Event('input'));
      f.detectChanges();
    };
    const saveButton = (f: typeof fixture, row = 0) =>
      (f.nativeElement as HTMLElement).querySelectorAll('.pipelines-page__limit-row')[row].querySelector('button')!;

    beforeEach(() => {
      const limited = { ...p1, stages: [{ ...stage('s1', 'Screen'), minTickets: 1, maxTickets: 5 }, stage('s2', 'Offer')] };
      pipelineSvc.list.mockReturnValue(of([limited, p2]));
      pipelineSvc.updateStage.mockReturnValue(of({}));
    });

    it('lists every stage of the selected pipeline with its saved limits and a disabled Save', () => {
      const { c, fixture } = create();
      c.onPipelineChange({ target: { value: 'p1' } } as unknown as Event);
      fixture.detectChanges();
      const rows = (fixture.nativeElement as HTMLElement).querySelectorAll('.pipelines-page__limit-row');
      expect(rows).toHaveLength(2);
      expect(input(fixture.nativeElement, 'Minimum cards in Screen').value).toBe('1');
      expect(input(fixture.nativeElement, 'Maximum cards in Screen').value).toBe('5');
      expect(input(fixture.nativeElement, 'Maximum cards in Offer').value).toBe('');
      expect(saveButton(fixture).disabled).toBe(true);
    });

    it('saves edited limits, echoing the change into the page and toasting', () => {
      const { c, fixture } = create();
      c.onPipelineChange({ target: { value: 'p1' } } as unknown as Event);
      fixture.detectChanges();
      type(fixture, 'Maximum cards in Screen', '8');
      expect(saveButton(fixture).disabled).toBe(false);
      saveButton(fixture).click();
      fixture.detectChanges();
      expect(pipelineSvc.updateStage).toHaveBeenCalledTimes(1);
      const [sent, limits] = pipelineSvc.updateStage.mock.calls[0];
      expect(sent.id).toBe('s1');
      expect(limits).toEqual({ minTickets: 1, maxTickets: 8 });
      expect(c.selectedPipeline()!.stages[0].maxTickets).toBe(8);
      expect(c.limitsDirty(c.selectedPipeline()!.stages[0])).toBe(false);
      expect(toast.success).toHaveBeenCalledWith('Limits saved for Screen.');
    });

    it('clears a limit with an empty box (null)', () => {
      const { c, fixture } = create();
      c.onPipelineChange({ target: { value: 'p1' } } as unknown as Event);
      fixture.detectChanges();
      type(fixture, 'Minimum cards in Screen', '');
      type(fixture, 'Maximum cards in Screen', '');
      saveButton(fixture).click();
      expect(pipelineSvc.updateStage.mock.calls[0][1]).toEqual({ minTickets: null, maxTickets: null });
    });

    it('accepts zero and equal min and max', () => {
      const { c, fixture } = create();
      c.onPipelineChange({ target: { value: 'p1' } } as unknown as Event);
      fixture.detectChanges();
      type(fixture, 'Minimum cards in Offer', '0');
      type(fixture, 'Maximum cards in Offer', '0');
      expect(c.limitError(c.selectedPipeline()!.stages[1])).toBeNull();
    });

    it.each([
      ['5', '2', 'The minimum can not be higher than the maximum.'],
      ['-1', '', 'Use whole numbers of 0 or more, or leave a box empty for no limit.'],
      ['', 'abc', 'Use whole numbers of 0 or more, or leave a box empty for no limit.'],
      ['1.5', '', 'Use whole numbers of 0 or more, or leave a box empty for no limit.'],
    ])('rejects min %s / max %s with a message, a disabled Save and no request', (min, max, message) => {
      const { c, fixture } = create();
      c.onPipelineChange({ target: { value: 'p1' } } as unknown as Event);
      fixture.detectChanges();
      type(fixture, 'Minimum cards in Offer', min);
      type(fixture, 'Maximum cards in Offer', max);
      const alert = (fixture.nativeElement as HTMLElement).querySelector('.pipelines-page__limit-error');
      expect(alert?.textContent).toContain(message);
      expect(input(fixture.nativeElement, 'Minimum cards in Offer').getAttribute('aria-invalid')).toBe('true');
      expect(saveButton(fixture, 1).disabled).toBe(true);
      c.saveLimits(c.selectedPipeline()!.stages[1]);
      expect(pipelineSvc.updateStage).not.toHaveBeenCalled();
    });

    it('shows the server message on failure and keeps the draft', () => {
      pipelineSvc.updateStage.mockReturnValue(throwError(() => ({ error: 'Nope.' })));
      const { c, fixture } = create();
      c.onPipelineChange({ target: { value: 'p1' } } as unknown as Event);
      fixture.detectChanges();
      type(fixture, 'Maximum cards in Screen', '9');
      saveButton(fixture).click();
      expect(toast.error).toHaveBeenCalledWith('Nope.');
      expect(c.limitText(c.selectedPipeline()!.stages[0], 'max')).toBe('9');
      expect(c.savingLimits().size).toBe(0);
    });

    it('ignores a second save while one is in flight and drops drafts when the pipeline changes', () => {
      pipelineSvc.updateStage.mockReturnValue(NEVER);
      const { c, fixture } = create();
      c.onPipelineChange({ target: { value: 'p1' } } as unknown as Event);
      fixture.detectChanges();
      type(fixture, 'Maximum cards in Screen', '9');
      const st = c.selectedPipeline()!.stages[0];
      c.saveLimits(st);
      c.saveLimits(st);
      expect(pipelineSvc.updateStage).toHaveBeenCalledTimes(1);
      c.onPipelineChange({ target: { value: 'p2' } } as unknown as Event);
      expect(c.limitDrafts()).toEqual({});
    });
  });

  it('shows skeleton placeholders while loading instead of the empty state', () => {
    pipelineSvc.list.mockReturnValue(NEVER);
    create();
    const el: HTMLElement = fixture.nativeElement;
    expect(el.querySelector('app-skeleton-list')).not.toBeNull();
    expect(el.querySelector('[aria-busy="true"]')).not.toBeNull();
    expect(fixture.nativeElement.textContent).not.toContain('No pipelines found.');
  });
});
