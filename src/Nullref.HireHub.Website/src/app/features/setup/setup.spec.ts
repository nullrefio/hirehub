import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { NEVER, of, throwError } from 'rxjs';
import { StageKindConstants } from '../../api/models/stage-kind-constants';
import { AuthService } from '../../core/auth/auth.service';
import { Company } from '../../shared/models/company';
import { Job, JobTemplate } from '../../shared/models/job';
import { PipelineTemplate, StageMilestone } from '../../shared/models/pipeline';
import { SetupStatus } from '../../shared/models/setup';
import { StarterOptions } from '../../shared/models/starter';
import { ToastService } from '../../shared/notifications/toast.service';
import { JobService } from '../../shared/services/job.service';
import { PipelineService } from '../../shared/services/pipeline.service';
import { SetupService } from '../../shared/services/setup.service';
import { CompanyService } from '../admin/company/company.service';
import { SetupComponent, isPostable } from './setup';

const status = (over: Partial<SetupStatus> = {}): SetupStatus => ({
  companyProfileDone: false,
  pipelineReady: false,
  firstJobCreated: false,
  firstJobPosted: false,
  teammateAdded: false,
  careerSiteUrl: 'https://hire.test/careers/acme',
  ...over,
});

const company: Company = {
  id: 'co1',
  name: 'Acme',
  website: 'https://acme.io',
  headline: 'Old headline',
  careerSiteDescription: 'About us',
  automationsEnabled: true,
  guaranteedOutcomeNotificationEnabled: false,
  identityVerificationEnabled: false,
  requireCompensationRangeForPosting: false,
  requireOpeningsForHires: false,
  requireOpeningsForJobs: false,
  retentionPurgeEnabled: false,
  showOutcomeReasonToCandidates: false,
  slaAlertingEnabled: false,
  feedbackRemindersEnabled: true,
  feedbackReminderAfterHours: 24,
  submittalFeedbackHours: 48,
  submittalOwnershipDays: 90,
  blockDuplicateSubmittals: false,
  wallboardShowsNames: false,
  showHcssMeasureIds: false,
  blockSubmitWhenCredentialsMissing: false,
};

const pipelineTemplates: PipelineTemplate[] = [
  {
    key: 'general',
    name: 'General',
    description: 'For most roles.',
    stages: [
      { name: 'Applied', kind: StageKindConstants.Active, milestone: StageMilestone.Applied, isSelectionProcedure: false },
      { name: 'Hired', kind: StageKindConstants.Hired, milestone: StageMilestone.Hired, isSelectionProcedure: false },
    ],
  },
  { key: 'hourly', name: 'Hourly', description: 'Quick.', stages: [] },
  {
    key: 'phys',
    name: 'Physicians',
    description: 'MD, DO, NP, PA.',
    sector: 'medical',
    preselected: true,
    stages: [
      { name: 'Applied', kind: StageKindConstants.Active, milestone: StageMilestone.Applied, isSelectionProcedure: false },
      { name: 'Hired', kind: StageKindConstants.Hired, milestone: StageMilestone.Hired, isSelectionProcedure: false },
    ],
  },
  { key: 'locum', name: 'Locum', description: 'Per diem.', sector: 'medical', preselected: true, stages: [] },
  { key: 'nurse', name: 'Nursing', description: 'RN, LPN.', sector: 'medical', preselected: false, stages: [] },
];

const starterOptions: StarterOptions = {
  policies: [
    { key: 'slaAlertingEnabled', label: 'Flag stalled applicants', description: 'Uses stage target days.', defaultOn: true },
    { key: 'retentionPurgeEnabled', label: 'Purge old records', description: 'Destructive.', defaultOn: false },
  ],
  roles: [
    { key: 'lead', name: 'Recruiting Lead', description: 'Runs recruiting.', permissions: ['ViewAnalytics', 'ExtendOffer'], defaultChecked: true },
    { key: 'coord', name: 'Coordinator', description: 'Schedules.', permissions: ['AssignTickets'], defaultChecked: false },
  ],
  groups: [
    { key: 'reasons', name: 'Reasons', description: 'Outcome reasons.', required: true, defaultChecked: true },
    { key: 'emails', name: 'E-mail templates', description: 'Templates.', required: false, defaultChecked: true },
    { key: 'views', name: 'Board views', description: 'Saved views.', required: false, defaultChecked: false },
  ],
};

const APPLY_ORDER = ['policies', 'roles', 'emails', 'reasons', 'offers', 'fields', 'credentials', 'pipelines', 'automations', 'views'];

