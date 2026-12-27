import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { NEVER, Observable, of, throwError } from 'rxjs';
import { InterviewPanelStatusConstants } from '../../../api/models/interview-panel-status-constants';
import { InterviewSlotOfferStatusConstants } from '../../../api/models/interview-slot-offer-status-constants';
import { JobRoleConstants } from '../../../api/models/job-role-constants';
import { OfferStatusConstants } from '../../../api/models/offer-status-constants';
import { StageKindConstants } from '../../../api/models/stage-kind-constants';
import { MessageService } from '../../../api/services/message.service';
import { Permission } from '../../../core/auth/auth.models';
import { AuthService } from '../../../core/auth/auth.service';
import { KanbanCardTicket } from '../../../shared/components/kanban-card/kanban-card';
import { ToastService } from '../../../shared/notifications/toast.service';
import { Candidate } from '../../../shared/models/candidate';
import { CustomField } from '../../../shared/models/custom-field';
import { EmailTemplate } from '../../../shared/models/email-template';
import { InterviewPanel } from '../../../shared/models/interview-panel';
import { InterviewSlotOffer } from '../../../shared/models/interview-slot-offer';
import { JobRoleActor } from '../../../shared/models/job-role-actor';
import { Offer } from '../../../shared/models/offer';
import { Pipeline, PipelineStage, StageMilestone } from '../../../shared/models/pipeline';
import { Ticket, TicketEmail, TicketStageTransition } from '../../../shared/models/ticket';
import { AvailableTransition } from '../../../shared/models/workflow';
import { EmailTemplateService } from '../../../shared/services/email-template.service';
import { JobRoleActorService } from '../../../shared/services/job-role-actor.service';
import { PipelineService } from '../../../shared/services/pipeline.service';
import { TicketLookupService } from '../../../shared/services/ticket-lookup.service';
import { OutcomeReasonService } from '../../../shared/services/outcome-reason.service';
import { AssignmentService } from '../../assignments/assignment.service';
import { SubmittalService } from '../../submittals/submittal.service';
import { CandidateService } from '../../candidates/candidate.service';
import { CareersService } from '../../careers/careers.service';
import { CustomFieldService } from '../../admin/custom-fields/custom-field.service';
import { TicketService } from '../ticket.service';
import { TicketDetailComponent } from './ticket-detail';

const stage = (id: string, kind: StageKindConstants, name = 'Stage ' + id): PipelineStage => ({
  id,
  pipelineId: 'p1',
  name,
  ordinal: 0,
  kind,
  milestone: StageMilestone.Applied,
  isSelectionProcedure: false,
});

const stages = [
  stage('applied', StageKindConstants.Active, 'Applied'),
  { ...stage('submitted', StageKindConstants.Active, 'Submitted to client'), milestone: StageMilestone.ClientSubmitted },
  stage('interview', StageKindConstants.Active, 'Interview'),
  stage('rejected', StageKindConstants.Rejected, 'Rejected'),
  stage('withdrawn', StageKindConstants.Withdrawn, 'Withdrawn'),
];

const nonDefaultStages = [stage('screen', StageKindConstants.Active, 'Screen')];

const defaultPipeline: Pipeline = { id: 'p1', name: 'Default', isDefault: true, isActive: true, stages };
const nonDefaultPipeline: Pipeline = {
  id: 'p2',
  name: 'Engineering',
  isDefault: false,
  isActive: true,
  stages: nonDefaultStages,
};
const pipelines = [defaultPipeline, nonDefaultPipeline];

const baseTicket: KanbanCardTicket = {
  id: 't1',
  title: 'Alice for Engineer',
  candidateId: 'c1',
  jobId: 'j1',
  currentStageId: 'applied',
  currentStageEnteredAt: '2026-09-01T00:00:00Z',
  integrityFlagged: false,
  assignedToUserId: 'u1',
  customFieldValues: { f1: 'hello' },
  candidateName: 'Alice Smith',
  roleTitle: 'Engineer',
};

const fields: CustomField[] = [
  { id: 'f1', name: 'Notes', type: 'Text', isRequired: false, displayOrder: 0 },
  { id: 'f2', name: 'Score', type: 'Numeric', isRequired: false, displayOrder: 1 },
];

const candidate: Candidate = { id: 'c1', firstName: 'Alice', lastName: 'Smith', email: 'alice@x.io' } as Candidate;

const transitions: AvailableTransition[] = [
  { stageId: 'interview', stageName: 'Interview', isAvailable: true, disabledReasons: [] },
  { stageId: 'rejected', stageName: 'Rejected', isAvailable: true, disabledReasons: [] },
  { stageId: 'withdrawn', stageName: 'Withdrawn', isAvailable: true, disabledReasons: [] },
  { stageId: 'offer', stageName: 'Offer', isAvailable: false, disabledReasons: ['Needs a scorecard.'] },
];

