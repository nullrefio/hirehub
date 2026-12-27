import { TestBed } from '@angular/core/testing';
import { NEVER, of, throwError } from 'rxjs';
import { AutomationActionKindConstants } from '../../../api/models/automation-action-kind-constants';
import { AutomationTriggerKindConstants } from '../../../api/models/automation-trigger-kind-constants';
import { FilterFieldConstants } from '../../../api/models/filter-field-constants';
import { FilterNodeTypeConstants } from '../../../api/models/filter-node-type-constants';
import { FilterOperatorConstants } from '../../../api/models/filter-operator-constants';
import { StageKindConstants } from '../../../api/models/stage-kind-constants';
import { ToastService } from '../../../shared/notifications/toast.service';
import { AutomationAction, AutomationRule, FilterNode } from '../../../shared/models/automation';
import { AutomationService } from '../../../shared/services/automation.service';
import { EmailTemplateService } from '../../../shared/services/email-template.service';
import { ChatChannelService } from '../../../shared/services/chat-channel.service';
import { JobService } from '../../../shared/services/job.service';
import { PipelineService } from '../../../shared/services/pipeline.service';
import { CustomFieldService } from '../custom-fields/custom-field.service';
import { AutomationsComponent } from './automations';
import { ConfirmService } from '../../../shared/services/confirm.service';

const compare = (
  field: FilterFieldConstants,
  value: string | null,
  operator = FilterOperatorConstants.Equals,
): FilterNode => ({ nodeType: FilterNodeTypeConstants.Compare, field, operator, value });