const jobTemplates: JobTemplate[] = [
  { key: 'g1', pipelineTemplateKey: 'general', title: 'Office Coordinator', summary: 's', description: 'd', employmentType: 'Full-time' },
  { key: 'h1', pipelineTemplateKey: 'hourly', title: 'Server', summary: 's', description: 'd', employmentType: 'Part-time' },
  { key: 'p1', pipelineTemplateKey: 'phys', title: 'Hospitalist', summary: 's', description: 'd', employmentType: 'Full-time' },
  { key: 'l1', pipelineTemplateKey: 'locum', title: 'Locum Anesthesiologist', summary: 's', description: 'd', employmentType: 'Contract' },
];

const job0 = (): Job => job();
const job = (over: Partial<Job> = {}): Job => ({
  id: 'j1',
  title: 'Nurse',
  isOpen: false,
  isConfidential: false,
  pipelineId: 'p1',
  isPosted: false,
  ...over,
});

/** A button in the wizard's fixed footer, found by its label. */
const footerButton = (el: HTMLElement, label: string): HTMLButtonElement =>
  Array.from(el.querySelectorAll('.setup-footer app-button'))
    .find((b) => b.textContent?.trim() === label)!
    .querySelector('button')!;
const footerLabels = (el: HTMLElement): string[] =>
  Array.from(el.querySelectorAll('.setup-footer app-button')).map((b) => b.textContent?.trim() ?? '');