describe('TicketDetailComponent', () => {
  const submittalsGet = vi.fn();
  const ts = {
    update: vi.fn<(id: string, p: unknown) => Observable<Ticket>>(),
    moveStage: vi.fn<(id: string, s: string, n?: string, r?: string) => Observable<Ticket>>(),
    getAvailableTransitions: vi.fn<(id: string) => Observable<AvailableTransition[]>>(),
    getCredentialReadiness: vi.fn(),
    distance: vi.fn(),
    history: vi.fn<(id: string) => Observable<TicketStageTransition[]>>(),
    getEmails: vi.fn<(id: string) => Observable<TicketEmail[]>>(),
    sendEmail: vi.fn<(id: string, p: unknown) => Observable<TicketEmail>>(),
    getInterviewPanels: vi.fn(),
    scheduleInterviewPanel: vi.fn(),
    updateInterviewPanel: vi.fn(),
    cancelInterviewPanel: vi.fn(),
    getInterviewSlotOffers: vi.fn(),
    createInterviewSlotOffer: vi.fn(),
    cancelInterviewSlotOffer: vi.fn(),
    getOffers: vi.fn(),
    createOffer: vi.fn(),
    updateOffer: vi.fn(),
    submitOfferForApproval: vi.fn(),
    approveOffer: vi.fn(),
    rejectOffer: vi.fn(),
    extendOffer: vi.fn(),
    rescindOffer: vi.fn(),
    getOfferLetterTemplateOptions: vi.fn(),
  };
  const customFieldList = vi.fn<() => Observable<CustomField[]>>();
  const pipelineList = vi.fn<() => Observable<Pipeline[]>>();
  const templatesList = vi.fn<() => Observable<EmailTemplate[]>>();
  const companyGet = vi.fn<() => Observable<{ name: string } | null>>();
  const candidateGet = vi.fn<(id: string) => Observable<Candidate | null>>();
  const actorsList = vi.fn();
  const toastSuccess = vi.fn<(m: string) => void>();
  const toastError = vi.fn<(m: string) => void>();
  const hasPermission = vi.fn<(p: Permission) => boolean>();
  const messageApi = { apiV1MessagesConversationsGet: vi.fn(), apiV1MessagesConversationsPost: vi.fn() };
  // Mutable per-test map for TicketLookupService.jobPipelineId — defaults baseTicket's job
  // (j1) onto the default pipeline (p1); a test can override before calling create().
  let jobPipelineIdOverride: Record<string, string | undefined> = { j1: 'p1' };
  const jobPipelineId = (jobId: string) => jobPipelineIdOverride[jobId];

  let fixture: ComponentFixture<TicketDetailComponent>;
  let c: TicketDetailComponent;

  function create(ticket: KanbanCardTicket = baseTicket): TicketDetailComponent {
    TestBed.configureTestingModule({
      imports: [TicketDetailComponent],
      providers: [
        provideRouter([]),
        { provide: TicketService, useValue: ts },
        { provide: CustomFieldService, useValue: { list: customFieldList } },
        { provide: PipelineService, useValue: { list: pipelineList } },
        { provide: EmailTemplateService, useValue: { list: templatesList } },
        { provide: CareersService, useValue: { getCompany: companyGet } },
        { provide: CandidateService, useValue: { get: candidateGet } },
        { provide: JobRoleActorService, useValue: { list: actorsList } },
        { provide: MessageService, useValue: messageApi },
        { provide: OutcomeReasonService, useValue: { list: () => of([]) } },
        {
          provide: AssignmentService,
          useValue: { get: vi.fn().mockReturnValue(of({ ticketId: 't1', assignment: null, canRecord: false, suggestion: null })) },
        },
        { provide: SubmittalService, useValue: { get: submittalsGet, duplicates: () => of({ ticketId: 't1', ownershipDays: 90, blockDuplicates: false, isBlocked: false, items: [] }) } },
        { provide: ToastService, useValue: { success: toastSuccess, error: toastError } },
        { provide: AuthService, useValue: { hasPermission, currentUser: () => ({ tenantSlug: 'acme' }) } },
        {
          provide: TicketLookupService,
          useValue: {
            userName: (id: string) => (id === 'u1' ? 'Uma User' : undefined),
            userOptions: () => [{ id: 'u1', name: 'Uma User' }],
            jobPipelineId: (jobId: string) => jobPipelineId(jobId),
          },
        },
      ],
    });
    fixture = TestBed.createComponent(TicketDetailComponent);
    fixture.componentRef.setInput('ticket', ticket);
    return fixture.componentInstance;
  }

  beforeEach(() => {
    customFieldList.mockReset().mockReturnValue(of(fields));
    pipelineList.mockReset().mockReturnValue(of(pipelines));
    jobPipelineIdOverride = { j1: 'p1' };
    templatesList.mockReset().mockReturnValue(of([]));
    companyGet.mockReset().mockReturnValue(of({ name: 'Acme Inc' }));
    candidateGet.mockReset().mockReturnValue(of(candidate));
    actorsList.mockReset().mockReturnValue(of([]));
    messageApi.apiV1MessagesConversationsGet.mockReset().mockReturnValue(of({ items: [] }));
    messageApi.apiV1MessagesConversationsPost.mockReset();
    // Default: a Recruiter-like user (can edit, move and build kits, no offer permissions).
    hasPermission
      .mockReset()
      .mockImplementation((p) =>
        [Permission.EditCandidates, Permission.MoveTicketStage, Permission.ManageJobs].includes(p),
      );
    toastSuccess.mockReset();
    toastError.mockReset();
    ts.update.mockReset().mockReturnValue(of({ ...baseTicket } as Ticket));
    submittalsGet.mockReset().mockReturnValue(of({ ticketId: 't1', canViewRates: false, items: [] }));
    ts.moveStage.mockReset().mockReturnValue(of({ ...baseTicket, currentStageId: 'interview' } as Ticket));
    ts.getAvailableTransitions.mockReset().mockReturnValue(of(transitions));
    ts.getCredentialReadiness.mockReset().mockReturnValue(of({ ticketId: 't1', required: 0, satisfied: 0, checkedOn: '2026-10-03', items: [] }));
    ts.distance.mockReset().mockReturnValue(of({ status: 'NoCandidateZip' }));
    ts.history.mockReset().mockReturnValue(of([]));
    ts.getEmails.mockReset().mockReturnValue(of([]));
    ts.sendEmail.mockReset();
    ts.getInterviewPanels.mockReset().mockReturnValue(of([]));
    ts.scheduleInterviewPanel.mockReset();
    ts.updateInterviewPanel.mockReset();
    ts.cancelInterviewPanel.mockReset();
    ts.getInterviewSlotOffers.mockReset().mockReturnValue(of([]));
    ts.createInterviewSlotOffer.mockReset();
    ts.cancelInterviewSlotOffer.mockReset();
    ts.getOffers.mockReset().mockReturnValue(of([]));
    ts.createOffer.mockReset();
    ts.updateOffer.mockReset();
    ts.submitOfferForApproval.mockReset();
    ts.approveOffer.mockReset();
    ts.rejectOffer.mockReset();
    ts.extendOffer.mockReset();
    ts.rescindOffer.mockReset();
    ts.getOfferLetterTemplateOptions.mockReset().mockReturnValue(of([{ id: 'lt1', name: 'Standard' }]));
  });

  describe('loading', () => {
    it('shows a skeleton per async section while its request is pending, and clears when it settles', () => {
      ts.history.mockReturnValue(NEVER);
      ts.getEmails.mockReturnValue(NEVER);
      ts.getOffers.mockReturnValue(NEVER);
      c = create();
      fixture.detectChanges();
      const el = fixture.nativeElement as HTMLElement;
      const labels = Array.from(el.querySelectorAll('app-skeleton-list[aria-busy="true"]')).map((n) =>
        n.getAttribute('aria-label'),
      );
      expect(labels).toEqual(
        expect.arrayContaining(['Loading stage history', 'Loading sent emails', 'Loading offer']),
      );
      expect(c.historyLoading()).toBe(true);
      expect(c.offersLoading()).toBe(true);
      // Sections whose requests resolved are not skeletons.
      expect(c.transitionsLoading()).toBe(false);
      expect(c.panelsLoading()).toBe(false);
      expect(el.textContent).not.toContain('No offer yet.');
    });

    it('clears every section loading flag when the requests fail', () => {
      ts.history.mockReturnValue(throwError(() => new Error('boom')));
      ts.getOffers.mockReturnValue(throwError(() => new Error('boom')));
      c = create();
      fixture.detectChanges();
      expect(c.historyLoading()).toBe(false);
      expect(c.offersLoading()).toBe(false);
      expect((fixture.nativeElement as HTMLElement).querySelector('[aria-busy="true"]')).toBeNull();
    });

    it('loads every section for the ticket', () => {
      const emails = [{ id: 'e1' }, { id: 'e2' }] as TicketEmail[];
      ts.getEmails.mockReturnValue(of(emails));
      ts.history.mockReturnValue(of([{ id: 'h1' } as TicketStageTransition]));
      c = create();
      fixture.detectChanges();

      expect(c.customFields()).toEqual(fields);
      expect(c.stages()).toEqual(stages);
      expect(c.availableTransitions()).toEqual(transitions);
      expect(c.history().length).toBe(1);
      expect(c.emails()).toEqual(emails);
      expect(c.emailsForDisplay().map((e) => e.id)).toEqual(['e2', 'e1']);
      expect(c.candidateEmail()).toBe('alice@x.io');
      expect(c.form.getRawValue().title).toBe('Alice for Engineer');
      expect(c.form.getRawValue().assignedToUserId).toBe('u1');
      expect(c.form.controls.customFieldValues.getRawValue()).toEqual({ f1: 'hello', f2: '' });
      expect(c.assigneeOptions()).toEqual([{ id: 'u1', name: 'Uma User' }]);
    });

    it('resolves stages from the OPEN TICKET\'s own job pipeline, not the default pipeline '
      + '(regression: this used to always load the default pipeline\'s stages)', () => {
      // baseTicket's job (j1) sits on the non-default pipeline (p2) for this test.
      jobPipelineIdOverride = { j1: 'p2' };
      c = create();
      fixture.detectChanges();

      expect(c.stages()).toEqual(nonDefaultStages);
      expect(c.stages()).not.toEqual(stages);
    });

    it('re-resolves stages when a different ticket (on a different pipeline) opens', () => {
      jobPipelineIdOverride = { j1: 'p1', j2: 'p2' };
      c = create();
      fixture.detectChanges();
      expect(c.stages()).toEqual(stages);

      fixture.componentRef.setInput('ticket', { ...baseTicket, id: 't2', jobId: 'j2' });
      fixture.detectChanges();
      expect(c.stages()).toEqual(nonDefaultStages);
    });

    it('degrades every failing load to an empty state', () => {
      const boom = () => throwError(() => new Error('boom'));
      customFieldList.mockReturnValue(boom());
      pipelineList.mockReturnValue(boom());
      templatesList.mockReturnValue(boom());
      companyGet.mockReturnValue(boom());
      candidateGet.mockReturnValue(boom());
      actorsList.mockReturnValue(boom());
      ts.history.mockReturnValue(boom());
      ts.getAvailableTransitions.mockReturnValue(boom());
      ts.getEmails.mockReturnValue(boom());
      ts.getInterviewPanels.mockReturnValue(boom());
      ts.getInterviewSlotOffers.mockReturnValue(boom());
      ts.getOffers.mockReturnValue(boom());
      c = create();
      fixture.detectChanges();

      expect(c.customFields()).toEqual([]);
      expect(c.stages()).toEqual([]);
      expect(c.emailTemplates()).toEqual([]);
      expect(c.history()).toEqual([]);
      expect(c.availableTransitions()).toEqual([]);
      expect(c.emails()).toEqual([]);
      expect(c.interviewPanels()).toEqual([]);
      expect(c.interviewSlotOffers()).toEqual([]);
      expect(c.jobOffers()).toEqual([]);
      expect(c.eligibleParticipants()).toEqual([]);
      expect(c.candidateEmail()).toBeUndefined();
      expect(fixture.nativeElement.textContent).toContain('No other reachable stages.');
    });

    it('reloads and resets per-ticket state when a different ticket is opened', () => {
      c = create();
      fixture.detectChanges();
      c.adHocSubject.set('draft');
      c.showPanelForm.set(true);
      c.showJobOfferForm.set(true);
      c.pendingStageMove.set({ targetStageId: 'rejected', stageKind: StageKindConstants.Rejected });

      fixture.componentRef.setInput('ticket', { ...baseTicket, id: 't2', title: 'Other', assignedToUserId: null });
      fixture.detectChanges();

      expect(ts.history).toHaveBeenLastCalledWith('t2');
      expect(ts.getOffers).toHaveBeenLastCalledWith('t2');
      expect(c.adHocSubject()).toBe('');
      expect(c.showPanelForm()).toBe(false);
      expect(c.showJobOfferForm()).toBe(false);
      expect(c.pendingStageMove()).toBeNull();
      expect(c.form.getRawValue().assignedToUserId).toBe('');
    });

    it('only fetches offer-letter template options for a caller with ExtendOffer', () => {
      c = create();
      expect(ts.getOfferLetterTemplateOptions).not.toHaveBeenCalled();
      expect(c.offerLetterTemplateOptions()).toEqual([]);
      TestBed.resetTestingModule();

      hasPermission.mockImplementation((p) => p === Permission.ExtendOffer);
      c = create();
      fixture.detectChanges();
      expect(c.offerLetterTemplateOptions()).toEqual([{ id: 'lt1', name: 'Standard' }]);
    });

    it('falls back to an empty option list when the template options fail', () => {
      hasPermission.mockReturnValue(true);
      ts.getOfferLetterTemplateOptions.mockReturnValue(throwError(() => new Error('403')));
      c = create();
      fixture.detectChanges();
      expect(c.offerLetterTemplateOptions()).toEqual([]);
    });
  });

  describe('submitted via an integration client (Chunk 46e)', () => {
    const fromBoard: KanbanCardTicket = {
      ...baseTicket,
      source: 'Board A / Indeed',
      integrationClientId: 'ic1',
      integrationClientName: 'Board A',
      externalSubmission: {
        coverLetter: 'I love ortho.',
        submittedAt: '2026-09-29T13:58:00Z',
        supplementalAnswers: [{ question: 'Compact licence?', answer: 'Yes' }],
      },
    };

    it('shows the client, source, submission time, cover letter and the board\'s own answers, read-only', () => {
      c = create(fromBoard);
      fixture.detectChanges();
      const el = fixture.nativeElement as HTMLElement;

      expect(el.querySelector('[data-testid="submitted-via-title"]')?.textContent).toContain('Submitted via Board A');
      const text = el.querySelector('[data-testid="submitted-via"]')?.textContent ?? '';
      expect(text).toContain('Board A / Indeed');
      expect(text).toContain('I love ortho.');
      expect(text).toContain('Compact licence?');
      expect(text).toContain('Yes');
      expect(text).toContain('Sep 29, 2026');
      // Read-only: it is a description list, not form controls.
      expect(el.querySelector('[data-testid="submitted-via"] input, [data-testid="submitted-via"] textarea')).toBeNull();
    });

    it('omits the section for a card no integration client submitted', () => {
      c = create();
      fixture.detectChanges();
      const el = fixture.nativeElement as HTMLElement;

      expect(el.querySelector('[data-testid="submitted-via"]')).toBeNull();
      expect(el.textContent).not.toContain('Submitted via');
    });

    it('falls back to a generic name, and still shows the section, when only the submission is known', () => {
      c = create({ ...fromBoard, integrationClientName: null, source: null });
      fixture.detectChanges();
      const el = fixture.nativeElement as HTMLElement;

      expect(el.querySelector('[data-testid="submitted-via-title"]')?.textContent).toContain('Submitted via an integration client');
      expect(el.querySelector('[data-testid="submitted-via"]')?.textContent).not.toContain('Source');
    });

    it('shows a career-site source as a plain read-only field', () => {
      c = create({ ...baseTicket, source: 'Career Site' });
      fixture.detectChanges();
      const el = fixture.nativeElement as HTMLElement;

      expect(el.querySelector('[data-testid="submitted-via"]')).toBeNull();
      const sourceInput = Array.from(el.querySelectorAll('input')).find((i) => i.value === 'Career Site');
      expect(sourceInput?.disabled).toBe(true);
    });

    it('does not send the read-only fields when the card is saved', () => {
      c = create(fromBoard);
      fixture.detectChanges();
      c.save();

      expect(ts.update).toHaveBeenCalledTimes(1);
      const payload = ts.update.mock.calls[0][1] as Record<string, unknown>;
      expect(Object.keys(payload).sort()).toEqual(['assignedToUserId', 'customFieldValues', 'title']);
    });
  });

  describe('stageName and inputTypeFor', () => {
    it('names the current stage, or Unmapped', () => {
      c = create();
      fixture.detectChanges();
      expect(c.stageName()).toBe('Applied');
      TestBed.resetTestingModule();
      c = create({ ...baseTicket, currentStageId: 'gone' });
      fixture.detectChanges();
      expect(c.stageName()).toBe('Unmapped');
    });

    it('maps custom field types to input types', () => {
      c = create();
      const of_ = (type: string) => c.inputTypeFor({ ...fields[0], type } as unknown as CustomField);
      expect(of_('Date')).toBe('date');
      expect(of_('DateTime')).toBe('datetime-local');
      expect(of_('Numeric')).toBe('number');
      expect(of_('Text')).toBe('text');
    });
  });

  describe('save', () => {
    it('ignores a second save while the first is in flight (no double update)', () => {
      ts.update.mockReturnValue(NEVER);
      c = create();
      fixture.detectChanges();
      c.save();
      c.save();
      expect(ts.update).toHaveBeenCalledTimes(1);
      expect(c.saving()).toBe(true);
    });

    it('sends title, assignee and custom values (blank as null) and emits saved', () => {
      const updated = { ...baseTicket, title: 'New' } as Ticket;
      ts.update.mockReturnValue(of(updated));
      c = create();
      fixture.detectChanges();
      const emitted: Ticket[] = [];
      c.saved.subscribe((t) => emitted.push(t));
      c.form.patchValue({ title: 'New' });
      c.form.controls.customFieldValues.get('f2')!.setValue(42 as never);

      c.save();

      expect(ts.update).toHaveBeenCalledWith('t1', {
        title: 'New',
        assignedToUserId: 'u1',
        customFieldValues: { f1: 'hello', f2: '42' },
      });
      expect(emitted).toEqual([updated]);
      expect(toastSuccess).toHaveBeenCalledWith('Ticket saved.');
      expect(c.saving()).toBe(false);
    });

    it('clears a blank field and an empty assignee as null', () => {
      c = create();
      fixture.detectChanges();
      c.form.patchValue({ assignedToUserId: '' });
      c.form.controls.customFieldValues.get('f1')!.setValue('' as never);
      c.save();
      expect(ts.update).toHaveBeenCalledWith('t1', {
        title: 'Alice for Engineer',
        assignedToUserId: null,
        customFieldValues: { f1: null, f2: null },
      });
    });

    it('toasts and does not emit when saving fails', () => {
      ts.update.mockReturnValue(throwError(() => new Error('x')));
      c = create();
      const emitted: Ticket[] = [];
      c.saved.subscribe((t) => emitted.push(t));
      c.save();
      expect(toastError).toHaveBeenCalledWith("Couldn't save ticket. Please try again.");
      expect(emitted).toEqual([]);
      expect(c.saving()).toBe(false);
    });

    it('close emits closed', () => {
      c = create();
      let n = 0;
      c.closed.subscribe(() => n++);
      c.close();
      expect(n).toBe(1);
    });

    it('stays open when clicking inside the panel, and closes on X or a click on the overlay', () => {
      c = create();
      fixture.detectChanges();
      let n = 0;
      c.closed.subscribe(() => n++);
      const el = fixture.nativeElement as HTMLElement;
      // Clicks on the header, a section header and a form control all bubble to the overlay.
      el.querySelector<HTMLElement>('.ticket-detail__header h2')!.click();
      el.querySelector<HTMLElement>('.accordion__trigger')!.click();
      el.querySelector<HTMLElement>('.ticket-detail input')!.click();
      expect(n).toBe(0);
      el.querySelector<HTMLElement>('.ticket-detail__close')!.click();
      expect(n).toBe(1);
      el.querySelector<HTMLElement>('.ticket-detail__overlay')!.click();
      expect(n).toBe(2);
    });

    it('keeps the tab and does not reload panel state when the same ticket is refreshed', () => {
      c = create();
      fixture.detectChanges();
      c.selectTab('stage');
      const calls = ts.history.mock.calls.length;
      fixture.componentRef.setInput('ticket', { ...baseTicket, currentStageId: 's2' });
      fixture.detectChanges();
      expect(c.activeTab()).toBe('stage');
      expect(ts.history.mock.calls.length).toBe(calls + 1);
    });
  });

  describe('credentials for this job (Chunk 53a)', () => {
    const checklist = {
      ticketId: 't1',
      required: 2,
      satisfied: 1,
      checkedOn: '2026-10-03',
      jobEndsOn: null,
      items: [
        { typeId: 'a', name: 'BLS', isRequired: true, isReady: true, expiresOn: '2027-01-15', source: 'Job' },
        { typeId: 'b', name: 'TB test', isRequired: true, isReady: false, reason: 'Expired', expiresOn: '2026-09-01', source: 'Client' },
        { typeId: 'c', name: 'ACLS', isRequired: false, isReady: false, reason: 'Missing', source: 'Facility' },
      ],
    };

    it('lists each credential with its state and the n of m summary', () => {
      ts.getCredentialReadiness.mockReturnValue(of(checklist));
      c = create();
      fixture.detectChanges();
      const el: HTMLElement = fixture.nativeElement;
      const section = el.querySelector('[data-testid="credential-checklist"]')!;
      expect(section.textContent).toContain('Credentials for this job');
      expect(section.textContent).toContain('1 of 2 required ready');
      const items = Array.from(section.querySelectorAll('li'));
      expect(items).toHaveLength(3);
      expect(items[0].textContent).toContain('BLS');
      expect(items[0].textContent).toContain('Ready');
      expect(items[1].textContent).toContain('Expired');
      expect(items[2].textContent).toContain('nice to have');
      expect(items[2].textContent).toContain('Missing');
      expect(ts.getCredentialReadiness).toHaveBeenCalledWith('t1');
    });

    it('says where a requirement comes from only when it is not the job\'s own (Chunk 57c)', () => {
      ts.getCredentialReadiness.mockReturnValue(of(checklist));
      c = create();
      fixture.detectChanges();
      const items = Array.from((fixture.nativeElement as HTMLElement).querySelectorAll('[data-testid="credential-checklist"] li'));
      expect(items[0].querySelector('[data-testid="credential-source"]')).toBeNull();
      expect(items[1].querySelector('[data-testid="credential-source"]')!.textContent).toContain('from the client');
      expect(items[2].querySelector('[data-testid="credential-source"]')!.textContent).toContain('from the facility');
    });

    it('renders nothing when the job requires no credentials, or the call fails', () => {
      c = create();
      fixture.detectChanges();
      expect(fixture.nativeElement.querySelector('[data-testid="credential-checklist"]')).toBeNull();

      TestBed.resetTestingModule();
      ts.getCredentialReadiness.mockReturnValue(throwError(() => new Error('boom')));
      c = create();
      fixture.detectChanges();
      expect(fixture.nativeElement.querySelector('[data-testid="credential-checklist"]')).toBeNull();
      expect(c.credentialChecklist()).toBeNull();
    });
  });

  describe('SLA clock (Chunk 60a)', () => {
    const hours = (n: number) => new Date(Date.now() + n * 3_600_000).toISOString();
    const withSignals = (over: Record<string, unknown>): KanbanCardTicket =>
      ({ ...baseTicket, signals: { ticketId: 't1', daysInStage: 1, stageTimeState: 'Within', ...over } }) as unknown as KanbanCardTicket;
    const text = (id: string) => (fixture.nativeElement as HTMLElement).querySelector(`[data-testid="${id}"]`)?.textContent?.replace(/\s+/g, ' ').trim();

    it('shows how long until the ticket is due to leave its stage, in words with an icon', () => {
      c = create(withSignals({ dueAt: hours(5.5) }));
      fixture.detectChanges();
      expect(text('ticket-stage-clock')).toBe('Due in 6h');
      expect((fixture.nativeElement as HTMLElement).querySelector('[data-testid="ticket-stage-clock"] app-icon')).not.toBeNull();
    });

    it('counts up from the due time once it is late', () => {
      c = create(withSignals({ dueAt: hours(-50) }));
      fixture.detectChanges();
      expect(text('ticket-stage-clock')).toBe('Late 2d');
    });

    it('shows the reply clock of a submittal the client has not answered', () => {
      c = create(withSignals({ latestSubmittal: { submittedAt: hours(-60), status: 'Sent', contactName: 'Jo Ortiz', dueAt: hours(-12) } }));
      fixture.detectChanges();
      expect(text('ticket-reply-clock')).toBe('Reply late 12h');
      expect(text('ticket-stage-clock')).toBeUndefined();
    });

    it('shows no clock when the stage has none, or the signals did not load', () => {
      c = create(withSignals({ dueAt: null }));
      fixture.detectChanges();
      expect(text('ticket-stage-clock')).toBeUndefined();

      TestBed.resetTestingModule();
      c = create();
      fixture.detectChanges();
      expect(text('ticket-stage-clock')).toBeUndefined();
      expect(text('ticket-reply-clock')).toBeUndefined();
    });
  });

  describe('move to stage', () => {
    it('moves immediately to an Active stage, emits saved and refetches transitions', () => {
      c = create();
      const emitted: Ticket[] = [];
      c.saved.subscribe((t) => emitted.push(t));
      ts.getAvailableTransitions.mockClear();

      c.moveToStage(transitions[0]);

      expect(ts.moveStage).toHaveBeenCalledWith('t1', 'interview', undefined, undefined);
      expect(emitted.length).toBe(1);
      expect(toastSuccess).toHaveBeenCalledWith('Ticket moved.');
      expect(c.movingToStageId()).toBeNull();
      expect(ts.getAvailableTransitions).toHaveBeenCalledTimes(1);
    });

    it('ignores an unavailable transition and any click while a move is in flight', () => {
      c = create();
      c.moveToStage(transitions[3]);
      expect(ts.moveStage).not.toHaveBeenCalled();

      c.movingToStageId.set('interview');
      c.moveToStage(transitions[0]);
      expect(ts.moveStage).not.toHaveBeenCalled();
    });

    it('holds a move into the Submitted-to-client stage until the dialog says who it goes to (Chunk 58a)', () => {
      c = create();
      fixture.detectChanges();
      c.moveToStage({ stageId: 'submitted', stageName: 'Submitted to client', isAvailable: true, disabledReasons: [] });
      expect(ts.moveStage).not.toHaveBeenCalled();
      expect(c.pendingSubmittalStageId()).toBe('submitted');

      const details = { clientContactId: 'cc1', note: 'Strong ICU background' };
      c.confirmPendingSubmittal(details);

      expect(c.pendingSubmittalStageId()).toBeNull();
      expect(ts.moveStage).toHaveBeenCalledWith('t1', 'submitted', undefined, undefined, details);
    });

    it('cancelling the submit dialog moves nothing, and confirming without a held move is a no-op', () => {
      c = create();
      fixture.detectChanges();
      c.confirmPendingSubmittal({});
      expect(ts.moveStage).not.toHaveBeenCalled();
      c.moveToStage({ stageId: 'submitted', stageName: 'Submitted to client', isAvailable: true, disabledReasons: [] });
      c.cancelPendingSubmittal();
      expect(c.pendingSubmittalStageId()).toBeNull();
      expect(ts.moveStage).not.toHaveBeenCalled();
    });

    it('holds a Rejected/Withdrawn move until the reason prompt is confirmed', () => {
      c = create();
      fixture.detectChanges();
      c.moveToStage(transitions[1]);
      expect(ts.moveStage).not.toHaveBeenCalled();
      expect(c.pendingStageMove()).toEqual({ targetStageId: 'rejected', stageKind: StageKindConstants.Rejected });

      c.confirmPendingStageMove('reason-1');
      expect(c.pendingStageMove()).toBeNull();
      expect(ts.moveStage).toHaveBeenCalledWith('t1', 'rejected', undefined, 'reason-1');
    });

    it('holds a Withdrawn move, and cancelling moves nothing', () => {
      c = create();
      fixture.detectChanges();
      c.moveToStage(transitions[2]);
      expect(c.pendingStageMove()?.stageKind).toBe(StageKindConstants.Withdrawn);
      c.cancelPendingStageMove();
      expect(c.pendingStageMove()).toBeNull();
      expect(ts.moveStage).not.toHaveBeenCalled();
    });

    it('confirmPendingStageMove is a no-op without a pending move', () => {
      c = create();
      c.confirmPendingStageMove('x');
      expect(ts.moveStage).not.toHaveBeenCalled();
    });

    it('surfaces the server message and does not emit when the move fails', () => {
      ts.moveStage.mockReturnValue(throwError(() => ({ error: { message: 'Blocked by rule.' } })));
      c = create();
      const emitted: Ticket[] = [];
      c.saved.subscribe((t) => emitted.push(t));
      c.moveToStage(transitions[0]);
      expect(toastError).toHaveBeenCalledWith('Blocked by rule.');
      expect(emitted).toEqual([]);
      expect(c.movingToStageId()).toBeNull();
    });

    it('falls back to a generic message when the error has no body', () => {
      ts.moveStage.mockReturnValue(throwError(() => new Error('x')));
      c = create();
      c.moveToStage(transitions[0]);
      expect(toastError).toHaveBeenCalledWith("Couldn't move ticket. Please try again.");
    });

    it('renders blocked transitions disabled with their reasons, and the prompt when pending', () => {
      c = create();
      fixture.detectChanges();
      const el = fixture.nativeElement as HTMLElement;
      const buttons = Array.from(el.querySelectorAll<HTMLButtonElement>('.ticket-detail__move-button'));
      expect(buttons.map((b) => b.textContent!.trim())).toEqual(['Interview', 'Rejected', 'Withdrawn', 'Offer']);
      expect(buttons[3].disabled).toBe(true);
      expect(el.querySelector('.ticket-detail__move-reasons')!.textContent).toContain('Needs a scorecard.');

      buttons[1].click();
      fixture.detectChanges();
      expect(el.querySelector('app-outcome-reason-prompt')).not.toBeNull();
    });
  });

  describe('send email preview and sending', () => {
    const tpl: EmailTemplate = {
      id: 'tp1',
      name: 'Intro',
      subject: 'Hi {{candidate.first_name}}',
      body: 'Role {{ job.title }} at {{company.name}} for {{candidate.last_name}} {{unknown.token}}',
    };

    it('substitutes tokens in an ad hoc preview and keeps unknown tokens', () => {
      c = create();
      fixture.detectChanges();
      c.adHocSubject.set('Hello {{candidate.first_name}}');
      c.adHocBody.set('{{job.title}} @ {{company.name}} {{nope}}');
      expect(c.previewSubject()).toBe('Hello Alice');
      expect(c.previewBody()).toBe('Engineer @ Acme Inc {{nope}}');
    });

    it('previews a selected template, or empty for an unknown template id', () => {
      templatesList.mockReturnValue(of([tpl]));
      c = create();
      fixture.detectChanges();
      c.selectedTemplateId.set('tp1');
      expect(c.previewSubject()).toBe('Hi Alice');
      expect(c.previewBody()).toBe('Role Engineer at Acme Inc for Smith {{unknown.token}}');
      c.selectedTemplateId.set('missing');
      expect(c.previewSubject()).toBe('');
      expect(c.previewBody()).toBe('');
    });

    it('canSendEmail requires a candidate email and content', () => {
      c = create();
      fixture.detectChanges();
      expect(c.canSendEmail()).toBe(false);
      c.adHocSubject.set('  ');
      c.adHocBody.set('body');
      expect(c.canSendEmail()).toBe(false);
      c.adHocSubject.set('subj');
      expect(c.canSendEmail()).toBe(true);
      c.selectedTemplateId.set('tp1');
      c.adHocSubject.set('');
      expect(c.canSendEmail()).toBe(true);
    });

    it('cannot send when the candidate has no email or is missing', () => {
      candidateGet.mockReturnValue(of({ ...candidate, email: null }));
      c = create();
      fixture.detectChanges();
      c.selectedTemplateId.set('tp1');
      expect(c.candidateEmail()).toBeNull();
      expect(c.canSendEmail()).toBe(false);
      c.sendEmail();
      expect(ts.sendEmail).not.toHaveBeenCalled();
    });

    it('handles input events for template and ad hoc fields', () => {
      c = create();
      fixture.detectChanges();
      c.onTemplateChange({ target: { value: 'tp9' } } as unknown as Event);
      c.onAdHocSubjectInput({ target: { value: 's' } } as unknown as Event);
      c.onAdHocBodyInput({ target: { value: 'b' } } as unknown as Event);
      expect([c.selectedTemplateId(), c.adHocSubject(), c.adHocBody()]).toEqual(['tp9', 's', 'b']);
    });

    it('sends an ad hoc email, appends it to the log and resets the compose box', () => {
      const sent = { id: 'e9' } as TicketEmail;
      ts.getEmails.mockReturnValue(of([{ id: 'e1' } as TicketEmail]));
      ts.sendEmail.mockReturnValue(of(sent));
      c = create();
      fixture.detectChanges();
      c.adHocSubject.set('S');
      c.adHocBody.set('B');
      c.sendEmail();
      expect(ts.sendEmail).toHaveBeenCalledWith('t1', { subject: 'S', body: 'B' });
      expect(c.emails().map((e) => e.id)).toEqual(['e1', 'e9']);
      expect(c.adHocSubject()).toBe('');
      expect(c.adHocBody()).toBe('');
      expect(c.sendingEmail()).toBe(false);
      expect(toastSuccess).toHaveBeenCalledWith('Email sent.');
    });

    it('sends a template email by id', () => {
      ts.sendEmail.mockReturnValue(of({ id: 'e9' } as TicketEmail));
      c = create();
      fixture.detectChanges();
      c.selectedTemplateId.set('tp1');
      c.sendEmail();
      expect(ts.sendEmail).toHaveBeenCalledWith('t1', { emailTemplateId: 'tp1' });
      expect(c.selectedTemplateId()).toBe('');
    });

    it('keeps the compose box and shows the server message when sending fails', () => {
      ts.sendEmail.mockReturnValue(throwError(() => ({ error: { message: 'Bad token.' } })));
      c = create();
      fixture.detectChanges();
      c.adHocSubject.set('S');
      c.adHocBody.set('B');
      c.sendEmail();
      expect(toastError).toHaveBeenCalledWith('Bad token.');
      expect(c.adHocSubject()).toBe('S');
      expect(c.sendingEmail()).toBe(false);
    });
  });

  describe('interview panels', () => {
    const actors: JobRoleActor[] = [
      { id: 'a1', jobId: 'j1', jobRole: JobRoleConstants.Interviewer, userId: 'u1' },
      { id: 'a2', jobId: 'j1', jobRole: JobRoleConstants.HiringManager, userId: 'u2' },
      { id: 'a3', jobId: 'j1', jobRole: JobRoleConstants.Recruiter, userId: 'u3' },
    ];
    const panel: InterviewPanel = {
      id: 'ip1',
      ticketId: 't1',
      status: InterviewPanelStatusConstants.Scheduled,
      scheduledStart: '2026-10-01T15:00:00.000Z',
      scheduledEnd: '2026-10-01T16:00:00.000Z',
      location: 'Room 1',
      notes: 'Bring laptop',
      participantUserIds: ['u1', 'u2'],
    };

    it('lists only Interviewer/HiringManager job-role actors as eligible participants, named via lookup', () => {
      actorsList.mockReturnValue(of(actors));
      c = create();
      fixture.detectChanges();
      expect(c.eligibleParticipants()).toEqual([
        { id: 'u1', name: 'Uma User' },
        { id: 'u2', name: 'u2' },
      ]);
    });

    it('participantName resolves a known id and falls back to the raw id when unrecognized', () => {
      actorsList.mockReturnValue(of(actors));
      c = create();
      fixture.detectChanges();
      expect(c.participantName('u1')).toBe('Uma User');
      expect(c.participantName('zzz')).toBe('zzz');
    });

    it('participantNamesFor joins every participant name for a panel', () => {
      actorsList.mockReturnValue(of(actors));
      c = create();
      fixture.detectChanges();
      expect(c.participantNamesFor(panel)).toBe('Uma User, u2');
    });

    it('startSchedulePanel resets and opens a blank create-mode form', () => {
      c = create();
      fixture.detectChanges();
      c.panelParticipantIds.set(['u1']);
      c.editingPanelId.set('stale');
      c.startSchedulePanel();
      expect(c.showPanelForm()).toBe(true);
      expect(c.editingPanelId()).toBeNull();
      expect(c.panelParticipantIds()).toEqual([]);
    });

    it('startEditPanel pre-fills the form in reschedule mode from an existing panel', () => {
      c = create();
      fixture.detectChanges();
      c.startEditPanel(panel);
      expect(c.showPanelForm()).toBe(true);
      expect(c.editingPanelId()).toBe('ip1');
      expect(c.panelLocation()).toBe('Room 1');
      expect(c.panelNotes()).toBe('Bring laptop');
      expect(c.panelParticipantIds()).toEqual(['u1', 'u2']);

      const pad = (n: number) => String(n).padStart(2, '0');
      const localInputValue = (iso: string) => {
        const d = new Date(iso);
        return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T${pad(d.getHours())}:${pad(d.getMinutes())}`;
      };
      expect(c.panelStart()).toBe(localInputValue(panel.scheduledStart));
      expect(c.panelEnd()).toBe(localInputValue(panel.scheduledEnd));
    });

    it('cancelSchedulePanelForm hides the form and clears edit mode', () => {
      c = create();
      fixture.detectChanges();
      c.startEditPanel(panel);
      c.cancelSchedulePanelForm();
      expect(c.showPanelForm()).toBe(false);
      expect(c.editingPanelId()).toBeNull();
    });

    it('toggleParticipant adds and removes a participant id', () => {
      c = create();
      expect(c.isParticipantSelected('u1')).toBe(false);
      c.toggleParticipant('u1');
      expect(c.isParticipantSelected('u1')).toBe(true);
      c.toggleParticipant('u1');
      expect(c.isParticipantSelected('u1')).toBe(false);
    });

    it('submitSchedulePanel requires a start, an end after the start, and at least one participant', () => {
      c = create();
      c.submitSchedulePanel();
      expect(toastError).toHaveBeenCalledWith('Start and end time are required.');
      expect(ts.scheduleInterviewPanel).not.toHaveBeenCalled();

      toastError.mockClear();
      c.panelStart.set('2026-10-01T10:00');
      c.panelEnd.set('2026-10-01T09:00');
      c.submitSchedulePanel();
      expect(toastError).toHaveBeenCalledWith('End time must be after start time.');
      expect(ts.scheduleInterviewPanel).not.toHaveBeenCalled();

      toastError.mockClear();
      c.panelEnd.set('2026-10-01T11:00');
      c.submitSchedulePanel();
      expect(toastError).toHaveBeenCalledWith('At least one participant is required.');
      expect(ts.scheduleInterviewPanel).not.toHaveBeenCalled();
    });

    it('creates a panel (POST), appends it and closes the form', () => {
      const created = { ...panel, id: 'ip2' } as InterviewPanel;
      ts.scheduleInterviewPanel.mockReturnValue(of(created));
      c = create();
      fixture.detectChanges();
      c.panelStart.set('2026-10-01T10:00');
      c.panelEnd.set('2026-10-01T11:00');
      c.panelLocation.set('Zoom');
      c.panelNotes.set('n');
      c.panelParticipantIds.set(['u1']);
      c.showPanelForm.set(true);

      c.submitSchedulePanel();

      expect(ts.scheduleInterviewPanel).toHaveBeenCalledWith('t1', {
        scheduledStart: new Date('2026-10-01T10:00').toISOString(),
        scheduledEnd: new Date('2026-10-01T11:00').toISOString(),
        location: 'Zoom',
        notes: 'n',
        participantUserIds: ['u1'],
      });
      expect(c.interviewPanels().map((p) => p.id)).toEqual(['ip2']);
      expect(c.showPanelForm()).toBe(false);
      expect(c.schedulingPanel()).toBe(false);
      expect(toastSuccess).toHaveBeenCalledWith('Interview panel scheduled.');
    });

    it('surfaces the server error and keeps the form open when creating a panel fails', () => {
      ts.scheduleInterviewPanel.mockReturnValue(throwError(() => ({ error: { message: 'No slots.' } })));
      c = create();
      c.panelStart.set('2026-10-01T10:00');
      c.panelEnd.set('2026-10-01T11:00');
      c.panelParticipantIds.set(['u1']);
      c.showPanelForm.set(true);
      c.submitSchedulePanel();
      expect(toastError).toHaveBeenCalledWith('No slots.');
      expect(c.showPanelForm()).toBe(true);
      expect(c.schedulingPanel()).toBe(false);
    });

    it('reschedules (PUT) an existing panel when editing, replacing it in the list and closing edit mode', () => {
      ts.getInterviewPanels.mockReturnValue(of([panel]));
      const updated = { ...panel, location: 'New room' } as InterviewPanel;
      ts.updateInterviewPanel.mockReturnValue(of(updated));
      c = create();
      fixture.detectChanges();
      c.startEditPanel(panel);
      c.panelLocation.set('New room');

      c.submitSchedulePanel();

      expect(ts.updateInterviewPanel).toHaveBeenCalledWith(
        't1',
        'ip1',
        expect.objectContaining({ location: 'New room' }),
      );
      expect(ts.scheduleInterviewPanel).not.toHaveBeenCalled();
      expect(c.interviewPanels()).toEqual([updated]);
      expect(c.showPanelForm()).toBe(false);
      expect(c.editingPanelId()).toBeNull();
      expect(toastSuccess).toHaveBeenCalledWith('Interview panel updated.');
    });

    it('surfaces the server error when rescheduling fails, keeping edit mode open', () => {
      ts.getInterviewPanels.mockReturnValue(of([panel]));
      ts.updateInterviewPanel.mockReturnValue(throwError(() => new Error('x')));
      c = create();
      fixture.detectChanges();
      c.startEditPanel(panel);
      c.submitSchedulePanel();
      expect(toastError).toHaveBeenCalledWith("Couldn't update interview panel. Please try again.");
      expect(c.editingPanelId()).toBe('ip1');
    });

    it('cancels a panel, replacing it with the cancelled result', () => {
      ts.getInterviewPanels.mockReturnValue(of([panel]));
      const cancelled = { ...panel, status: InterviewPanelStatusConstants.Cancelled } as InterviewPanel;
      ts.cancelInterviewPanel.mockReturnValue(of(cancelled));
      c = create();
      fixture.detectChanges();
      c.cancelPanel(panel);
      expect(ts.cancelInterviewPanel).toHaveBeenCalledWith('t1', 'ip1');
      expect(c.interviewPanels()).toEqual([cancelled]);
      expect(c.cancellingPanelId()).toBeNull();
      expect(toastSuccess).toHaveBeenCalledWith('Interview panel cancelled.');
    });

    it('surfaces the server error when cancelling a panel fails', () => {
      ts.getInterviewPanels.mockReturnValue(of([panel]));
      ts.cancelInterviewPanel.mockReturnValue(throwError(() => new Error('x')));
      c = create();
      fixture.detectChanges();
      c.cancelPanel(panel);
      expect(toastError).toHaveBeenCalledWith("Couldn't cancel interview panel. Please try again.");
      expect(c.cancellingPanelId()).toBeNull();
    });

    it('hides Edit/Cancel for a cancelled panel but keeps the Build kit link', () => {
      const cancelled = { ...panel, status: InterviewPanelStatusConstants.Cancelled };
      ts.getInterviewPanels.mockReturnValue(of([cancelled]));
      c = create();
      fixture.detectChanges();
      const row = (fixture.nativeElement as HTMLElement).querySelector('.ticket-detail__panel-row')!;
      expect(row.querySelector('.ticket-detail__panel-kit-link')).not.toBeNull();
      const buttons = Array.from(row.querySelectorAll('button')).map((b) => b.textContent!.trim());
      expect(buttons).not.toContain('Edit');
      expect(buttons).not.toContain('Cancel');
    });
  });

  describe('interview slot offers', () => {
    const slotOffer: InterviewSlotOffer = {
      id: 'iso1',
      ticketId: 't1',
      token: 'tok-abc',
      status: InterviewSlotOfferStatusConstants.Open,
      expiresAt: '2099-12-01T00:00:00.000Z',
      createdByUserId: 'u1',
      participantUserIds: ['u1'],
      options: [{ id: 'o1', start: '2099-11-01T10:00:00.000Z', end: '2099-11-01T11:00:00.000Z', wasSelected: false }],
    };

    it('toggles a participant selection', () => {
      c = create();
      expect(c.isOfferParticipantSelected('u1')).toBe(false);
      c.toggleOfferParticipant('u1');
      expect(c.isOfferParticipantSelected('u1')).toBe(true);
      c.toggleOfferParticipant('u1');
      expect(c.isOfferParticipantSelected('u1')).toBe(false);
    });

    it('adds up to 10 time options and removes down to 1', () => {
      c = create();
      expect(c.offerOptions().length).toBe(1);
      for (let i = 0; i < 12; i++) c.addOfferOption();
      expect(c.offerOptions().length).toBe(10);

      for (let i = 0; i < 12; i++) c.removeOfferOption(0);
      expect(c.offerOptions().length).toBe(1);
    });

    it('updates only the targeted option index on start/end input', () => {
      c = create();
      c.addOfferOption();
      c.onOfferOptionStartInput(1, { target: { value: '2099-01-01T10:00' } } as unknown as Event);
      c.onOfferOptionEndInput(1, { target: { value: '2099-01-01T11:00' } } as unknown as Event);
      expect(c.offerOptions()[0]).toEqual({ start: '', end: '' });
      expect(c.offerOptions()[1]).toEqual({ start: '2099-01-01T10:00', end: '2099-01-01T11:00' });
    });

    it('validates expiry, participants and every time option before creating', () => {
      c = create();
      c.submitCreateOffer();
      expect(toastError).toHaveBeenCalledWith('An expiry time is required.');

      toastError.mockClear();
      c.offerExpiresAt.set('2020-01-01T00:00');
      c.submitCreateOffer();
      expect(toastError).toHaveBeenCalledWith('Expiry time must be in the future.');

      toastError.mockClear();
      c.offerExpiresAt.set('2099-01-01T00:00');
      c.submitCreateOffer();
      expect(toastError).toHaveBeenCalledWith('At least one participant is required.');

      toastError.mockClear();
      c.offerParticipantIds.set(['u1']);
      c.offerOptions.set([{ start: '2099-02-01T10:00', end: '' }]);
      c.submitCreateOffer();
      expect(toastError).toHaveBeenCalledWith('Every time option needs both a start and an end.');

      toastError.mockClear();
      c.offerOptions.set([{ start: '2099-02-01T11:00', end: '2099-02-01T10:00' }]);
      c.submitCreateOffer();
      expect(toastError).toHaveBeenCalledWith("Each time option's end must be after its start.");

      expect(ts.createInterviewSlotOffer).not.toHaveBeenCalled();
    });

    it('creates an offer, prepends it newest-first and closes the form', () => {
      const created = { ...slotOffer, id: 'iso2' } as InterviewSlotOffer;
      ts.createInterviewSlotOffer.mockReturnValue(of(created));
      ts.getInterviewSlotOffers.mockReturnValue(of([slotOffer]));
      c = create();
      fixture.detectChanges();
      c.offerExpiresAt.set('2099-01-01T00:00');
      c.offerParticipantIds.set(['u1']);
      c.offerOptions.set([{ start: '2099-02-01T10:00', end: '2099-02-01T11:00' }]);
      c.showOfferForm.set(true);

      c.submitCreateOffer();

      expect(ts.createInterviewSlotOffer).toHaveBeenCalledWith('t1', {
        expiresAt: new Date('2099-01-01T00:00').toISOString(),
        participantUserIds: ['u1'],
        options: [
          {
            start: new Date('2099-02-01T10:00').toISOString(),
            end: new Date('2099-02-01T11:00').toISOString(),
          },
        ],
      });
      expect(c.interviewSlotOffers().map((o) => o.id)).toEqual(['iso2', 'iso1']);
      expect(c.showOfferForm()).toBe(false);
      expect(c.creatingOffer()).toBe(false);
      expect(toastSuccess).toHaveBeenCalledWith('Interview slot offer created.');
    });

    it('surfaces the server error and keeps the form open when creating an offer fails', () => {
      ts.createInterviewSlotOffer.mockReturnValue(throwError(() => ({ error: { message: 'Too many options.' } })));
      c = create();
      c.offerExpiresAt.set('2099-01-01T00:00');
      c.offerParticipantIds.set(['u1']);
      c.offerOptions.set([{ start: '2099-02-01T10:00', end: '2099-02-01T11:00' }]);
      c.showOfferForm.set(true);
      c.submitCreateOffer();
      expect(toastError).toHaveBeenCalledWith('Too many options.');
      expect(c.showOfferForm()).toBe(true);
      expect(c.creatingOffer()).toBe(false);
    });

    it('cancels an offer, replacing it with the cancelled result', () => {
      ts.getInterviewSlotOffers.mockReturnValue(of([slotOffer]));
      const cancelled = { ...slotOffer, status: InterviewSlotOfferStatusConstants.Cancelled } as InterviewSlotOffer;
      ts.cancelInterviewSlotOffer.mockReturnValue(of(cancelled));
      c = create();
      fixture.detectChanges();
      c.cancelOffer(slotOffer);
      expect(ts.cancelInterviewSlotOffer).toHaveBeenCalledWith('t1', 'iso1');
      expect(c.interviewSlotOffers()).toEqual([cancelled]);
      expect(toastSuccess).toHaveBeenCalledWith('Interview slot offer cancelled.');
    });

    it('surfaces the server error when cancelling an offer fails', () => {
      ts.getInterviewSlotOffers.mockReturnValue(of([slotOffer]));
      ts.cancelInterviewSlotOffer.mockReturnValue(throwError(() => new Error('x')));
      c = create();
      fixture.detectChanges();
      c.cancelOffer(slotOffer);
      expect(toastError).toHaveBeenCalledWith("Couldn't cancel interview slot offer. Please try again.");
      expect(c.cancellingOfferId()).toBeNull();
    });

    it('builds the /scheduling/ link only for an Open offer with a tenant slug, else null', () => {
      c = create();
      expect(c.schedulingLinkFor(slotOffer)).toBe(`${window.location.origin}/scheduling/acme/tok-abc`);
      expect(
        c.schedulingLinkFor({ ...slotOffer, status: InterviewSlotOfferStatusConstants.Fulfilled }),
      ).toBeNull();

      const authService = TestBed.inject(AuthService) as unknown as { currentUser: () => { tenantSlug?: string } };
      authService.currentUser = () => ({ tenantSlug: undefined });
      expect(c.schedulingLinkFor(slotOffer)).toBeNull();
    });

    it('copyLink writes to the clipboard and toasts success, or an error on failure or when unavailable', async () => {
      const flush = () => new Promise<void>((r) => setTimeout(r));
      const writeText = vi.fn().mockResolvedValue(undefined);
      Object.assign(navigator, { clipboard: { writeText } });
      c = create();

      c.copyLink('https://x/y');
      expect(writeText).toHaveBeenCalledWith('https://x/y');
      await flush();
      expect(toastSuccess).toHaveBeenCalledWith('Link copied.');

      writeText.mockRejectedValueOnce(new Error('denied'));
      c.copyLink('https://x/y');
      await flush();
      expect(toastError).toHaveBeenCalledWith('Could not copy link — copy it manually.');

      Object.assign(navigator, { clipboard: undefined });
      toastError.mockClear();
      c.copyLink('https://x/y');
      expect(toastError).toHaveBeenCalledWith('Could not copy link — copy it manually.');
      expect(writeText).toHaveBeenCalledTimes(2);
    });
  });

  describe('job offer', () => {
    const offer = (overrides: Partial<Offer> = {}): Offer => ({
      id: 'of1',
      ticketId: 't1',
      status: OfferStatusConstants.Draft,
      compensationAmount: 120000,
      compensationCurrency: 'USD',
      startDate: '2026-11-01T00:00:00.000Z',
      offerLetterTemplateId: null,
      renderedSubject: null,
      renderedBody: null,
      token: null,
      submittedForApprovalAt: null,
      approvedByUserId: null,
      approvedAt: null,
      rejectedByUserId: null,
      rejectedAt: null,
      rejectionReason: null,
      extendedAt: null,
      signedByName: null,
      signedAt: null,
      offerDeclineReasonId: null,
      declinedAt: null,
      rescindedAt: null,
      rescindedReason: null,
      ...overrides,
    });
    const card = () => (fixture.nativeElement as HTMLElement).querySelector('.ticket-detail__job-offer-card')!;

    it('liveJobOffer is the one Draft/PendingApproval/Approved/Extended offer; primary falls back to the newest when none is live; historical excludes the primary', () => {
      const live = offer({ id: 'live', status: OfferStatusConstants.Draft });
      const old = offer({ id: 'old1', status: OfferStatusConstants.Rejected });
      ts.getOffers.mockReturnValue(of([live, old]));
      c = create();
      fixture.detectChanges();
      expect(c.liveJobOffer()).toEqual(live);
      expect(c.primaryJobOffer()).toEqual(live);
      expect(c.historicalJobOffers()).toEqual([old]);

      TestBed.resetTestingModule();
      const terminal1 = offer({ id: 't1a', status: OfferStatusConstants.Rejected });
      const terminal2 = offer({ id: 't2a', status: OfferStatusConstants.Rescinded });
      ts.getOffers.mockReturnValue(of([terminal1, terminal2]));
      c = create();
      fixture.detectChanges();
      expect(c.liveJobOffer()).toBeNull();
      expect(c.primaryJobOffer()).toEqual(terminal1);
      expect(c.historicalJobOffers()).toEqual([terminal2]);
    });

    it('pre-fills the job-offer form the moment a Draft live offer loads', () => {
      const draft = offer({
        id: 'live',
        compensationAmount: 5000,
        compensationCurrency: 'EUR',
        startDate: '2026-12-25T00:00:00.000Z',
        offerLetterTemplateId: 'lt9',
      });
      ts.getOffers.mockReturnValue(of([draft]));
      c = create();
      fixture.detectChanges();
      expect(c.jobOfferCompensationAmount()).toBe(5000);
      expect(c.jobOfferCompensationCurrency()).toBe('EUR');
      expect(c.jobOfferStartDate()).toBe('2026-12-25');
      expect(c.jobOfferTemplateId()).toBe('lt9');
    });

    it('shows "No offer yet." without ExtendOffer, and a Create-offer affordance with it', () => {
      c = create();
      fixture.detectChanges();
      let el = fixture.nativeElement as HTMLElement;
      expect(el.textContent).toContain('No offer yet.');

      TestBed.resetTestingModule();
      hasPermission.mockImplementation((p) => p === Permission.ExtendOffer);
      c = create();
      fixture.detectChanges();
      el = fixture.nativeElement as HTMLElement;
      expect(el.textContent).not.toContain('No offer yet.');
      expect(el.textContent).toContain('Create offer');
    });

    it('startCreateJobOffer resets and opens the form; cancelJobOfferForm resets and closes it', () => {
      c = create();
      c.jobOfferCompensationAmount.set(99);
      c.startCreateJobOffer();
      expect(c.showJobOfferForm()).toBe(true);
      expect(c.jobOfferCompensationAmount()).toBeNull();
      expect(c.jobOfferCompensationCurrency()).toBe('USD');

      c.jobOfferCompensationAmount.set(5);
      c.cancelJobOfferForm();
      expect(c.showJobOfferForm()).toBe(false);
      expect(c.jobOfferCompensationAmount()).toBeNull();
    });

    it('requires a positive compensation amount, a currency and a start date before creating', () => {
      c = create();
      c.submitCreateJobOffer();
      expect(toastError).toHaveBeenCalledWith('A compensation amount greater than zero is required.');

      toastError.mockClear();
      c.jobOfferCompensationAmount.set(0);
      c.submitCreateJobOffer();
      expect(toastError).toHaveBeenCalledWith('A compensation amount greater than zero is required.');

      toastError.mockClear();
      c.jobOfferCompensationAmount.set(1000);
      c.jobOfferCompensationCurrency.set('  ');
      c.submitCreateJobOffer();
      expect(toastError).toHaveBeenCalledWith('A compensation currency is required.');

      toastError.mockClear();
      c.jobOfferCompensationCurrency.set('USD');
      c.submitCreateJobOffer();
      expect(toastError).toHaveBeenCalledWith('A start date is required.');

      expect(ts.createOffer).not.toHaveBeenCalled();
    });

    it('creates an offer, prepends it and closes the form', () => {
      const created = offer({ id: 'new1' });
      ts.createOffer.mockReturnValue(of(created));
      c = create();
      c.jobOfferCompensationAmount.set(120000);
      c.jobOfferCompensationCurrency.set('USD');
      c.jobOfferStartDate.set('2026-11-01');
      c.jobOfferTemplateId.set('lt1');
      c.showJobOfferForm.set(true);

      c.submitCreateJobOffer();

      expect(ts.createOffer).toHaveBeenCalledWith('t1', {
        compensationAmount: 120000,
        compensationCurrency: 'USD',
        startDate: new Date('2026-11-01').toISOString(),
        offerLetterTemplateId: 'lt1',
      });
      expect(c.jobOffers().map((o) => o.id)).toEqual(['new1']);
      expect(c.showJobOfferForm()).toBe(false);
      expect(c.savingJobOffer()).toBe(false);
      expect(toastSuccess).toHaveBeenCalledWith('Offer created.');
    });

    it('surfaces the server error when creating an offer fails', () => {
      ts.createOffer.mockReturnValue(throwError(() => ({ error: { message: 'Job has no rate card.' } })));
      c = create();
      c.jobOfferCompensationAmount.set(100);
      c.jobOfferCompensationCurrency.set('USD');
      c.jobOfferStartDate.set('2026-11-01');
      c.submitCreateJobOffer();
      expect(toastError).toHaveBeenCalledWith('Job has no rate card.');
      expect(c.savingJobOffer()).toBe(false);
    });

    it('saveJobOfferChanges is a no-op without a live offer, otherwise PUTs the change and updates the list', () => {
      c = create();
      c.jobOfferCompensationAmount.set(100);
      c.jobOfferCompensationCurrency.set('USD');
      c.jobOfferStartDate.set('2026-11-01');
      c.saveJobOfferChanges();
      expect(ts.updateOffer).not.toHaveBeenCalled();

      TestBed.resetTestingModule();
      const draft = offer({ id: 'live' });
      ts.getOffers.mockReturnValue(of([draft]));
      const updated = { ...draft, compensationAmount: 999 };
      ts.updateOffer.mockReturnValue(of(updated));
      c = create();
      fixture.detectChanges();
      c.jobOfferCompensationAmount.set(999);

      c.saveJobOfferChanges();

      expect(ts.updateOffer).toHaveBeenCalledWith('t1', 'live', expect.objectContaining({ compensationAmount: 999 }));
      expect(c.jobOffers()).toEqual([updated]);
      expect(toastSuccess).toHaveBeenCalledWith('Offer saved.');
    });

    it('submits a Draft offer for approval, updating it in place', () => {
      const draft = offer({ id: 'live' });
      ts.getOffers.mockReturnValue(of([draft]));
      const submitted = { ...draft, status: OfferStatusConstants.PendingApproval };
      ts.submitOfferForApproval.mockReturnValue(of(submitted));
      c = create();
      fixture.detectChanges();
      c.submitJobOfferForApproval(draft);
      expect(ts.submitOfferForApproval).toHaveBeenCalledWith('t1', 'live');
      expect(c.jobOffers()).toEqual([submitted]);
      expect(c.submittingJobOfferId()).toBeNull();
      expect(toastSuccess).toHaveBeenCalledWith('Offer submitted for approval.');
    });

    it('shows Approve/Reject only for a caller with ApproveOffer', () => {
      const pending = offer({ id: 'p1', status: OfferStatusConstants.PendingApproval });
      ts.getOffers.mockReturnValue(of([pending]));
      c = create();
      fixture.detectChanges();
      expect(card().textContent).not.toContain('Approve');
      expect(card().textContent).not.toContain('Reject');

      TestBed.resetTestingModule();
      hasPermission.mockImplementation((p) => p === Permission.ApproveOffer);
      ts.getOffers.mockReturnValue(of([pending]));
      c = create();
      fixture.detectChanges();
      expect(card().textContent).toContain('Approve');
      expect(card().textContent).toContain('Reject');
    });

    it('approves a PendingApproval offer, updating it in place', () => {
      const pending = offer({ id: 'p1', status: OfferStatusConstants.PendingApproval });
      ts.getOffers.mockReturnValue(of([pending]));
      const approved = { ...pending, status: OfferStatusConstants.Approved };
      ts.approveOffer.mockReturnValue(of(approved));
      c = create();
      fixture.detectChanges();
      c.approveJobOffer(pending);
      expect(ts.approveOffer).toHaveBeenCalledWith('t1', 'p1');
      expect(c.jobOffers()).toEqual([approved]);
      expect(c.approvingJobOfferId()).toBeNull();
      expect(toastSuccess).toHaveBeenCalledWith('Offer approved.');
    });

    it('surfaces the separation-of-duties error verbatim when approving fails', () => {
      const pending = offer({ id: 'p1', status: OfferStatusConstants.PendingApproval });
      ts.approveOffer.mockReturnValue(
        throwError(() => ({ error: { message: 'You submitted a scorecard on this ticket.' } })),
      );
      c = create();
      c.approveJobOffer(pending);
      expect(toastError).toHaveBeenCalledWith('You submitted a scorecard on this ticket.');
      expect(c.approvingJobOfferId()).toBeNull();
    });

    it('rejects a PendingApproval offer only with a non-blank reason, via the inline prompt', () => {
      const pending = offer({ id: 'p1', status: OfferStatusConstants.PendingApproval });
      ts.getOffers.mockReturnValue(of([pending]));
      const rejected = { ...pending, status: OfferStatusConstants.Rejected, rejectionReason: 'Comp too low' };
      ts.rejectOffer.mockReturnValue(of(rejected));
      c = create();
      fixture.detectChanges();

      c.startRejectJobOffer(pending);
      expect(c.rejectingJobOfferId()).toBe('p1');

      c.confirmRejectJobOffer(pending);
      expect(toastError).toHaveBeenCalledWith('A rejection reason is required.');
      expect(ts.rejectOffer).not.toHaveBeenCalled();

      c.rejectReasonInput.set('Comp too low');
      c.confirmRejectJobOffer(pending);
      expect(ts.rejectOffer).toHaveBeenCalledWith('t1', 'p1', 'Comp too low');
      expect(c.jobOffers()).toEqual([rejected]);
      expect(c.rejectingJobOfferId()).toBeNull();
      expect(c.rejectReasonInput()).toBe('');
      expect(toastSuccess).toHaveBeenCalledWith('Offer rejected.');
    });

    it('cancelRejectJobOffer closes the prompt without rejecting', () => {
      const pending = offer({ id: 'p1', status: OfferStatusConstants.PendingApproval });
      c = create();
      c.startRejectJobOffer(pending);
      c.rejectReasonInput.set('x');
      c.cancelRejectJobOffer();
      expect(c.rejectingJobOfferId()).toBeNull();
      expect(c.rejectReasonInput()).toBe('');
      expect(ts.rejectOffer).not.toHaveBeenCalled();
    });

    it('canExtendJobOffer requires a letter template and no extend already in flight', () => {
      c = create();
      const withTemplate = offer({ offerLetterTemplateId: 'lt1' });
      const withoutTemplate = offer({ offerLetterTemplateId: null });
      expect(c.canExtendJobOffer(withTemplate)).toBe(true);
      expect(c.canExtendJobOffer(withoutTemplate)).toBe(false);
      c.extendingJobOfferId.set(withTemplate.id);
      expect(c.canExtendJobOffer(withTemplate)).toBe(false);
    });

    it('shows Extend only for a caller with ExtendOffer, and notes when no template is set', () => {
      const approved = offer({ id: 'a1', status: OfferStatusConstants.Approved, offerLetterTemplateId: null });
      ts.getOffers.mockReturnValue(of([approved]));
      c = create();
      fixture.detectChanges();
      expect(card().textContent).not.toContain('Extend');

      TestBed.resetTestingModule();
      hasPermission.mockImplementation((p) => p === Permission.ExtendOffer);
      ts.getOffers.mockReturnValue(of([approved]));
      c = create();
      fixture.detectChanges();
      expect(card().textContent).toContain('Extend');
      expect(card().textContent).toContain('no letter template set');
    });

    it('extends an Approved offer, updating it in place', () => {
      const approved = offer({ id: 'a1', status: OfferStatusConstants.Approved, offerLetterTemplateId: 'lt1' });
      ts.getOffers.mockReturnValue(of([approved]));
      const extended = { ...approved, status: OfferStatusConstants.Extended, token: 'tok1' };
      ts.extendOffer.mockReturnValue(of(extended));
      c = create();
      fixture.detectChanges();
      c.extendJobOffer(approved);
      expect(ts.extendOffer).toHaveBeenCalledWith('t1', 'a1');
      expect(c.jobOffers()).toEqual([extended]);
      expect(c.extendingJobOfferId()).toBeNull();
      expect(toastSuccess).toHaveBeenCalledWith('Offer extended.');
    });

    it('surfaces the server error when extending fails', () => {
      const approved = offer({ id: 'a1', status: OfferStatusConstants.Approved, offerLetterTemplateId: 'lt1' });
      ts.extendOffer.mockReturnValue(throwError(() => new Error('x')));
      c = create();
      c.extendJobOffer(approved);
      expect(toastError).toHaveBeenCalledWith("Couldn't extend offer. Please try again.");
      expect(c.extendingJobOfferId()).toBeNull();
    });

    it('offerLinkFor builds the /offers/ link (not /scheduling/) only once a token and tenant slug exist', () => {
      c = create();
      expect(c.offerLinkFor(offer({ token: null }))).toBeNull();
      const withToken = offer({ token: 'tok-xyz' });
      expect(c.offerLinkFor(withToken)).toBe(`${window.location.origin}/offers/acme/tok-xyz`);

      const authService = TestBed.inject(AuthService) as unknown as { currentUser: () => { tenantSlug?: string } };
      authService.currentUser = () => ({ tenantSlug: undefined });
      expect(c.offerLinkFor(withToken)).toBeNull();
    });

    it('shows Rescind only for a caller with ExtendOffer, and requires a non-blank reason', () => {
      const extended = offer({ id: 'e1', status: OfferStatusConstants.Extended, token: 'tok1' });
      ts.getOffers.mockReturnValue(of([extended]));
      c = create();
      fixture.detectChanges();
      expect(card().textContent).not.toContain('Rescind');

      TestBed.resetTestingModule();
      hasPermission.mockImplementation((p) => p === Permission.ExtendOffer);
      ts.getOffers.mockReturnValue(of([extended]));
      const rescinded = { ...extended, status: OfferStatusConstants.Rescinded, rescindedReason: 'Role cancelled' };
      ts.rescindOffer.mockReturnValue(of(rescinded));
      c = create();
      fixture.detectChanges();
      expect(card().textContent).toContain('Rescind');

      c.startRescindJobOffer(extended);
      c.confirmRescindJobOffer(extended);
      expect(toastError).toHaveBeenCalledWith('A rescind reason is required.');
      expect(ts.rescindOffer).not.toHaveBeenCalled();

      c.rescindReasonInput.set('Role cancelled');
      c.confirmRescindJobOffer(extended);
      expect(ts.rescindOffer).toHaveBeenCalledWith('t1', 'e1', 'Role cancelled');
      expect(c.jobOffers()).toEqual([rescinded]);
      expect(c.rescindingJobOfferId()).toBeNull();
      expect(toastSuccess).toHaveBeenCalledWith('Offer rescinded.');
    });

    it('cancelRescindJobOffer closes the prompt without rescinding', () => {
      const extended = offer({ id: 'e1', status: OfferStatusConstants.Extended });
      c = create();
      c.startRescindJobOffer(extended);
      c.rescindReasonInput.set('x');
      c.cancelRescindJobOffer();
      expect(c.rescindingJobOfferId()).toBeNull();
      expect(c.rescindReasonInput()).toBe('');
      expect(ts.rescindOffer).not.toHaveBeenCalled();
    });

    it('compensationDisplay formats the amount with its currency, or "Hidden" when masked', () => {
      c = create();
      expect(c.compensationDisplay(offer({ compensationAmount: 120000, compensationCurrency: 'USD' }))).toBe(
        `USD ${(120000).toLocaleString()}`,
      );
      expect(c.compensationDisplay(offer({ compensationAmount: null, compensationCurrency: null }))).toBe('Hidden');
      expect(c.compensationDisplay(offer({ compensationAmount: null, compensationCurrency: 'USD' }))).toBe('Hidden');
    });
  });

  describe('collapsible sections', () => {
    const el = () => fixture.nativeElement as HTMLElement;
    const tabButton = (id: string) => el().querySelector<HTMLButtonElement>('#ticket-tab-' + id)!;
    const panelEl = (id: string) => el().querySelector<HTMLElement>('#ticket-panel-' + id)!;
    const visiblePanels = () =>
      Array.from(el().querySelectorAll<HTMLElement>('[role="region"]'))
        .filter((n) => !n.hidden)
        .map((n) => n.id);

    it('renders one collapsible header per section, defaulting to Details open with only its panel visible', () => {
      c = create();
      fixture.detectChanges();
      const tabs = Array.from(el().querySelectorAll('.accordion__trigger'));
      expect(tabs.map((t) => t.textContent?.replace(/\s+/g, ' ').trim())).toEqual([
        'Details',
        'Stage',
        'Emails',
        'Interviews',
        'Offer',
      ]);
      expect(el().querySelector('[role="tablist"]')).toBeNull();
      expect(el().querySelectorAll('.accordion__trigger app-icon').length).toBe(tabs.length * 2);
      expect(c.activeTab()).toBe('details');
      expect(tabButton('details').getAttribute('aria-expanded')).toBe('true');
      expect(tabButton('stage').getAttribute('aria-expanded')).toBe('false');
      expect(tabButton('details').getAttribute('aria-controls')).toBe('ticket-panel-details');
      expect(panelEl('details').getAttribute('aria-labelledby')).toBe('ticket-tab-details');
      expect(visiblePanels()).toEqual(['ticket-panel-details']);
    });

    it('clicking a header opens that section and collapses the others, keeping panels in the DOM', () => {
      c = create();
      fixture.detectChanges();
      tabButton('emails').click();
      fixture.detectChanges();
      expect(c.activeTab()).toBe('emails');
      expect(visiblePanels()).toEqual(['ticket-panel-emails']);
      expect(tabButton('emails').getAttribute('aria-expanded')).toBe('true');
      expect(tabButton('details').getAttribute('aria-expanded')).toBe('false');
      expect(el().querySelectorAll('[role="region"]').length).toBe(5);
      tabButton('offer').click();
      fixture.detectChanges();
      expect(visiblePanels()).toEqual(['ticket-panel-offer']);
    });

    it('keeps unsaved form edits when switching tabs away and back', () => {
      c = create();
      fixture.detectChanges();
      c.form.patchValue({ title: 'Edited' });
      tabButton('stage').click();
      fixture.detectChanges();
      tabButton('details').click();
      fixture.detectChanges();
      expect(c.form.value.title).toBe('Edited');
    });

    it('clicking the open header collapses it, leaving every panel hidden, and it can be reopened', () => {
      c = create();
      fixture.detectChanges();
      tabButton('details').click();
      fixture.detectChanges();
      expect(c.activeTab()).toBeNull();
      expect(visiblePanels()).toEqual([]);
      expect(tabButton('details').getAttribute('aria-expanded')).toBe('false');
      expect(el().querySelectorAll('[role="region"]').length).toBe(5);
      tabButton('details').click();
      fixture.detectChanges();
      expect(visiblePanels()).toEqual(['ticket-panel-details']);
    });

    it('supports Up/Down/Home/End focus movement between headers with wrap-around', () => {
      c = create();
      fixture.detectChanges();
      const press = (from: string, key: string) => {
        tabButton(from).dispatchEvent(new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true }));
        fixture.detectChanges();
        return document.activeElement?.id;
      };
      document.body.appendChild(el());
      expect(press('details', 'ArrowDown')).toBe('ticket-tab-stage');
      expect(press('details', 'End')).toBe('ticket-tab-offer');
      expect(press('offer', 'ArrowDown')).toBe('ticket-tab-details');
      expect(press('details', 'ArrowUp')).toBe('ticket-tab-offer');
      expect(press('offer', 'Home')).toBe('ticket-tab-details');
      // Moving focus never changes which section is open.
      expect(c.activeTab()).toBe('details');
    });

    it('resets to the first section when a different ticket opens', () => {
      c = create();
      fixture.detectChanges();
      tabButton('offer').click();
      fixture.detectChanges();
      expect(c.activeTab()).toBe('offer');
      fixture.componentRef.setInput('ticket', { ...baseTicket, id: 't2', title: 'Bob for Engineer' });
      fixture.detectChanges();
      expect(c.activeTab()).toBe('details');
      expect(visiblePanels()).toEqual(['ticket-panel-details']);
    });

    it('offers a Messages section only with ViewCandidates, and fetches the conversation only once it is opened', () => {
      c = create();
      fixture.detectChanges();
      expect(tabButton('messages')).toBeNull();

      TestBed.resetTestingModule();
      hasPermission.mockImplementation((p) => [Permission.ViewCandidates, Permission.EditCandidates].includes(p));
      c = create();
      fixture.detectChanges();
      const labels = Array.from(el().querySelectorAll('.accordion__trigger')).map((t) => t.textContent?.replace(/\s+/g, ' ').trim());
      expect(labels).toEqual(['Details', 'Stage', 'Emails', 'Messages', 'Interviews', 'Offer']);
      expect(el().querySelector('app-ticket-messages')).toBeNull();
      expect(messageApi.apiV1MessagesConversationsGet).not.toHaveBeenCalled();

      tabButton('messages').click();
      fixture.detectChanges();
      expect(visiblePanels()).toEqual(['ticket-panel-messages']);
      expect(el().querySelector('app-ticket-messages')).not.toBeNull();
      expect(messageApi.apiV1MessagesConversationsGet).toHaveBeenCalledWith({ ticketId: 't1', includeArchived: true });
    });

    it('shows count badges for list sections and hides zero counts', () => {
      c = create();
      fixture.detectChanges();
      expect(el().querySelectorAll('.accordion__count').length).toBe(0);

      ts.history.mockReturnValue(of([{ id: 'h1' }, { id: 'h2' }] as TicketStageTransition[]));
      ts.getEmails.mockReturnValue(of([{ id: 'e1', subject: 'Hi', sentAt: '2026-09-01T00:00:00Z' } as TicketEmail]));
      fixture.componentRef.setInput('ticket', { ...baseTicket, id: 't3' });
      fixture.detectChanges();
      const badge = (id: string) => tabButton(id).querySelector('.accordion__count')?.textContent?.trim();
      expect(badge('stage')).toBe('2');
      expect(badge('emails')).toBe('1');
      expect(badge('details')).toBeUndefined();
      expect(badge('interviews')).toBeUndefined();
      expect(badge('offer')).toBeUndefined();
    });
  });

  describe('deep-link scroll', () => {
    const rows = [{ id: 'h1' } as TicketStageTransition];

    it('scrolls the history heading into view when scrollToHistory is set', () => {
      const spy = vi.fn();
      Element.prototype.scrollIntoView = spy;
      ts.history.mockReturnValue(of(rows));
      c = create();
      fixture.componentRef.setInput('scrollToHistory', true);
      fixture.detectChanges();
      expect(spy).toHaveBeenCalledWith({ block: 'nearest' });
      expect(c.activeTab()).toBe('stage');
    });

    it('does not scroll by default', () => {
      const spy = vi.fn();
      Element.prototype.scrollIntoView = spy;
      ts.history.mockReturnValue(of(rows));
      c = create();
      fixture.detectChanges();
      expect(spy).not.toHaveBeenCalled();
    });
  });

  describe('scheduling request from the Calendar (Chunk 61)', () => {
    it('opens the Interviews section with the booking form open and the day filled in (09:00 to 10:00)', () => {
      c = create();
      fixture.componentRef.setInput('scheduleRequest', { mode: 'panel', date: '2026-10-20' });
      fixture.detectChanges();

      expect(c.activeTab()).toBe('interviews');
      expect(c.showPanelForm()).toBe(true);
      expect(c.showOfferForm()).toBe(false);
      expect(c.panelStart()).toBe('2026-10-20T09:00');
      expect(c.panelEnd()).toBe('2026-10-20T10:00');
      expect(c.editingPanelId()).toBeNull();
    });

    it('opens the self-scheduling offer builder with the day as its first option', () => {
      c = create();
      fixture.componentRef.setInput('scheduleRequest', { mode: 'offer', date: '2026-10-21' });
      fixture.detectChanges();

      expect(c.activeTab()).toBe('interviews');
      expect(c.showOfferForm()).toBe(true);
      expect(c.showPanelForm()).toBe(false);
      expect(c.offerOptions()).toEqual([{ start: '2026-10-21T09:00', end: '2026-10-21T10:00' }]);
    });

    it('only opens the section, no form, for someone who cannot schedule', () => {
      hasPermission.mockImplementation((p) => p === Permission.ViewKanbanBoard);
      c = create();
      fixture.componentRef.setInput('scheduleRequest', { mode: 'panel', date: '2026-10-20' });
      fixture.detectChanges();

      expect(c.activeTab()).toBe('interviews');
      expect(c.showPanelForm()).toBe(false);
      expect(c.showOfferForm()).toBe(false);
    });

    it('does nothing special without a request', () => {
      c = create();
      fixture.detectChanges();

      expect(c.activeTab()).toBe('details');
      expect(c.showPanelForm()).toBe(false);
      expect(c.showOfferForm()).toBe(false);
    });

    it('does not reopen the form when the same ticket is refreshed after a save', () => {
      c = create();
      fixture.componentRef.setInput('scheduleRequest', { mode: 'panel', date: '2026-10-20' });
      fixture.detectChanges();
      c.cancelSchedulePanelForm();
      fixture.componentRef.setInput('ticket', { ...baseTicket, title: 'Renamed' });
      fixture.detectChanges();

      expect(c.showPanelForm()).toBe(false);
    });
  });

  describe('permission gating', () => {
    const buttonLabels = () =>
      Array.from((fixture.nativeElement as HTMLElement).querySelectorAll('button')).map((b) =>
        (b.textContent ?? '').trim(),
      );
    const managerPermissions = [Permission.ViewCandidates, Permission.ViewKanbanBoard, Permission.MoveTicketStage];

    it('without EditCandidates: Details are read-only, Save and the email composer are not rendered', () => {
      hasPermission.mockImplementation((p) => managerPermissions.includes(p));
      c = create();
      fixture.detectChanges();
      const el = fixture.nativeElement as HTMLElement;

      expect(buttonLabels()).not.toContain('Save changes');
      expect(c.form.disabled).toBe(true);
      expect(c.form.controls.customFieldValues.disabled).toBe(true);
      expect((el.querySelector('input[formControlName="title"]') as HTMLInputElement).disabled).toBe(true);
      expect(el.querySelector('.ticket-detail__email-compose')).toBeNull();
      expect(buttonLabels()).not.toContain('Send email');
      expect(el.textContent).toContain('You can read emails but not send them with your role.');
      expect(buttonLabels()).not.toContain('Schedule panel');
      expect(buttonLabels()).not.toContain('Send self-scheduling offer');
    });

    it('without EditCandidates: save() and sendEmail() never call the API', () => {
      hasPermission.mockImplementation((p) => managerPermissions.includes(p));
      c = create();
      fixture.detectChanges();
      c.adHocSubject.set('Subject');
      c.adHocBody.set('Body');

      c.save();
      c.sendEmail();

      expect(ts.update).not.toHaveBeenCalled();
      expect(ts.sendEmail).not.toHaveBeenCalled();
    });

    it('with EditCandidates: Save and the email composer are rendered and call the API', () => {
      ts.sendEmail.mockReturnValue(of({ id: 'e1' } as TicketEmail));
      c = create();
      fixture.detectChanges();
      const el = fixture.nativeElement as HTMLElement;

      expect(buttonLabels()).toContain('Save changes');
      expect(c.form.enabled).toBe(true);
      expect(el.querySelector('.ticket-detail__email-compose')).not.toBeNull();
      expect(buttonLabels()).toContain('Send email');
      expect(el.textContent).not.toContain('You can read emails but not send them');

      c.save();
      c.adHocSubject.set('Subject');
      c.adHocBody.set('Body');
      c.sendEmail();
      expect(ts.update).toHaveBeenCalledTimes(1);
      expect(ts.sendEmail).toHaveBeenCalledTimes(1);
    });

    it('without MoveTicketStage: no move buttons and moveToStage() never calls the API', () => {
      hasPermission.mockImplementation((p) => p === Permission.ViewCandidates);
      c = create();
      fixture.detectChanges();

      expect((fixture.nativeElement as HTMLElement).querySelector('.ticket-detail__move-button')).toBeNull();
      c.moveToStage(transitions[0]);
      expect(ts.moveStage).not.toHaveBeenCalled();
    });
  });

  describe('distance line (Chunk 68a)', () => {
    const line = () => (fixture.nativeElement as HTMLElement).querySelector('[data-testid="ticket-distance"]')?.textContent?.trim();

    function open(model: unknown, perms: Permission[] = [Permission.ViewCandidates]) {
      hasPermission.mockImplementation((p) => perms.includes(p));
      ts.distance.mockReturnValue(model instanceof Error ? throwError(() => model) : of(model));
      create();
      fixture.detectChanges();
    }

    it('says how far the candidate lives from the facility', () => {
      open({ status: 'Known', miles: 34, homeCity: 'Gresham', homeState: 'OR', facilityName: "St. Mary's" });
      expect(ts.distance).toHaveBeenCalledWith('t1');
      expect(line()).toBe("Lives in Gresham, OR · about 34 mi from St. Mary's");
    });

    it('says same ZIP for zero miles', () => {
      open({ status: 'Known', miles: 0, homeCity: 'Gresham', homeState: 'OR', facilityName: "St. Mary's" });
      expect(line()).toBe("Lives in Gresham, OR · same ZIP as St. Mary's");
    });

    it.each([
      ['NoCandidateZip', 'No home ZIP on file'],
      ['CandidateZipUnknown', 'Home ZIP not found: distance unknown'],
      ['NoFacility', 'Job has no facility'],
      ['FacilityZipUnknown', "No map point for the ZIP of St. Mary's: distance unknown"],
    ])('words the %s status', (status, text) => {
      open({ status, facilityName: "St. Mary's" });
      expect(line()).toBe(text);
    });

    it('hides the line when the request fails', () => {
      open(new Error('boom'));
      expect(line()).toBeUndefined();
    });

    it('does not ask without ViewCandidates', () => {
      open({ status: 'NoFacility' }, [Permission.EditCandidates]);
      expect(ts.distance).not.toHaveBeenCalled();
      expect(line()).toBeUndefined();
    });

    describe('Local chip (Chunk 68c)', () => {
      const chip = (id: string) => (fixture.nativeElement as HTMLElement).querySelector(`[data-testid="${id}"]`) as HTMLElement | null;

      it('shows the exact wording in the header and above the offer when the candidate is local', () => {
        open({ status: 'Known', miles: 34, isLocal: true, localRadiusMiles: 50, homeCity: 'Gresham', homeState: 'OR', facilityName: "St. Mary's" });
        expect(chip('ticket-local-chip')?.textContent?.trim()).toBe("Local (34 mi): check your agency's stipend policy");
        expect(chip('offer-local-chip')?.textContent?.trim()).toBe("Local (34 mi): check your agency's stipend policy");
        expect(chip('ticket-local-chip')?.getAttribute('title')).toContain('local radius of 50 miles');
        expect(line()).toBe("Lives in Gresham, OR · about 34 mi from St. Mary's");
      });

      it('says same ZIP for zero miles', () => {
        open({ status: 'Known', miles: 0, isLocal: true, localRadiusMiles: 50, facilityName: "St. Mary's" });
        expect(chip('ticket-local-chip')?.textContent?.trim()).toBe("Local (same ZIP): check your agency's stipend policy");
      });

      it.each([[false], [null], [undefined]])('has no chip when isLocal is %s (the distance line stays)', (isLocal) => {
        open({ status: 'Known', miles: 53, isLocal, localRadiusMiles: 50, facilityName: "St. Mary's" });
        expect(chip('ticket-local-chip')).toBeNull();
        expect(chip('offer-local-chip')).toBeNull();
        expect(line()).toContain('about 53 mi');
      });

      it('has no chip without ViewCandidates', () => {
        open({ status: 'Known', miles: 3, isLocal: true }, [Permission.EditCandidates]);
        expect(chip('ticket-local-chip')).toBeNull();
      });

      it('never uses tax wording', () => {
        open({ status: 'Known', miles: 34, isLocal: true, localRadiusMiles: 50, facilityName: "St. Mary's" });
        const text = `${chip('ticket-local-chip')?.textContent} ${chip('ticket-local-chip')?.getAttribute('title')}`;
        expect(text).not.toMatch(/\b(tax|irs|per diem rules?|tax home)\b/i);
      });
    });
  });
});