describe('AutomationsComponent', () => {
  const confirmSvc = { confirmDelete: vi.fn().mockResolvedValue(true), confirm: vi.fn().mockResolvedValue(true) };
  const action1: AutomationAction = {
    id: 'a1',
    automationRuleId: 'r1',
    actionKind: AutomationActionKindConstants.SendEmail,
    config: { emailTemplateId: 't1' },
    ordinal: 0,
  };
  const rule1: AutomationRule = {
    id: 'r1',
    name: 'Welcome',
    jobId: 'j1',
    triggerKind: AutomationTriggerKindConstants.TicketEnteredStage,
    triggerStageId: 's1',
    triggerDays: null,
    condition: null,
    isActive: true,
    actions: [action1],
  };
  const rule2 = {
    id: 'r2',
    name: 'Stale',
    triggerKind: AutomationTriggerKindConstants.DaysInStageAtLeast,
    triggerDays: 5,
    condition: null,
    isActive: false,
    actions: undefined,
  } as unknown as AutomationRule;

  const page = (items: AutomationRule[], totalPages = 1) => ({
    items,
    totalItems: items.length,
    pageNumber: 1,
    pageSize: 25,
    totalPages,
  });

  const automationSvc = {
    list: vi.fn(),
    create: vi.fn(),
    update: vi.fn(),
    delete: vi.fn(),
    addAction: vi.fn(),
    updateAction: vi.fn(),
    deleteAction: vi.fn(),
    listRuns: vi.fn(),
  };
  const jobSvc = { list: vi.fn() };
  const pipelineSvc = { list: vi.fn() };
  const fieldSvc = { list: vi.fn() };
  const templateSvc = { list: vi.fn() };
  const toast = { success: vi.fn(), error: vi.fn() };

  const pipeline = {
    id: 'p1',
    name: 'Main',
    isDefault: true,
    isActive: true,
    stages: [{ id: 's1', name: 'Screen', kind: StageKindConstants.Active }],
  };

  const chatSvc = { list: vi.fn() };

  let fixture: ReturnType<typeof TestBed.createComponent<AutomationsComponent>>;

  function create() {
    TestBed.configureTestingModule({
      imports: [AutomationsComponent],
      providers: [
        { provide: ConfirmService, useValue: confirmSvc },
        { provide: AutomationService, useValue: automationSvc },
        { provide: JobService, useValue: jobSvc },
        { provide: PipelineService, useValue: pipelineSvc },
        { provide: CustomFieldService, useValue: fieldSvc },
        { provide: EmailTemplateService, useValue: templateSvc },
        { provide: ChatChannelService, useValue: chatSvc },
        { provide: ToastService, useValue: toast },
      ],
    });
    fixture = TestBed.createComponent(AutomationsComponent);
    fixture.detectChanges();
    return { fixture, c: fixture.componentInstance };
  }

  beforeEach(() => {
    Object.values(automationSvc).forEach((m) => m.mockReset());
    chatSvc.list.mockReset().mockReturnValue(of([{ id: 'ch1', name: 'Recruiting', provider: 'Slack' }]));
    automationSvc.list.mockReturnValue(of(page([rule1, rule2])));
    automationSvc.listRuns.mockReturnValue(of({ items: [], totalItems: 0, pageNumber: 1, pageSize: 25, totalPages: 0 }));
    jobSvc.list.mockReset().mockReturnValue(of([{ id: 'j1', title: 'Engineer' }]));
    pipelineSvc.list.mockReset().mockReturnValue(of([pipeline]));
    fieldSvc.list.mockReset().mockReturnValue(of([{ id: 'f1', name: 'Salary' }]));
    templateSvc.list.mockReset().mockReturnValue(of([{ id: 't1', name: 'Hello' }]));
    toast.success.mockReset();
    toast.error.mockReset();
  });

  describe('loading', () => {
    it('loads rules page 1 and lookups, normalizing null actions to []', () => {
      const { c } = create();
      expect(automationSvc.list).toHaveBeenCalledWith(undefined, 1, 10);
      expect(c.rules().map((r) => r.id)).toEqual(['r1', 'r2']);
      expect(c.rules()[1].actions).toEqual([]);
      expect(c.totalItems()).toBe(2);
      expect(c.totalPages()).toBe(1);
      expect(c.loading()).toBe(false);
      expect(c.loadError()).toBe(false);
      expect(c.jobs().length).toBe(1);
      expect(c.pipelines().length).toBe(1);
      expect(c.customFields().length).toBe(1);
      expect(c.emailTemplates().length).toBe(1);
    });

    it('flags loadError and empties the list when the rules load fails', () => {
      automationSvc.list.mockReturnValue(throwError(() => ({ status: 500 })));
      const { c } = create();
      expect(c.loadError()).toBe(true);
      expect(c.rules()).toEqual([]);
      expect(c.loading()).toBe(false);
    });

    it('degrades each lookup to an empty list when it fails', () => {
      jobSvc.list.mockReturnValue(throwError(() => ({})));
      pipelineSvc.list.mockReturnValue(throwError(() => ({})));
      fieldSvc.list.mockReturnValue(throwError(() => ({})));
      templateSvc.list.mockReturnValue(throwError(() => ({})));
      const { c } = create();
      expect(c.jobs()).toEqual([]);
      expect(c.pipelines()).toEqual([]);
      expect(c.customFields()).toEqual([]);
      expect(c.emailTemplates()).toEqual([]);
      expect(c.rules().length).toBe(2);
    });

    it('excludes NotifyReferrer from the selectable action kinds', () => {
      const { c } = create();
      expect(c.actionKinds).not.toContain(AutomationActionKindConstants.NotifyReferrer);
      expect(c.actionKinds).toEqual([
        AutomationActionKindConstants.SendEmail,
        AutomationActionKindConstants.SetCustomField,
        AutomationActionKindConstants.AddNote,
        AutomationActionKindConstants.AddTag,
        AutomationActionKindConstants.MoveStage,
        AutomationActionKindConstants.PostToChat,
        AutomationActionKindConstants.EmailHiringManagerForReview,
      ]);
    });
  });

  describe('pagination', () => {
    it('goToPage reloads and respects bounds', () => {
      automationSvc.list.mockReturnValue(of(page([rule1], 2)));
      const { c } = create();
      automationSvc.list.mockClear();
      c.goToPage(c.page() - 1);
      expect(automationSvc.list).not.toHaveBeenCalled();
      c.goToPage(c.page() + 1);
      expect(c.page()).toBe(2);
      expect(automationSvc.list).toHaveBeenCalledWith(undefined, 2, 10);
      c.goToPage(c.page() + 1);
      expect(c.page()).toBe(2);
      expect(automationSvc.list).toHaveBeenCalledTimes(1);
      c.goToPage(c.page() - 1);
      expect(c.page()).toBe(1);
      expect(automationSvc.list).toHaveBeenCalledTimes(2);
    });
  });

  describe('page size', () => {
    it('rules list: changePageSize reloads from page 1 with the new size', () => {
      automationSvc.list.mockReturnValue(of(page([rule1], 3)));
      const { c } = create();
      c.goToPage(2);
      automationSvc.list.mockClear();
      c.changePageSize(50);
      expect(c.page()).toBe(1);
      expect(automationSvc.list).toHaveBeenCalledWith(undefined, 1, 50);
    });
  });

  describe('display helpers', () => {
    it('jobLabel', () => {
      const { c } = create();
      expect(c.jobLabel(null)).toBe('Tenant-wide (all jobs)');
      expect(c.jobLabel('j1')).toBe('Engineer');
      expect(c.jobLabel('zzz')).toBe('Unknown job');
    });

    it('stageLabel', () => {
      const { c } = create();
      expect(c.stageLabel(null)).toBeNull();
      expect(c.stageLabel('s1')).toBe('Main — Screen');
      expect(c.stageLabel('nope')).toBe('Unknown stage');
    });

    it('customFieldName and emailTemplateName', () => {
      const { c } = create();
      expect(c.customFieldName(undefined)).toBe('(none)');
      expect(c.customFieldName('f1')).toBe('Salary');
      expect(c.customFieldName('x')).toBe('Unknown field');
      expect(c.emailTemplateName(null)).toBe('(none)');
      expect(c.emailTemplateName('t1')).toBe('Hello');
      expect(c.emailTemplateName('x')).toBe('Unknown template');
    });

    it('triggerDescription covers every trigger kind', () => {
      const { c } = create();
      const t = (kind: AutomationTriggerKindConstants, extra: Partial<AutomationRule> = {}) =>
        c.triggerDescription({ ...rule1, triggerKind: kind, ...extra });
      expect(t(AutomationTriggerKindConstants.TicketEnteredStage)).toBe('Ticket enters Main — Screen');
      expect(t(AutomationTriggerKindConstants.TicketEnteredStage, { triggerStageId: null })).toBe(
        'Ticket enters any stage',
      );
      expect(t(AutomationTriggerKindConstants.TicketCreated)).toBe('Ticket created');
      expect(t(AutomationTriggerKindConstants.CandidateCreated)).toBe('Candidate created');
      expect(t(AutomationTriggerKindConstants.TagApplied)).toBe('Tag applied to candidate');
      expect(t(AutomationTriggerKindConstants.DaysInStageAtLeast, { triggerDays: 4 })).toBe(
        'At least 4 days in current stage',
      );
      expect(t(AutomationTriggerKindConstants.DaysInStageAtLeast, { triggerDays: null })).toBe(
        'At least ? days in current stage',
      );
      expect(t(AutomationTriggerKindConstants.AssignmentEndingInDays, { triggerDays: 21 })).toBe('Assignment has 21 days or fewer left');
      expect(t(AutomationTriggerKindConstants.AssignmentEndingInDays, { triggerDays: null })).toBe('Assignment has ? days or fewer left');
    });

    it('conditionSummary', () => {
      const { c } = create();
      const s = (condition: FilterNode | null) => c.conditionSummary({ ...rule1, condition });
      expect(s(null)).toBe('Unconditional');
      expect(s(compare(FilterFieldConstants.JobId, 'j1'))).toBe('1 condition');
      expect(
        s({
          nodeType: FilterNodeTypeConstants.And,
          clauses: [compare(FilterFieldConstants.JobId, 'j1'), compare(FilterFieldConstants.CandidateId, 'c')],
        }),
      ).toBe('2 conditions');
      expect(s({ nodeType: FilterNodeTypeConstants.Or, clauses: [] })).toBe(
        'Complex condition (not editable here)',
      );
    });

    it('actionDescription covers every kind, including the NotifyReferrer stub', () => {
      const { c } = create();
      const d = (actionKind: AutomationActionKindConstants, config: AutomationAction['config']) =>
        c.actionDescription({ ...action1, actionKind, config });
      expect(d(AutomationActionKindConstants.SendEmail, { emailTemplateId: 't1' })).toBe('sends email "Hello"');
      expect(d(AutomationActionKindConstants.SetCustomField, { customFieldId: 'f1', value: '9' })).toBe(
        'sets "Salary" to "9"',
      );
      expect(d(AutomationActionKindConstants.AddNote, { value: 'hi' })).toBe('adds note: "hi"');
      expect(d(AutomationActionKindConstants.AddTag, {})).toBe('adds tag: ""');
      expect(d(AutomationActionKindConstants.MoveStage, { targetStageId: 's1' })).toBe(
        'moves ticket to Main — Screen',
      );
      expect(d(AutomationActionKindConstants.MoveStage, {})).toBe('moves ticket to unknown stage');
      expect(d(AutomationActionKindConstants.EmailHiringManagerForReview, {})).toContain(
        'hiring managers',
      );
      expect(d(AutomationActionKindConstants.PostToChat, { chatChannelId: 'ch1' })).toBe('posts to chat channel "Recruiting"');
      expect(d(AutomationActionKindConstants.PostToChat, {})).toBe('posts to chat channel "no channel"');
      expect(d(AutomationActionKindConstants.PostToChat, { chatChannelId: 'zz' })).toBe('posts to chat channel "unknown channel"');
      expect(d(AutomationActionKindConstants.NotifyReferrer, {})).toBe(
        'notify referrer — not yet implemented (no staff-notification mechanism exists)',
      );
    });
  });

  describe('condition editor', () => {
    it('addConditionRow appends a default JobId/Equals row; remove and change handlers edit by index', () => {
      const { c } = create();
      c.addConditionRow();
      c.addConditionRow();
      expect(c.conditionRows()[0]).toEqual({
        field: FilterFieldConstants.JobId,
        operator: FilterOperatorConstants.Equals,
        value: '',
      });
      c.onConditionFieldChange(1, { target: { value: FilterFieldConstants.CandidateId } } as unknown as Event);
      c.onConditionOperatorChange(1, {
        target: { value: FilterOperatorConstants.NotEquals },
      } as unknown as Event);
      c.onConditionValueChange(1, { target: { value: 'abc' } } as unknown as Event);
      expect(c.conditionRows()[0].field).toBe(FilterFieldConstants.JobId);
      expect(c.conditionRows()[1]).toEqual({
        field: FilterFieldConstants.CandidateId,
        operator: FilterOperatorConstants.NotEquals,
        value: 'abc',
      });
      c.removeConditionRow(0);
      expect(c.conditionRows().length).toBe(1);
      expect(c.conditionRows()[0].value).toBe('abc');
    });

    it('startEditRule parses a lone Compare into one row', () => {
      const { c } = create();
      c.startEditRule({ ...rule1, condition: compare(FilterFieldConstants.JobId, null) });
      expect(c.conditionRows()).toEqual([
        { field: FilterFieldConstants.JobId, operator: FilterOperatorConstants.Equals, value: '' },
      ]);
      expect(c.conditionUnsupported()).toBe(false);
    });

    it('startEditRule parses an And of Compares into one row each', () => {
      const { c } = create();
      c.startEditRule({
        ...rule1,
        condition: {
          nodeType: FilterNodeTypeConstants.And,
          clauses: [compare(FilterFieldConstants.JobId, 'j1'), compare(FilterFieldConstants.CandidateId, 'c1')],
        },
      });
      expect(c.conditionRows().map((r) => r.value)).toEqual(['j1', 'c1']);
      expect(c.conditionUnsupported()).toBe(false);
    });

    it.each([
      ['Or', { nodeType: FilterNodeTypeConstants.Or, clauses: [compare(FilterFieldConstants.JobId, 'x')] }],
      ['Not', { nodeType: FilterNodeTypeConstants.Not, clauses: [] }],
      ['StageHistory', { nodeType: FilterNodeTypeConstants.StageHistory }],
      ['empty And', { nodeType: FilterNodeTypeConstants.And, clauses: [] }],
      [
        'nested And',
        {
          nodeType: FilterNodeTypeConstants.And,
          clauses: [{ nodeType: FilterNodeTypeConstants.And, clauses: [compare(FilterFieldConstants.JobId, 'x')] }],
        },
      ],
      ['Compare without field', { nodeType: FilterNodeTypeConstants.Compare }],
    ] as [string, FilterNode][])('flags a %s condition as unsupported with no rows', (_n, condition) => {
      const { c } = create();
      c.startEditRule({ ...rule1, condition });
      expect(c.conditionUnsupported()).toBe(true);
      expect(c.conditionRows()).toEqual([]);
    });

    it('resends an unsupported condition untouched on save', () => {
      const raw: FilterNode = { nodeType: FilterNodeTypeConstants.Not, clauses: [] };
      automationSvc.update.mockReturnValue(of({ ...rule1, condition: raw }));
      const { c } = create();
      c.startEditRule({ ...rule1, condition: raw });
      c.addConditionRow(); // ignored while unsupported
      c.submitRule();
      expect(automationSvc.update.mock.calls[0][1].condition).toBe(raw);
    });

    it('clearUnsupportedCondition makes the rule unconditional on save', () => {
      automationSvc.update.mockReturnValue(of(rule1));
      const { c } = create();
      c.startEditRule({ ...rule1, condition: { nodeType: FilterNodeTypeConstants.Not } });
      c.clearUnsupportedCondition();
      expect(c.conditionUnsupported()).toBe(false);
      c.submitRule();
      expect(automationSvc.update.mock.calls[0][1].condition).toBeNull();
    });
  });

  describe('distance condition (Chunk 68c)', () => {
    const miles = (value: string, operator = FilterOperatorConstants.LessThanOrEqual) => compare(FilterFieldConstants.WithinMilesOf, value, operator);

    it('offers the new field with a readable label, and only "within" / "farther than" for it', () => {
      const { fixture, c } = create();
      expect(c.filterFields).toContain(FilterFieldConstants.WithinMilesOf);
      expect(c.fieldLabel(FilterFieldConstants.WithinMilesOf)).toBe('Lives within (miles)');
      expect(c.operatorsFor(FilterFieldConstants.WithinMilesOf)).toEqual([FilterOperatorConstants.LessThanOrEqual, FilterOperatorConstants.GreaterThan]);
      expect(c.operatorsFor(FilterFieldConstants.JobId)).toEqual(Object.values(FilterOperatorConstants));
      expect(c.operatorLabel(FilterFieldConstants.WithinMilesOf, FilterOperatorConstants.LessThanOrEqual)).toBe('within');
      expect(c.operatorLabel(FilterFieldConstants.WithinMilesOf, FilterOperatorConstants.GreaterThan)).toBe('farther than');
      expect(c.operatorLabel(FilterFieldConstants.JobId, FilterOperatorConstants.Equals)).toBe('Equals');
      c.startCreateRule();
      c.addConditionRow();
      c.onConditionFieldChange(0, { target: { value: FilterFieldConstants.WithinMilesOf } } as unknown as Event);
      fixture.detectChanges();
      // the Equals operator of the old field is replaced by the first valid one
      expect(c.conditionRows()[0].operator).toBe(FilterOperatorConstants.LessThanOrEqual);
      const row = (fixture.nativeElement as HTMLElement).querySelector('.automations-page__condition-row') as HTMLElement;
      const opLabels = Array.from(row.querySelectorAll('select')[1].options).map((o) => o.textContent?.trim());
      expect(opLabels).toEqual(['within', 'farther than']);
      expect(row.querySelector('input')?.getAttribute('placeholder')).toContain('miles@ZIP');
    });

    it('keeps a valid operator when switching to the distance field', () => {
      const { c } = create();
      c.addConditionRow();
      c.onConditionOperatorChange(0, { target: { value: FilterOperatorConstants.GreaterThan } } as unknown as Event);
      c.onConditionFieldChange(0, { target: { value: FilterFieldConstants.WithinMilesOf } } as unknown as Event);
      expect(c.conditionRows()[0].operator).toBe(FilterOperatorConstants.GreaterThan);
    });

    it('reads the rule out loud in the editor and on the rule list', () => {
      const { fixture, c } = create();
      c.startEditRule({ ...rule1, condition: { nodeType: FilterNodeTypeConstants.And, clauses: [miles('50'), miles('100@97201', FilterOperatorConstants.GreaterThan)] } });
      fixture.detectChanges();
      const el = fixture.nativeElement as HTMLElement;
      expect(Array.from(el.querySelectorAll('[data-testid="condition-row-description"]')).map((e) => e.textContent?.trim())).toEqual([
        "Lives within 50 mi of the job's facility",
        'Lives farther than 100 mi from ZIP 97201',
      ]);
      expect(c.conditionDetails({ ...rule1, condition: miles('25@97201') })).toEqual(['Lives within 25 mi of ZIP 97201']);
      expect(c.conditionDetails({ ...rule1, condition: compare(FilterFieldConstants.JobId, 'j1') })).toEqual([]);
      expect(c.conditionDetails(rule1)).toEqual([]);
    });

    it('shows the rule list wording for a saved distance condition', () => {
      automationSvc.list.mockReturnValue(of(page([{ ...rule1, condition: miles('50') }])));
      const { fixture } = create();
      expect((fixture.nativeElement as HTMLElement).querySelector('[data-testid="rule-condition-detail"]')?.textContent?.trim()).toBe("Lives within 50 mi of the job's facility");
    });

    it('flags a value outside the grammar and refuses to save it', () => {
      const { fixture, c } = create();
      c.startEditRule({ ...rule1, condition: miles('fifty') });
      fixture.detectChanges();
      expect((fixture.nativeElement as HTMLElement).querySelector('[data-testid="condition-row-error"]')?.textContent).toContain('miles@ZIP');
      c.submitRule();
      expect(toast.error).toHaveBeenCalled();
      expect(automationSvc.update).not.toHaveBeenCalled();
      expect(c.savingRule()).toBe(false);
    });

    it('saves a valid value as written', () => {
      automationSvc.update.mockReturnValue(of({ ...rule1, condition: miles('50@97201') }));
      const { c } = create();
      c.startEditRule({ ...rule1, condition: miles('50@97201') });
      c.submitRule();
      expect(automationSvc.update).toHaveBeenCalledWith('r1', expect.objectContaining({ condition: expect.objectContaining({ field: FilterFieldConstants.WithinMilesOf, value: '50@97201' }) }));
    });
  });

  describe('rule CRUD', () => {
    it('startCreateRule resets the form and condition state', () => {
      const { c } = create();
      c.startEditRule(rule1);
      c.startCreateRule();
      expect(c.editingRuleId()).toBeNull();
      expect(c.showRuleForm()).toBe(true);
      expect(c.ruleForm.getRawValue()).toEqual({
        name: '',
        jobId: '',
        triggerKind: AutomationTriggerKindConstants.TicketEnteredStage,
        triggerStageId: '',
        triggerDays: 1,
        isActive: true,
      });
      expect(c.conditionRows()).toEqual([]);
    });

    it('startEditRule maps nullable fields to defaults', () => {
      const { c } = create();
      c.startEditRule(rule2);
      expect(c.editingRuleId()).toBe('r2');
      expect(c.ruleForm.getRawValue()).toMatchObject({
        name: 'Stale',
        jobId: '',
        triggerStageId: '',
        triggerDays: 5,
        isActive: false,
      });
    });

    it('cancelRuleForm closes the form', () => {
      const { c } = create();
      c.startCreateRule();
      c.cancelRuleForm();
      expect(c.showRuleForm()).toBe(false);
    });

    it('submitRule is blocked when name is empty', () => {
      const { c } = create();
      c.startCreateRule();
      c.submitRule();
      expect(automationSvc.create).not.toHaveBeenCalled();
      expect(c.ruleForm.controls.name.touched).toBe(true);
    });

    it('creates: sends null job/stage/days for a stage trigger with no selection, toasts, resets to page 1', () => {
      automationSvc.create.mockReturnValue(of(rule1));
      const { c } = create();
      c.startCreateRule();
      c.ruleForm.patchValue({ name: 'New' });
      automationSvc.list.mockClear();
      c.submitRule();
      expect(automationSvc.create).toHaveBeenCalledWith({
        name: 'New',
        jobId: null,
        triggerKind: AutomationTriggerKindConstants.TicketEnteredStage,
        triggerStageId: null,
        triggerDays: null,
        isActive: true,
        condition: null,
      });
      expect(toast.success).toHaveBeenCalledWith('Rule created.');
      expect(c.showRuleForm()).toBe(false);
      expect(automationSvc.list).toHaveBeenCalledWith(undefined, 1, 10);
    });

    it('sends the stage only for TicketEnteredStage and days only for DaysInStageAtLeast', () => {
      automationSvc.create.mockReturnValue(of(rule1));
      const { c } = create();
      c.startCreateRule();
      c.ruleForm.patchValue({
        name: 'A',
        jobId: 'j1',
        triggerKind: AutomationTriggerKindConstants.TicketEnteredStage,
        triggerStageId: 's1',
        triggerDays: 9,
      });
      c.submitRule();
      expect(automationSvc.create.mock.calls[0][0]).toMatchObject({
        jobId: 'j1',
        triggerStageId: 's1',
        triggerDays: null,
      });

      c.startCreateRule();
      c.ruleForm.patchValue({
        name: 'B',
        triggerKind: AutomationTriggerKindConstants.DaysInStageAtLeast,
        triggerStageId: 's1',
        triggerDays: 9,
      });
      c.submitRule();
      expect(automationSvc.create.mock.calls[1][0]).toMatchObject({
        triggerStageId: null,
        triggerDays: 9,
      });

      c.startCreateRule();
      c.ruleForm.patchValue({ name: 'C', triggerKind: AutomationTriggerKindConstants.TagApplied, triggerStageId: 's1' });
      c.submitRule();
      expect(automationSvc.create.mock.calls[2][0]).toMatchObject({ triggerStageId: null, triggerDays: null });

      // Chunk 54c: an assignment-ending rule sends its days and never a stage.
      c.startCreateRule();
      c.ruleForm.patchValue({ name: 'D', triggerKind: AutomationTriggerKindConstants.AssignmentEndingInDays, triggerStageId: 's1', triggerDays: 21 });
      c.submitRule();
      expect(automationSvc.create.mock.calls[3][0]).toMatchObject({ triggerKind: AutomationTriggerKindConstants.AssignmentEndingInDays, triggerStageId: null, triggerDays: 21 });
    });

    it('builds a condition from rows: blank value becomes null; 2+ rows are wrapped in And', () => {
      automationSvc.create.mockReturnValue(of(rule1));
      const { c } = create();
      c.startCreateRule();
      c.ruleForm.patchValue({ name: 'A' });
      c.addConditionRow();
      c.submitRule();
      expect(automationSvc.create.mock.calls[0][0].condition).toEqual({
        nodeType: FilterNodeTypeConstants.Compare,
        field: FilterFieldConstants.JobId,
        operator: FilterOperatorConstants.Equals,
        value: null,
      });

      c.startCreateRule();
      c.ruleForm.patchValue({ name: 'B' });
      c.addConditionRow();
      c.addConditionRow();
      c.onConditionValueChange(0, { target: { value: 'v' } } as unknown as Event);
      c.submitRule();
      const cond = automationSvc.create.mock.calls[1][0].condition as FilterNode;
      expect(cond.nodeType).toBe(FilterNodeTypeConstants.And);
      expect(cond.clauses?.length).toBe(2);
      expect(cond.clauses?.[0].value).toBe('v');
    });

    it('shows the server message when create fails', () => {
      automationSvc.create.mockReturnValue(throwError(() => ({ error: 'Name taken' })));
      const { c } = create();
      c.startCreateRule();
      c.ruleForm.patchValue({ name: 'A' });
      c.submitRule();
      expect(toast.error).toHaveBeenCalledWith('Name taken');
      expect(c.showRuleForm()).toBe(true);
    });

    it('falls back to a generic create error', () => {
      automationSvc.create.mockReturnValue(throwError(() => ({ status: 500 })));
      const { c } = create();
      c.startCreateRule();
      c.ruleForm.patchValue({ name: 'A' });
      c.submitRule();
      expect(toast.error).toHaveBeenCalledWith("Couldn't create rule. Please try again.");
    });

    it('updates in place, normalizing actions, and toasts', () => {
      automationSvc.update.mockReturnValue(of({ ...rule1, name: 'Renamed', actions: undefined }));
      const { c } = create();
      c.startEditRule(rule1);
      c.ruleForm.patchValue({ name: 'Renamed' });
      c.submitRule();
      expect(automationSvc.update).toHaveBeenCalledWith('r1', expect.objectContaining({ name: 'Renamed' }));
      expect(c.rules()[0].name).toBe('Renamed');
      expect(c.rules()[0].actions).toEqual([]);
      expect(c.rules()[1].id).toBe('r2');
      expect(toast.success).toHaveBeenCalledWith('Rule updated.');
      expect(c.showRuleForm()).toBe(false);
    });

    it('reports update errors and keeps the form open', () => {
      automationSvc.update.mockReturnValue(throwError(() => ({ status: 500 })));
      const { c } = create();
      c.startEditRule(rule1);
      c.submitRule();
      expect(toast.error).toHaveBeenCalledWith("Couldn't update rule. Please try again.");
      expect(c.showRuleForm()).toBe(true);
    });

    it('deleteRule reloads, collapses the expanded rule and toasts', async () => {
      automationSvc.delete.mockReturnValue(of(undefined));
      const { c } = create();
      c.toggleExpanded(rule1);
      automationSvc.list.mockClear();
      await c.deleteRule(rule1);
      expect(automationSvc.delete).toHaveBeenCalledWith('r1');
      expect(c.expandedRuleId()).toBeNull();
      expect(toast.success).toHaveBeenCalledWith('Deleted "Welcome".');
      expect(automationSvc.list).toHaveBeenCalledTimes(1);
    });

    it('deleteRule keeps a different expanded rule open', async () => {
      automationSvc.delete.mockReturnValue(of(undefined));
      const { c } = create();
      c.toggleExpanded(rule2);
      await c.deleteRule(rule1);
      expect(c.expandedRuleId()).toBe('r2');
    });

    it('deleteRule error toasts and does not reload', async () => {
      automationSvc.delete.mockReturnValue(throwError(() => ({ error: { message: 'In use' } })));
      const { c } = create();
      automationSvc.list.mockClear();
      await c.deleteRule(rule1);
      expect(toast.error).toHaveBeenCalledWith('In use');
      expect(automationSvc.list).not.toHaveBeenCalled();
    });
  });

  describe('action CRUD', () => {
    it('startCreateAction defaults ordinal to the current action count', () => {
      const { c } = create();
      c.startCreateAction(c.rules()[0]);
      expect(c.activeActionRuleId()).toBe('r1');
      expect(c.editingActionId()).toBeNull();
      expect(c.actionForm.getRawValue()).toEqual({
        actionKind: AutomationActionKindConstants.SendEmail,
        ordinal: 1,
        emailTemplateId: '',
        customFieldId: '',
        value: '',
        targetStageId: '',
        chatChannelId: '',
      });
    });

    it('startEditAction loads the config and tolerates a missing one', () => {
      const { c } = create();
      c.startEditAction(rule1, {
        ...action1,
        actionKind: AutomationActionKindConstants.MoveStage,
        config: { targetStageId: 's1' },
        ordinal: 3,
      });
      expect(c.editingActionId()).toBe('a1');
      expect(c.actionForm.getRawValue()).toMatchObject({ actionKind: 'MoveStage', ordinal: 3, targetStageId: 's1' });
      c.startEditAction(rule1, { ...action1, config: undefined as never });
      expect(c.actionForm.getRawValue().emailTemplateId).toBe('');
    });

    it('cancelActionForm clears both ids', () => {
      const { c } = create();
      c.startEditAction(rule1, action1);
      c.cancelActionForm();
      expect(c.activeActionRuleId()).toBeNull();
      expect(c.editingActionId()).toBeNull();
    });

    it.each([
      [AutomationActionKindConstants.SendEmail, { emailTemplateId: 't1', value: 'ignored' }, { emailTemplateId: 't1' }],
      [AutomationActionKindConstants.SendEmail, {}, { emailTemplateId: null }],
      [AutomationActionKindConstants.SetCustomField, { customFieldId: 'f1', value: 'v' }, { customFieldId: 'f1', value: 'v' }],
      [AutomationActionKindConstants.SetCustomField, {}, { customFieldId: null, value: null }],
      [AutomationActionKindConstants.AddNote, { value: 'n', customFieldId: 'f1' }, { value: 'n' }],
      [AutomationActionKindConstants.AddTag, { value: 't' }, { value: 't' }],
      [AutomationActionKindConstants.MoveStage, { targetStageId: 's1', value: 'x' }, { targetStageId: 's1' }],
      [AutomationActionKindConstants.MoveStage, {}, { targetStageId: null }],
      [AutomationActionKindConstants.PostToChat, { chatChannelId: 'ch1', value: 'Hi {candidate}', emailTemplateId: 't1' }, { chatChannelId: 'ch1', value: 'Hi {candidate}' }],
      [AutomationActionKindConstants.PostToChat, {}, { chatChannelId: null, value: null }],
      // Documented no-op stub: NotifyReferrer reads no config, so it is sent as an empty config.
      [AutomationActionKindConstants.NotifyReferrer, { value: 'x', emailTemplateId: 't1' }, {}],
    ] as [AutomationActionKindConstants, Record<string, string>, object][])(
      'addAction sends only the config relevant to %s',
      (actionKind, patch, expected) => {
        automationSvc.addAction.mockReturnValue(of(action1));
        const { c } = create();
        c.startCreateAction(rule1);
        c.actionForm.patchValue({ actionKind, ...patch });
        c.submitAction(rule1);
        expect(automationSvc.addAction).toHaveBeenCalledWith('r1', {
          actionKind,
          ordinal: rule1.actions.length,
          config: expected,
        });
      },
    );

    it('addAction appends to the rule, toasts and closes the form', () => {
      const created = { ...action1, id: 'a2', ordinal: 1 };
      automationSvc.addAction.mockReturnValue(of(created));
      const { c } = create();
      c.startCreateAction(c.rules()[0]);
      c.submitAction(c.rules()[0]);
      expect(c.rules()[0].actions.map((a) => a.id)).toEqual(['a1', 'a2']);
      expect(toast.success).toHaveBeenCalledWith('Action added.');
      expect(c.activeActionRuleId()).toBeNull();
    });

    it('addAction error toasts and keeps the form', () => {
      automationSvc.addAction.mockReturnValue(throwError(() => ({ status: 500 })));
      const { c } = create();
      c.startCreateAction(rule1);
      c.submitAction(rule1);
      expect(toast.error).toHaveBeenCalledWith("Couldn't add action. Please try again.");
      expect(c.activeActionRuleId()).toBe('r1');
    });

    it('updateAction replaces in place', () => {
      const updated = { ...action1, config: { emailTemplateId: 't2' } };
      automationSvc.updateAction.mockReturnValue(of(updated));
      const { c } = create();
      c.startEditAction(rule1, action1);
      c.submitAction(rule1);
      expect(automationSvc.updateAction).toHaveBeenCalledWith('a1', expect.objectContaining({ actionKind: 'SendEmail' }));
      expect(c.rules()[0].actions[0]).toEqual(updated);
      expect(toast.success).toHaveBeenCalledWith('Action updated.');
    });

    it('updateAction error toasts', () => {
      automationSvc.updateAction.mockReturnValue(throwError(() => ({ error: 'Nope' })));
      const { c } = create();
      c.startEditAction(rule1, action1);
      c.submitAction(rule1);
      expect(toast.error).toHaveBeenCalledWith('Nope');
    });

    it('deleteAction removes it from state; errors toast', async () => {
      automationSvc.deleteAction.mockReturnValueOnce(of(undefined));
      const { c } = create();
      await c.deleteAction(rule1, action1);
      expect(automationSvc.deleteAction).toHaveBeenCalledWith('a1');
      expect(c.rules()[0].actions).toEqual([]);
      expect(toast.success).toHaveBeenCalledWith('Action deleted.');

      automationSvc.deleteAction.mockReturnValueOnce(throwError(() => ({ status: 500 })));
      await c.deleteAction(rule1, action1);
      expect(toast.error).toHaveBeenCalledWith("Couldn't delete action. Please try again.");
    });
  });

  describe('run history', () => {
    const runs = (totalPages: number) => ({
      items: [{ id: 'run1' }],
      totalItems: 1,
      pageNumber: 1,
      pageSize: 25,
      totalPages,
    });

    it('toggleExpanded expands, loads runs, closes the action form, and collapses on second click', () => {
      automationSvc.listRuns.mockReturnValue(of(runs(1)));
      const { c } = create();
      c.startCreateAction(rule1);
      c.toggleExpanded(rule1);
      expect(c.expandedRuleId()).toBe('r1');
      expect(automationSvc.listRuns).toHaveBeenCalledWith('r1', 1, 10);
      expect(c.runs().length).toBe(1);
      expect(c.runsTotalPages()).toBe(1);
      expect(c.activeActionRuleId()).toBeNull();
      automationSvc.listRuns.mockClear();
      c.toggleExpanded(rule1);
      expect(c.expandedRuleId()).toBeNull();
      expect(automationSvc.listRuns).not.toHaveBeenCalled();
    });

    it('switching to another rule resets runs paging to 1', () => {
      automationSvc.listRuns.mockReturnValue(of(runs(3)));
      const { c } = create();
      c.toggleExpanded(rule1);
      c.goToRunsPage(rule1, c.runsPage() + 1);
      expect(c.runsPage()).toBe(2);
      c.toggleExpanded(rule2);
      expect(c.runsPage()).toBe(1);
      expect(automationSvc.listRuns).toHaveBeenLastCalledWith('r2', 1, 10);
    });

    it('flags runsLoadError when history fails', () => {
      automationSvc.listRuns.mockReturnValue(throwError(() => ({ status: 500 })));
      const { c } = create();
      c.toggleExpanded(rule1);
      expect(c.runsLoadError()).toBe(true);
      expect(c.runs()).toEqual([]);
      expect(c.runsLoading()).toBe(false);
    });

    it('next/prev runs page respect bounds', () => {
      automationSvc.listRuns.mockReturnValue(of(runs(2)));
      const { c } = create();
      c.toggleExpanded(rule1);
      automationSvc.listRuns.mockClear();
      c.goToRunsPage(rule1, c.runsPage() - 1);
      expect(automationSvc.listRuns).not.toHaveBeenCalled();
      c.goToRunsPage(rule1, c.runsPage() + 1);
      expect(automationSvc.listRuns).toHaveBeenLastCalledWith('r1', 2, 10);
      c.goToRunsPage(rule1, c.runsPage() + 1);
      expect(automationSvc.listRuns).toHaveBeenCalledTimes(1);
      c.goToRunsPage(rule1, c.runsPage() - 1);
      expect(automationSvc.listRuns).toHaveBeenLastCalledWith('r1', 1, 10);
    });

    it('run history: changeRunsPageSize reloads that rule from page 1 with the new size', () => {
      automationSvc.listRuns.mockReturnValue(of(runs(3)));
      const { c } = create();
      c.toggleExpanded(rule1);
      c.goToRunsPage(rule1, 2);
      automationSvc.listRuns.mockClear();
      c.changeRunsPageSize(rule1, 100);
      expect(c.runsPage()).toBe(1);
      expect(automationSvc.listRuns).toHaveBeenCalledWith('r1', 1, 100);
    });
  });

  describe('template', () => {
    it('shows the stage field only for TicketEnteredStage and days only for DaysInStageAtLeast', () => {
      const { fixture, c } = create();
      c.startCreateRule();
      fixture.detectChanges();
      const el = fixture.nativeElement as HTMLElement;
      expect(el.querySelector('select[formControlName="triggerStageId"]')).not.toBeNull();
      expect(el.querySelector('input[formControlName="triggerDays"]')).toBeNull();

      c.ruleForm.patchValue({ triggerKind: AutomationTriggerKindConstants.DaysInStageAtLeast });
      fixture.detectChanges();
      expect(el.querySelector('select[formControlName="triggerStageId"]')).toBeNull();
      expect(el.querySelector('input[formControlName="triggerDays"]')).not.toBeNull();

      c.ruleForm.patchValue({ triggerKind: AutomationTriggerKindConstants.TicketCreated });
      fixture.detectChanges();
      expect(el.querySelector('select[formControlName="triggerStageId"]')).toBeNull();
      expect(el.querySelector('input[formControlName="triggerDays"]')).toBeNull();

      // Chunk 54c: the assignment-ending trigger asks for its own days field, labelled for assignments.
      c.ruleForm.patchValue({ triggerKind: AutomationTriggerKindConstants.AssignmentEndingInDays });
      fixture.detectChanges();
      expect(el.querySelector('select[formControlName="triggerStageId"]')).toBeNull();
      expect(el.querySelector('input[formControlName="triggerDays"]')?.getAttribute('aria-label')).toBe('Days left on the assignment');
    });

    it('renders the rule names', () => {
      const { fixture } = create();
      const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
      expect(text).toContain('Welcome');
      expect(text).toContain('Stale');
    });
  });

  it('shows skeleton placeholders while loading instead of the empty state', () => {
    automationSvc.list.mockReturnValue(NEVER);
    create();
    const el: HTMLElement = fixture.nativeElement;
    expect(el.querySelector('app-skeleton-list')).not.toBeNull();
    expect(el.querySelector('[aria-busy="true"]')).not.toBeNull();
  });
});