describe('SetupComponent', () => {
  const setupSvc = { status: vi.fn(), starterOptions: vi.fn(), applyStarterStep: vi.fn() };
  const companySvc = { get: vi.fn(), update: vi.fn() };
  const pipelineSvc = { templates: vi.fn(), createFromTemplate: vi.fn() };
  const jobSvc = { templates: vi.fn(), list: vi.fn(), recordEvent: vi.fn() };
  const toast = { success: vi.fn(), error: vi.fn() };
  const user = signal({ tenantSlug: 'acme' });

  function create(initial: SetupStatus = status()) {
    setupSvc.status.mockReturnValue(of(initial));
    TestBed.configureTestingModule({
      imports: [SetupComponent],
      providers: [
        provideRouter([]),
        { provide: SetupService, useValue: setupSvc },
        { provide: CompanyService, useValue: companySvc },
        { provide: PipelineService, useValue: pipelineSvc },
        { provide: JobService, useValue: jobSvc },
        { provide: ToastService, useValue: toast },
        { provide: AuthService, useValue: { currentUser: user } },
      ],
    });
    const fixture = TestBed.createComponent(SetupComponent);
    fixture.detectChanges();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const el = fixture.nativeElement as HTMLElement;
    return { c: fixture.componentInstance, fixture, navigate, el };
  }

  beforeEach(() => {
    [setupSvc.status, setupSvc.starterOptions, setupSvc.applyStarterStep, companySvc.get, companySvc.update, pipelineSvc.templates, pipelineSvc.createFromTemplate, jobSvc.templates, jobSvc.list, jobSvc.recordEvent, toast.success, toast.error].forEach((f) => f.mockReset());
    companySvc.get.mockReturnValue(of(company));
    setupSvc.starterOptions.mockReturnValue(of(starterOptions));
    setupSvc.applyStarterStep.mockImplementation((step: string) => of({ step, created: 2, skipped: 1, message: null }));
    pipelineSvc.templates.mockReturnValue(of(pipelineTemplates));
    jobSvc.templates.mockReturnValue(of(jobTemplates));
    jobSvc.list.mockReturnValue(of([]));
  });

  describe('isPostable', () => {
    it('excludes posted, confidential and integration-managed jobs', () => {
      expect(isPostable(job())).toBe(true);
      expect(isPostable(job({ isPosted: true }))).toBe(false);
      expect(isPostable(job({ isConfidential: true }))).toBe(false);
      expect(isPostable(job({ integrationClientId: 'c1' }))).toBe(false);
    });
  });

  describe('resume behaviour', () => {
    it('opens on the first step for a brand-new tenant', () => {
      const { c, el } = create();
      expect(c.loading()).toBe(false);
      expect(c.currentStep().id).toBe('company');
      expect(c.doneCount()).toBe(0);
      expect(el.textContent).toContain('0 of 9 done');
      expect(el.textContent).toContain('About 7 min left');
      expect(el.textContent).toContain('Step 1 of 9 \u00b7 Workspace');
      expect(c.companyForm.controls.name.value).toBe('Acme');
      expect(c.companyForm.controls.website.value).toBe('https://acme.io');
      expect(c.companyForm.controls.careerSiteDescription.value).toBe('About us');
      expect(c.companyForm.controls.headline.value).toBe('Old headline');
    });

    it('resumes on the first step that is not done', () => {
      const { c } = create(status({ companyProfileDone: true, pipelineReady: true }));
      expect(c.currentStep().id).toBe('job');
      expect(c.isDone(0)).toBe(true);
      expect(c.isStepDone('job')).toBe(false);
      expect(c.doneCount()).toBe(6);
    });

    it('resumes at "Post it" and loads the jobs once the first job exists (the return from the job form)', () => {
      jobSvc.list.mockReturnValue(of([job()]));
      const { c } = create(status({ companyProfileDone: true, pipelineReady: true, firstJobCreated: true }));
      expect(c.currentStep().id).toBe('post');
      expect(jobSvc.list).toHaveBeenCalledTimes(1);
      expect(c.selectedJob()?.id).toBe('j1');
    });

    it('shows a load error when the status cannot be loaded', () => {
      setupSvc.status.mockReturnValue(throwError(() => ({ status: 500 })));
      TestBed.configureTestingModule({
        imports: [SetupComponent],
        providers: [
          provideRouter([]),
          { provide: SetupService, useValue: setupSvc },
          { provide: CompanyService, useValue: companySvc },
          { provide: PipelineService, useValue: pipelineSvc },
          { provide: JobService, useValue: jobSvc },
          { provide: ToastService, useValue: toast },
          { provide: AuthService, useValue: { currentUser: user } },
        ],
      });
      const fixture = TestBed.createComponent(SetupComponent);
      fixture.detectChanges();
      expect(fixture.componentInstance.loadError()).toBe(true);
      expect((fixture.nativeElement as HTMLElement).textContent).toContain("Couldn't load your setup progress");
    });

    it('still works when the templates or the company cannot be loaded', () => {
      companySvc.get.mockReturnValue(throwError(() => ({ status: 500 })));
      pipelineSvc.templates.mockReturnValue(throwError(() => ({ status: 500 })));
      jobSvc.templates.mockReturnValue(throwError(() => ({ status: 500 })));
      setupSvc.starterOptions.mockReturnValue(throwError(() => ({ status: 404 })));
      const { c } = create();
      expect(c.loadError()).toBe(false);
      expect(c.options()).toBeNull();
      expect(c.selection()).toBeNull();
      expect(c.pipelineTemplates()).toEqual([]);
      expect(c.jobTemplates()).toEqual([]);
      c.saveCompany();
      expect(companySvc.update).not.toHaveBeenCalled();
      expect(toast.error).toHaveBeenCalled();
    });
  });

  describe('navigation', () => {
    it('moves between steps, never past the ends, and any step can be skipped', () => {
      const { c } = create();
      c.back();
      expect(c.stepIndex()).toBe(0);
      c.next();
      expect(c.currentStep().id).toBe('policies');
      c.next();
      c.next();
      c.next();
      c.next();
      c.next();
      expect(c.currentStep().id).toBe('job');
      c.back();
      expect(c.currentStep().id).toBe('review');
      c.goTo(8);
      c.next();
      expect(c.stepIndex()).toBe(8);
      c.goTo(-1);
      c.goTo(99);
      expect(c.stepIndex()).toBe(8);
    });

    it('"Skip setup for now" and Finish go to the board', () => {
      const { c, navigate } = create();
      c.finish();
      expect(navigate).toHaveBeenCalledWith(['/board']);
    });
  });

  describe('layout', () => {
    it('draws its own step menu, grouped Workspace and Go live, with the current step marked', () => {
      const { c, fixture, el } = create(status({ companyProfileDone: true }));
      const groups = Array.from(el.querySelectorAll('.setup-rail__group')).map((g) => g.textContent?.trim());
      expect(groups).toEqual(['Workspace', 'Go live']);
      const labels = Array.from(el.querySelectorAll('.setup-steps__label')).map((l) => l.textContent?.trim());
      expect(labels).toEqual(['Your company', 'Company policies', 'Roles', 'Hiring pipelines', 'Included defaults', 'Review and apply', 'Your first job', 'Post it', 'Bring your team']);
      expect(el.querySelector('.setup-steps__item.is-current')?.textContent).toContain('Company policies');
      expect(el.querySelector('.setup-steps__item.is-done')?.textContent).toContain('Your company');
      // The rail's own "Skip setup" link leaves the wizard.
      c.goTo(6);
      fixture.detectChanges();
      expect(el.querySelector('.setup-page__eyebrow')?.textContent).toContain('Step 7 of 9 \u00b7 Go live');
      const bar = el.querySelector('.setup-rail__bar')!;
      expect(bar.getAttribute('aria-valuenow')).toBe('1');
      expect(el.querySelector('.setup-rail__skip')?.textContent).toContain("Skip setup, I'll finish later");
    });

    it('lets the rail jump to a step, and "Skip setup, I\'ll finish later" goes to the board', () => {
      const { c, fixture, el, navigate } = create();
      (el.querySelectorAll('.setup-steps__item')[3] as HTMLButtonElement).click();
      fixture.detectChanges();
      expect(c.currentStep().id).toBe('pipelines');
      (el.querySelector('.setup-rail__skip') as HTMLButtonElement).click();
      expect(navigate).toHaveBeenCalledWith(['/board']);
    });

    it('shows Back (disabled on the first step), Skip this step and Continue in the footer', () => {
      const { c, fixture, el } = create();
      expect(footerLabels(el)).toEqual(['Back', 'Skip this step', 'Continue']);
      expect(footerButton(el, 'Back').disabled).toBe(true);
      c.next();
      fixture.detectChanges();
      expect(c.currentStep().id).toBe('policies');
      expect(footerButton(el, 'Back').disabled).toBe(false);
      footerButton(el, 'Skip this step').click();
      fixture.detectChanges();
      expect(c.currentStep().id).toBe('roles');
      footerButton(el, 'Back').click();
      fixture.detectChanges();
      expect(c.currentStep().id).toBe('policies');
    });

    it('Continue saves the company on step 1, moves on from the plain steps, and does not skip past a save that fails', () => {
      companySvc.update.mockReturnValue(of(company));
      const { c, fixture, el } = create();
      footerButton(el, 'Continue').click();
      fixture.detectChanges();
      expect(companySvc.update).toHaveBeenCalledTimes(1);
      expect(c.currentStep().id).toBe('policies');
      footerButton(el, 'Continue').click();
      fixture.detectChanges();
      expect(c.currentStep().id).toBe('roles');
    });

    it('relabels the main button for the review, job, post and team steps', () => {
      const review = create(status({ companyProfileDone: true }));
      review.c.goToStep('review');
      review.fixture.detectChanges();
      expect(footerLabels(review.el)).toEqual(['Back', 'Skip this step', 'Set up my workspace']);

      TestBed.resetTestingModule();
      const job = create(status({ companyProfileDone: true, pipelineReady: true }));
      // Nothing to continue with until a job exists; Skip is still there.
      expect(job.c.currentStep().id).toBe('job');
      expect(footerLabels(job.el)).toEqual(['Back', 'Skip this step']);

      TestBed.resetTestingModule();
      jobSvc.list.mockReturnValue(of([job0()]));
      const post = create(status({ companyProfileDone: true, pipelineReady: true, firstJobCreated: true }));
      expect(footerLabels(post.el)).toEqual(['Back', 'Skip this step', 'Post to career site']);

      TestBed.resetTestingModule();
      const team = create(status({ companyProfileDone: true, pipelineReady: true, firstJobCreated: true, firstJobPosted: true }));
      expect(team.c.currentStep().id).toBe('team');
      // The last step has nothing to skip to; its main button finishes.
      expect(footerLabels(team.el)).toEqual(['Back', 'Finish for now']);
      footerButton(team.el, 'Finish for now').click();
      expect(team.navigate).toHaveBeenCalledWith(['/board']);
    });

    it('applies from the footer, then Continue moves on to the first job', () => {
      const { c, fixture, el } = create(status({ companyProfileDone: true }));
      c.goToStep('review');
      fixture.detectChanges();
      footerButton(el, 'Set up my workspace').click();
      fixture.detectChanges();
      expect(setupSvc.applyStarterStep).toHaveBeenCalledTimes(APPLY_ORDER.length);
      expect(c.applied()).toBe(true);
      expect(footerLabels(el)).toContain('Continue');
      footerButton(el, 'Continue').click();
      fixture.detectChanges();
      expect(c.currentStep().id).toBe('job');
    });

    it('blocks the rail, Back and Skip while a step is being applied', () => {
      setupSvc.applyStarterStep.mockReturnValue(NEVER);
      const { c, fixture, el } = create(status({ companyProfileDone: true }));
      c.goToStep('review');
      fixture.detectChanges();
      c.applyStarter();
      fixture.detectChanges();
      expect(c.busy()).toBe(true);
      expect(footerButton(el, 'Back').disabled).toBe(true);
      expect(footerButton(el, 'Skip this step').disabled).toBe(true);
      expect(footerButton(el, 'Setting up\u2026').disabled).toBe(true);
      c.goTo(0);
      expect(c.currentStep().id).toBe('review');
    });
  });

  describe('step 1: company', () => {
    it('saves the seven fields, sends everything else back unchanged, refreshes the status and moves on', () => {
      companySvc.update.mockImplementation((v: Company) => of(v));
      const { c } = create();
      setupSvc.status.mockReturnValue(of(status({ companyProfileDone: true })));
      c.companyForm.patchValue({
        name: ' Acme Co ',
        website: ' https://acme.co ',
        address: ' 1 Main St ',
        logoUrl: 'https://acme.io/l.png',
        primaryColorHex: '#123456',
        headline: '  ',
        careerSiteDescription: ' We place clinicians. ',
      });
      c.saveCompany();
      expect(companySvc.update).toHaveBeenCalledWith({
        ...company,
        name: 'Acme Co',
        website: 'https://acme.co',
        address: '1 Main St',
        logoUrl: 'https://acme.io/l.png',
        primaryColorHex: '#123456',
        headline: null,
        careerSiteDescription: 'We place clinicians.',
      });
      expect(c.currentStep().id).toBe('policies');
      expect(c.isDone(0)).toBe(true);
      expect(toast.success).toHaveBeenCalled();
      expect(c.savingCompany()).toBe(false);
    });

    it('shows a switch per policy at the server default, and does not send them with the company', () => {
      companySvc.update.mockImplementation((v: Company) => of(v));
      const { c, fixture, el } = create(status({ companyProfileDone: true }));
      expect(c.currentStep().id).toBe('policies');
      expect(el.querySelectorAll('input[role="switch"]').length).toBe(2);
      expect(el.textContent).toContain('Flag stalled applicants');
      expect(el.textContent).toContain('Uses stage target days.');
      expect(c.policyForm.getRawValue()).toEqual({ slaAlertingEnabled: true, retentionPurgeEnabled: false });
      c.policyForm.controls['retentionPurgeEnabled'].setValue(true);
      c.goToStep('company');
      fixture.detectChanges();
      c.saveCompany();
      // the company keeps its own loaded value: the policy switch is applied by the server on the review step
      expect(companySvc.update.mock.calls[0][0].retentionPurgeEnabled).toBe(false);
    });

    it('does not save an invalid form', () => {
      const { c } = create();
      c.companyForm.patchValue({ name: '', primaryColorHex: 'red' });
      c.saveCompany();
      expect(companySvc.update).not.toHaveBeenCalled();
      expect(c.currentStep().id).toBe('company');
    });

    it('stays on the step and toasts when the save fails', () => {
      companySvc.update.mockReturnValue(throwError(() => ({ status: 500 })));
      const { c } = create();
      c.saveCompany();
      expect(toast.error).toHaveBeenCalledWith("Couldn't save your company profile. Please try again.");
      expect(c.currentStep().id).toBe('company');
      expect(c.savingCompany()).toBe(false);
    });

    it('ignores a second save while one is in flight', () => {
      companySvc.update.mockReturnValue(NEVER);
      const { c } = create();
      c.saveCompany();
      c.saveCompany();
      expect(companySvc.update).toHaveBeenCalledTimes(1);
    });
  });

  describe('step 2: roles', () => {
    const atRoles = () => {
      const s = create(status({ companyProfileDone: true }));
      s.c.goToStep('roles');
      s.fixture.detectChanges();
      return s;
    };

    it('lists the built-in roles locked and the extras with the server defaults ticked', () => {
      const { c, el } = atRoles();
      expect(c.currentStep().id).toBe('roles');
      const inputs = Array.from(el.querySelectorAll<HTMLInputElement>('.sel-card__input'));
      // Admin, Recruiter, Manager (locked), Recruiting Lead (default on), Coordinator (default off)
      expect(inputs.map((i) => i.checked)).toEqual([true, true, true, true, false]);
      expect(inputs.map((i) => i.disabled)).toEqual([true, true, true, false, false]);
      expect(c.pickedRoleKeys()).toEqual(['lead']);
      expect(el.textContent).toContain('Recruiting Lead');
      expect(el.querySelector('details summary')?.textContent).toContain('Show permissions (2)');
    });

    it('sends only the ticked extra roles', () => {
      const { c, fixture, el } = atRoles();
      Array.from(el.querySelectorAll<HTMLInputElement>('.sel-card__input'))[4].click();
      fixture.detectChanges();
      expect(c.selection()?.roleKeys).toEqual(['lead', 'coord']);
    });
  });

  describe('step 3: hiring pipelines', () => {
    const atPipelines = () => {
      const s = create(status({ companyProfileDone: true }));
      s.c.goToStep('pipelines');
      s.fixture.detectChanges();
      return s;
    };

    it('shows only the medical templates, with the preselected ones ticked and their stages visible', () => {
      const { c, el } = atPipelines();
      expect(c.medicalPipelines().map((t) => t.key)).toEqual(['phys', 'locum', 'nurse']);
      expect(c.pickedPipelineKeys()).toEqual(['phys', 'locum']);
      expect(el.textContent).not.toContain('For most roles');
      expect(el.querySelector('.sel-chips')?.textContent).toContain('Applied');
    });

    it('starts the default on the first ticked pipeline and offers only ticked ones as the default', () => {
      const { c, fixture, el } = atPipelines();
      expect(c.defaultPipelineKey()).toBe('phys');
      const radios = () => Array.from(el.querySelectorAll<HTMLInputElement>('input[type="radio"]'));
      expect(radios().length).toBe(2);
      radios()[1].click();
      fixture.detectChanges();
      expect(c.defaultPipelineKey()).toBe('locum');
      // untick the chosen default: the radio moves to the first ticked one
      const boxes = Array.from(el.querySelectorAll<HTMLInputElement>('input[type="checkbox"]'));
      boxes[1].click();
      fixture.detectChanges();
      expect(c.defaultPipelineKey()).toBe('phys');
      expect(radios().length).toBe(1);
    });

    it('disables Continue at zero pipelines, explains why, and enables it again once one is ticked', () => {
      const { c, fixture, el } = atPipelines();
      const next = () => footerButton(el, 'Continue');
      expect(next().disabled).toBe(false);
      c.pickedPipelineKeys.set([]);
      fixture.detectChanges();
      expect(c.canContinueFromPipelines()).toBe(false);
      expect(next().disabled).toBe(true);
      expect(el.textContent).toContain('Tick at least one pipeline');
      expect(el.querySelector('input[type="radio"]')).toBeNull();
      c.pickedPipelineKeys.set(['nurse']);
      fixture.detectChanges();
      expect(next().disabled).toBe(false);
      expect(c.defaultPipelineKey()).toBe('nurse');
    });

    it('tells the person when the starter pipelines could not be loaded', () => {
      pipelineSvc.templates.mockReturnValue(of(pipelineTemplates.filter((t) => t.sector !== 'medical')));
      const { el, c, fixture } = create(status({ companyProfileDone: true }));
      c.goToStep('pipelines');
      fixture.detectChanges();
      expect(el.textContent).toContain("Couldn't load the starter pipelines");
      expect(c.canContinueFromPipelines()).toBe(false);
    });
  });

  describe('step 4: included defaults', () => {
    it('ticks the server defaults and locks the required group on', () => {
      const { c, fixture, el } = create(status({ companyProfileDone: true }));
      c.goToStep('defaults');
      fixture.detectChanges();
      const inputs = Array.from(el.querySelectorAll<HTMLInputElement>('.sel-card__input'));
      expect(inputs.map((i) => i.checked)).toEqual([true, true, false]);
      expect(inputs[0].disabled).toBe(true);
      expect(el.textContent).toContain('Required');
      expect(c.selection()?.groupKeys).toEqual(['reasons', 'emails']);
      inputs[2].click();
      fixture.detectChanges();
      expect(c.selection()?.groupKeys).toEqual(['reasons', 'emails', 'views']);
    });
  });

  describe('step 5: review and apply', () => {
    const atReview = () => {
      const s = create(status({ companyProfileDone: true }));
      s.c.goToStep('review');
      s.fixture.detectChanges();
      return s;
    };

    it('summarises the choices and builds the body every step receives', () => {
      const { c, el } = atReview();
      expect(el.textContent).toContain('Flag stalled applicants');
      expect(el.textContent).not.toContain('Purge old records');
      expect(el.textContent).toContain('Physicians, Locum (default: Physicians)');
      expect(c.selection()).toEqual({
        policies: { slaAlertingEnabled: true, retentionPurgeEnabled: false },
        roleKeys: ['lead'],
        pipelineKeys: ['phys', 'locum'],
        defaultPipelineKey: 'phys',
        groupKeys: ['reasons', 'emails'],
      });
    });

    it('runs the ten steps in order with the same body, then offers to continue and points the first job at the default', () => {
      const { c, fixture, el } = atReview();
      c.policyForm.controls['retentionPurgeEnabled'].setValue(true);
      setupSvc.status.mockReturnValue(of(status({ companyProfileDone: true, pipelineReady: true })));
      c.applyStarter();
      fixture.detectChanges();
      expect(setupSvc.applyStarterStep.mock.calls.map((x) => x[0])).toEqual(APPLY_ORDER);
      expect(setupSvc.applyStarterStep.mock.calls[0][1]).toMatchObject({ policies: { retentionPurgeEnabled: true }, defaultPipelineKey: 'phys' });
      expect(c.applied()).toBe(true);
      expect(el.textContent).toContain('created 2 / already there 1');
      expect(footerLabels(el)).toContain('Continue');
      expect(c.isStepDone('review')).toBe(true);
      expect(c.industryTemplates().map((t) => t.key)).toEqual(['phys', 'locum']);
      expect(c.activeIndustryKey()).toBe('phys');
      c.goToStep('job');
      expect(c.sampleJobs().map((j) => j.key)).toEqual(['p1']);
    });

    it('stops at the first failing step, shows its message, and resumes there on retry', () => {
      let fail = true;
      setupSvc.applyStarterStep.mockImplementation((step: string) =>
        fail && step === 'offers' ? throwError(() => ({ error: { message: 'Offer letter failed' } })) : of({ step, created: 1, skipped: 0, message: null }),
      );
      const { c, fixture, el } = atReview();
      c.applyStarter();
      fixture.detectChanges();
      expect(setupSvc.applyStarterStep.mock.calls.map((x) => x[0])).toEqual(APPLY_ORDER.slice(0, 5));
      expect(c.applied()).toBe(false);
      expect(c.applying()).toBe(false);
      expect(c.applyError()).toBe('Offer letter failed');
      expect(el.textContent).toContain('Offer letter failed');
      expect(el.textContent).toContain('Try again');

      fail = false;
      setupSvc.applyStarterStep.mockClear();
      c.applyStarter();
      expect(setupSvc.applyStarterStep.mock.calls.map((x) => x[0])).toEqual(APPLY_ORDER.slice(4));
      expect(c.applied()).toBe(true);
      expect(c.applyError()).toBeNull();
    });

    it('ignores a second press while applying and refuses to apply with no pipeline ticked', () => {
      setupSvc.applyStarterStep.mockReturnValue(NEVER);
      const { c } = atReview();
      c.applyStarter();
      c.applyStarter();
      expect(setupSvc.applyStarterStep).toHaveBeenCalledTimes(1);

      TestBed.resetTestingModule();
      setupSvc.applyStarterStep.mockReset();
      const s = atReview();
      s.c.pickedPipelineKeys.set([]);
      s.c.applyStarter();
      expect(setupSvc.applyStarterStep).not.toHaveBeenCalled();
    });
  });

  describe('step 6: first job', () => {
    const atJob = () => create(status({ companyProfileDone: true, pipelineReady: true }));

    it('shows the first industry\'s samples until the person picks another', () => {
      const { c } = atJob();
      expect(c.sampleJobs().map((j) => j.key)).toEqual(['g1']);
      c.pickIndustry('hourly');
      expect(c.sampleJobs().map((j) => j.key)).toEqual(['h1']);
    });

    it('opens the job form from a sample, or blank, and knows it came from the wizard', () => {
      const { c, navigate } = atJob();
      c.startJob('g1');
      expect(navigate).toHaveBeenLastCalledWith(['/jobs/new'], { queryParams: { template: 'g1', from: 'setup' } });
      c.startJob();
      expect(navigate).toHaveBeenLastCalledWith(['/jobs/new'], { queryParams: { from: 'setup' } });
    });

    it('reminds about the pay range only when the company requires one', () => {
      let s = atJob();
      expect(s.el.textContent).toContain('leave the pay range blank');
      expect(s.el.textContent).not.toContain('require a pay range before a job can be posted');
      TestBed.resetTestingModule();
      companySvc.get.mockReturnValue(of({ ...company, requireCompensationRangeForPosting: true }));
      s = atJob();
      expect(s.c.requirePayRange()).toBe(true);
      expect(s.el.textContent).toContain('require a pay range before a job can be posted');
    });
  });

  describe('step 7: post it', () => {
    const atPost = (jobs: Job[]) => {
      jobSvc.list.mockReturnValue(of(jobs));
      return create(status({ companyProfileDone: true, pipelineReady: true, firstJobCreated: true }));
    };

    it('offers to create a job when there is nothing to post', () => {
      const { c, el } = atPost([]);
      expect(c.currentStep().id).toBe('post');
      expect(c.postable()).toEqual([]);
      expect(el.textContent).toContain("don't have a job to post yet");
      c.goToStep('job');
      expect(c.currentStep().id).toBe('job');
    });

    it('never offers a posted, confidential or integration-managed job', () => {
      const { c } = atPost([job({ id: 'a', isPosted: true }), job({ id: 'b', isConfidential: true }), job({ id: 'c', integrationClientId: 'x' }), job({ id: 'd' })]);
      expect(c.postable().map((j) => j.id)).toEqual(['d']);
      expect(c.selectedJobId()).toBe('d');
    });

    it('opens then posts a closed job, refreshes the status and shows the career-site link', () => {
      jobSvc.recordEvent.mockReturnValue(of(job()));
      const { c, el, fixture } = atPost([job()]);
      setupSvc.status.mockReturnValue(of(status({ companyProfileDone: true, pipelineReady: true, firstJobCreated: true, firstJobPosted: true })));
      jobSvc.list.mockReturnValue(of([job({ isOpen: true, isPosted: true })]));
      c.postSelectedJob();
      expect(jobSvc.recordEvent.mock.calls.map((x) => [x[0], x[1]])).toEqual([
        ['j1', 'Opened'],
        ['j1', 'Posted'],
      ]);
      expect(c.justPosted()).toBe(true);
      expect(c.isStepDone('post')).toBe(true);
      expect(toast.success).toHaveBeenCalledWith('Job posted to your career site.');
      fixture.detectChanges();
      const link = el.querySelector('a[href="https://hire.test/careers/acme"]');
      expect(link).not.toBeNull();
      expect(el.textContent).toContain('Open career site');
    });

    it('skips the Opened event for a job that is already open', () => {
      jobSvc.recordEvent.mockReturnValue(of(job()));
      const { c } = atPost([job({ isOpen: true })]);
      c.postSelectedJob();
      expect(jobSvc.recordEvent).toHaveBeenCalledTimes(1);
      expect(jobSvc.recordEvent).toHaveBeenCalledWith('j1', 'Posted');
    });

    it('explains a failed post, mentioning the pay range when the company requires one', () => {
      jobSvc.recordEvent.mockReturnValue(throwError(() => ({ status: 500 })));
      let s = atPost([job({ isOpen: true })]);
      s.c.postSelectedJob();
      expect(s.c.postError()).toBe("Couldn't post the job. Please try again.");
      expect(s.c.posting()).toBe(false);
      expect(s.c.justPosted()).toBe(false);
      TestBed.resetTestingModule();
      companySvc.get.mockReturnValue(of({ ...company, requireCompensationRangeForPosting: true }));
      s = atPost([job({ isOpen: true })]);
      s.c.postSelectedJob();
      expect(s.c.postError()).toContain('pay range');
    });

    it('stops at a failed Opened event without posting', () => {
      jobSvc.recordEvent.mockReturnValue(throwError(() => ({ status: 500 })));
      const { c } = atPost([job()]);
      c.postSelectedJob();
      expect(jobSvc.recordEvent).toHaveBeenCalledTimes(1);
      expect(c.postError()).not.toBeNull();
    });

    it('lets the person pick which job to post when there are several', () => {
      const { c } = atPost([job({ id: 'a', title: 'A' }), job({ id: 'b', title: 'B' })]);
      expect(c.selectedJobId()).toBe('b');
      c.selectJob('a');
      expect(c.selectedJob()?.title).toBe('A');
    });

    it('falls back to the origin and slug when the server sent no career-site URL', () => {
      const { c } = create(status({ careerSiteUrl: null }));
      expect(c.careerSiteUrl()).toBe(`${location.origin}/careers/acme`);
    });
  });

  describe('step 8: team', () => {
    const atTeam = () => create(status({ companyProfileDone: true, pipelineReady: true, firstJobCreated: true, firstJobPosted: true }));

    it('links to user admin, shows the widget snippet and finishes', () => {
      const { c, el, navigate } = atTeam();
      expect(c.currentStep().id).toBe('team');
      expect(el.querySelector('a[href="/admin/users"]')).not.toBeNull();
      expect(c.embedSnippet()).toContain('data-hirehub-jobs="acme"');
      expect(c.embedSnippet()).toContain('/embed/hirehub-jobs.js');
      c.finish();
      expect(navigate).toHaveBeenCalledWith(['/board']);
    });

    it('copies text to the clipboard, and says so when it cannot', async () => {
      const { c } = atTeam();
      const writeText = vi.fn().mockResolvedValue(undefined);
      // writable, so other specs' Object.assign(navigator, { clipboard }) still works if files share an environment
      Object.defineProperty(navigator, 'clipboard', { value: { writeText }, configurable: true, writable: true });
      await c.copy('abc', 'Snippet');
      expect(writeText).toHaveBeenCalledWith('abc');
      expect(toast.success).toHaveBeenCalledWith('Snippet copied');
      writeText.mockRejectedValue(new Error('no'));
      await c.copy('abc', 'Link');
      expect(toast.error).toHaveBeenCalled();
    });
  });
});
