import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap, provideRouter } from '@angular/router';
import { NEVER, Observable, Subject, of, throwError } from 'rxjs';
import { CompensationPeriodConstants } from '../../../api/models/compensation-period-constants';
import { Job, JobTemplate } from '../../../shared/models/job';
import { Pipeline } from '../../../shared/models/pipeline';
import { ToastService } from '../../../shared/notifications/toast.service';
import { ClientService } from '../../../shared/services/client.service';
import { JobService } from '../../../shared/services/job.service';
import { PipelineService } from '../../../shared/services/pipeline.service';
import { JobCredentialRequirementService } from '../job-credential-requirement.service';
import { JobFormComponent } from './job-form';

const job = (over: Partial<Job> = {}): Job => ({
  id: 'j1',
  title: 'Engineer',
  isOpen: true,
  isConfidential: false,
  pipelineId: 'p1',
  isPosted: false,
  ...over,
});

describe('JobFormComponent', () => {
  const get = vi.fn<(id: string) => Observable<Job>>();
  const create = vi.fn<(p: unknown) => Observable<Job>>();
  const update = vi.fn<(id: string, p: unknown) => Observable<Job>>();
  const pipelines = vi.fn<() => Observable<Pipeline[]>>();
  const toast = { success: vi.fn(), error: vi.fn() };

  const templates = vi.fn<() => Observable<JobTemplate[]>>();
  const reqTypes = vi.fn<() => Observable<unknown[]>>();
  const reqList = vi.fn<(id: string) => Observable<unknown[]>>();
  const reqReplace = vi.fn<(id: string, items: unknown[]) => Observable<unknown[]>>();
  const allFacilities = vi.fn<() => Observable<unknown[]>>();
  const credentialRequirements = vi.fn<(clientId: string) => Observable<unknown[]>>();

  function setup(id: string | null, query: Record<string, string> = {}) {
    TestBed.configureTestingModule({
      imports: [JobFormComponent],
      providers: [
        provideRouter([]),
        {
          provide: ActivatedRoute,
          useValue: { snapshot: { paramMap: convertToParamMap(id ? { id } : {}), queryParamMap: convertToParamMap(query) } },
        },
        { provide: JobService, useValue: { get, create, update, templates } },
        { provide: PipelineService, useValue: { list: pipelines } },
        { provide: ToastService, useValue: toast },
        { provide: ClientService, useValue: { allFacilities, list: () => of({ items: [] }), credentialRequirements } },
        { provide: JobCredentialRequirementService, useValue: { types: reqTypes, list: reqList, replace: reqReplace } },
      ],
    });
    const fixture = TestBed.createComponent(JobFormComponent);
    fixture.detectChanges();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    return { c: fixture.componentInstance, navigate, fixture };
  }

  beforeEach(() => {
    [get, create, update, templates, pipelines, reqTypes, reqList, reqReplace, allFacilities, credentialRequirements, toast.success, toast.error].forEach((f) => f.mockReset());
    allFacilities.mockReturnValue(of([]));
    credentialRequirements.mockReturnValue(of([]));
    pipelines.mockReturnValue(of([]));
    get.mockReturnValue(of(job()));
    templates.mockReturnValue(of([]));
    reqTypes.mockReturnValue(of([]));
    reqList.mockReturnValue(of([]));
    reqReplace.mockReturnValue(of([]));
  });

  describe('credential requirements (M14)', () => {
    const types = [
      { id: 't1', name: 'RN license', category: 'License', isActive: true },
      { id: 't2', name: 'BLS', category: 'Certification', isActive: true },
    ];

    it('loads the job\'s picks in edit mode and saves the whole set after the job', () => {
      reqTypes.mockReturnValue(of(types));
      reqList.mockReturnValue(of([{ credentialTypeId: 't1', isRequired: true }]));
      update.mockReturnValue(of(job()));
      const { c, navigate } = setup('j1');
      expect(c.requirements()).toEqual({ t1: 'required' });
      c.setRequirement('t2', 'optional');
      c.save();
      expect(update).toHaveBeenCalled();
      expect(reqReplace).toHaveBeenCalledWith('j1', [
        { credentialTypeId: 't1', isRequired: true },
        { credentialTypeId: 't2', isRequired: false },
      ]);
      expect(navigate).toHaveBeenCalledWith(['/jobs']);
    });

    it('clears a pick when set back to "Not needed", and sends the empty list on edit', () => {
      reqTypes.mockReturnValue(of(types));
      reqList.mockReturnValue(of([{ credentialTypeId: 't1', isRequired: true }]));
      update.mockReturnValue(of(job()));
      const { c } = setup('j1');
      c.setRequirement('t1', '');
      c.save();
      expect(reqReplace).toHaveBeenCalledWith('j1', []);
    });

    it('makes no requirements call for a new job with nothing picked, and saves the picks against the new id otherwise', () => {
      create.mockReturnValue(of(job({ id: 'new1' })));
      const first = setup(null);
      first.c.form.patchValue({ title: 'Nurse' });
      first.c.save();
      expect(reqReplace).not.toHaveBeenCalled();
      TestBed.resetTestingModule();
      create.mockReturnValue(of(job({ id: 'new2' })));
      const second = setup(null);
      second.c.form.patchValue({ title: 'Nurse' });
      second.c.setRequirement('t2', 'required');
      second.c.save();
      expect(reqReplace).toHaveBeenCalledWith('new2', [{ credentialTypeId: 't2', isRequired: true }]);
      expect(second.navigate).toHaveBeenCalledWith(['/jobs', 'new2', 'scorecard']);
    });

    it('still leaves the dialog and warns when only the requirements fail to save', () => {
      update.mockReturnValue(of(job()));
      reqReplace.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 500 })));
      const { c, navigate } = setup('j1');
      c.save();
      expect(toast.error).toHaveBeenCalled();
      expect(navigate).toHaveBeenCalledWith(['/jobs']);
    });
  });

  describe('what the client asks for (Chunk 57c)', () => {
    const rows = [
      { credentialTypeId: 'c1', typeName: 'Consent', isRequired: true },
      { credentialTypeId: 'c2', typeName: 'Orientation', isRequired: true, facilityId: 'f1', facilityName: 'North' },
      { credentialTypeId: 'c3', typeName: 'TB form', isRequired: false, facilityId: 'f2', facilityName: 'South' },
      { credentialTypeId: 'c4', typeName: 'Flu shot', isRequired: false },
    ];

    it('shows the client-wide and the facility\'s own requirements when a facility is picked, but not another facility\'s', () => {
      reqTypes.mockReturnValue(of([{ id: 't1', name: 'BLS', category: 'Certification', isActive: true }]));
      credentialRequirements.mockReturnValue(of(rows));
      const { c, fixture } = setup(null);
      c.onFacilityPicked({ id: 'f1', clientId: 'c-1', clientName: 'Mercy Health', name: 'North' } as never);
      fixture.detectChanges();

      expect(credentialRequirements).toHaveBeenCalledWith('c-1');
      expect(c.clientRequirementsText()).toBe('Consent, Orientation, Flu shot (nice to have)');
      const note = (fixture.nativeElement as HTMLElement).querySelector('[data-testid="job-client-requirements"]')!;
      expect(note.textContent).toContain('Mercy Health');
      expect(note.textContent).toContain('Consent');
      expect(note.textContent).not.toContain('TB form');
    });

    it('clears the note when the facility is cleared, and sends nothing extra with the job', () => {
      credentialRequirements.mockReturnValue(of(rows));
      create.mockReturnValue(of(job({ id: 'new1' })));
      const { c } = setup(null);
      c.onFacilityPicked({ id: 'f1', clientId: 'c-1', clientName: 'Mercy Health', name: 'North' } as never);
      expect(c.clientRequirements().length).toBe(3);
      c.onFacilityPicked(null);
      expect(c.clientRequirements()).toEqual([]);

      c.onFacilityPicked({ id: 'f1', clientId: 'c-1', clientName: 'Mercy Health', name: 'North' } as never);
      c.form.patchValue({ title: 'ICU RN' });
      c.save();
      expect(reqReplace).not.toHaveBeenCalled();
    });

    it('looks the facility up when an existing job is opened, and hides the note if the list cannot be read', () => {
      get.mockReturnValue(of(job({ facilityId: 'f1' })));
      allFacilities.mockReturnValue(of([{ id: 'f1', clientId: 'c-1', clientName: 'Mercy Health', name: 'North' }]));
      credentialRequirements.mockReturnValue(of(rows));
      const first = setup('j1');
      expect(credentialRequirements).toHaveBeenCalledWith('c-1');
      expect(first.c.clientRequirementsFrom()).toBe('Mercy Health');

      TestBed.resetTestingModule();
      credentialRequirements.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 500 })));
      const second = setup('j1');
      expect(second.c.clientRequirements()).toEqual([]);
    });
  });

  describe('opened from the setup wizard (Chunk 48)', () => {
    const sample: JobTemplate = {
      key: 'general-office-coordinator',
      pipelineTemplateKey: 'general',
      title: 'Office Coordinator',
      summary: 'Keep the office running.',
      description: 'About the role\nWe are hiring.',
      employmentType: 'Full-time',
    };

    it('pre-fills the title and description from ?template=<key> and sends the sample\'s summary and employment type', () => {
      templates.mockReturnValue(of([{ ...sample, key: 'other', title: 'Other' }, sample]));
      create.mockReturnValue(of(job({ id: 'new1' })));
      const { c } = setup(null, { template: sample.key, from: 'setup' });
      expect(c.form.controls.title.value).toBe('Office Coordinator');
      expect(c.form.controls.description.value).toBe('About the role\nWe are hiring.');
      expect(c.form.controls.location.value).toBe('');
      c.save();
      expect(create).toHaveBeenCalledWith(
        expect.objectContaining({
          title: 'Office Coordinator',
          description: 'About the role\nWe are hiring.',
          compensationMin: null,
          summary: 'Keep the office running.',
          employmentType: 'Full-time',
        }),
      );
    });

    it('leaves the form blank for an unknown template key or a failed lookup, and sends no summary', () => {
      templates.mockReturnValue(of([sample]));
      let s = setup(null, { template: 'nope' });
      expect(s.c.form.controls.title.value).toBe('');
      TestBed.resetTestingModule();
      templates.mockReturnValue(throwError(() => ({ status: 500 })));
      create.mockReturnValue(of(job()));
      s = setup(null, { template: sample.key });
      expect(s.c.form.controls.title.value).toBe('');
      s.c.form.patchValue({ title: 'X' });
      s.c.save();
      expect(create.mock.calls[0][0]).not.toHaveProperty('summary');
      expect(create.mock.calls[0][0]).not.toHaveProperty('employmentType');
    });

    it('does not look up templates without ?template', () => {
      setup(null, { from: 'setup' });
      expect(templates).not.toHaveBeenCalled();
    });

    it('returns to /setup after saving, instead of the scorecard', () => {
      create.mockReturnValue(of(job({ id: 'new1' })));
      const { c, navigate } = setup(null, { from: 'setup' });
      c.form.patchValue({ title: 'Engineer' });
      c.save();
      expect(navigate).toHaveBeenCalledWith(['/setup']);
    });

    it('returns to /setup when closed', () => {
      const { c, navigate } = setup(null, { from: 'setup' });
      c.close();
      expect(navigate).toHaveBeenCalledWith(['/setup']);
    });

    it('closes to /jobs and opens the scorecard as before when not from the wizard', () => {
      create.mockReturnValue(of(job({ id: 'new1' })));
      const { c, navigate } = setup(null, { template: 'x' });
      c.close();
      expect(navigate).toHaveBeenCalledWith(['/jobs']);
      c.form.patchValue({ title: 'Engineer' });
      c.save();
      expect(navigate).toHaveBeenCalledWith(['/jobs', 'new1', 'scorecard']);
    });
  });

  describe('create mode', () => {
    it('detects create mode and loads pipelines', () => {
      const p = { id: 'p1', name: 'Default' } as Pipeline;
      pipelines.mockReturnValue(of([p]));
      const { c } = setup(null);
      expect(c.isEditMode).toBe(false);
      expect(c.heading()).toBe('New job');
      expect(c.loading()).toBe(false);
      expect(c.pipelines()).toEqual([p]);
      expect(get).not.toHaveBeenCalled();
    });

    it('tolerates a pipeline lookup failure', () => {
      pipelines.mockReturnValue(throwError(() => ({ status: 500 })));
      expect(setup(null).c.pipelines()).toEqual([]);
    });

    it('requires a title', () => {
      const { c } = setup(null);
      c.save();
      expect(create).not.toHaveBeenCalled();
      expect(c.form.controls.title.touched).toBe(true);
    });

    it('creates a job with blank optionals normalised to null and navigates to its scorecard', () => {
      create.mockReturnValue(of(job({ id: 'new1' })));
      const { c, navigate } = setup(null);
      c.form.patchValue({ title: 'Engineer', description: '   ', location: '  ' });
      c.save();
      expect(create).toHaveBeenCalledWith({
        title: 'Engineer',
        pipelineId: undefined,
        isConfidential: false,
        description: null,
        location: null,
        color: null,
        compensationMin: null,
        compensationMax: null,
        compensationCurrency: null,
        compensationPeriod: null,
      });
      expect(toast.success).toHaveBeenCalledWith('Job created.');
      expect(navigate).toHaveBeenCalledWith(['/jobs', 'new1', 'scorecard']);
      expect(c.saving()).toBe(false);
    });

    it('ignores a second save while the first is in flight (no double create)', () => {
      const pending = new Subject<ReturnType<typeof job>>();
      create.mockReturnValue(pending);
      const { c } = setup(null);
      c.form.patchValue({ title: 'Engineer' });
      c.save();
      c.save();
      expect(create).toHaveBeenCalledTimes(1);
      expect(c.saving()).toBe(true);
      pending.error({ status: 500 });
      expect(c.saving()).toBe(false);
    });

    it('sends pipeline, confidentiality and a full compensation block', () => {
      create.mockReturnValue(of(job()));
      const { c } = setup(null);
      c.form.patchValue({
        title: 'Engineer',
        pipelineId: 'p9',
        isConfidential: true,
        description: ' d ',
        location: ' NYC ',
        compensationMin: 80000,
        compensationMax: 100000,
        compensationCurrency: 'USD',
        compensationPeriod: 'Annual',
      });
      c.save();
      expect(create).toHaveBeenCalledWith({
        title: 'Engineer',
        pipelineId: 'p9',
        isConfidential: true,
        description: 'd',
        location: 'NYC',
        color: null,
        compensationMin: 80000,
        compensationMax: 100000,
        compensationCurrency: 'USD',
        compensationPeriod: CompensationPeriodConstants.Annual,
      });
    });

    it('toasts the server message when creation fails', () => {
      create.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 400, error: { message: 'Dup' } })));
      const { c, navigate } = setup(null);
      c.form.patchValue({ title: 'Engineer' });
      c.save();
      expect(toast.error).toHaveBeenCalledWith('Dup');
      expect(navigate).not.toHaveBeenCalled();
      expect(c.saving()).toBe(false);
    });

    it('falls back to a generic message when creation fails without a body', () => {
      create.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 500 })));
      const { c } = setup(null);
      c.form.patchValue({ title: 'Engineer' });
      c.save();
      expect(toast.error).toHaveBeenCalledWith("Couldn't save the job. Please try again.");
    });
  });

  describe('compensation validation', () => {
    it('rejects a partially filled compensation block', () => {
      const { c } = setup(null);
      c.form.patchValue({ title: 'Engineer', compensationMin: 1 });
      c.save();
      expect(c.compensationError()).toBe('Fill in all four compensation fields, or leave them all blank.');
      expect(create).not.toHaveBeenCalled();
    });

    it('counts a whitespace-only currency as blank', () => {
      const { c } = setup(null);
      c.form.patchValue({
        title: 'Engineer',
        compensationMin: 1,
        compensationMax: 2,
        compensationCurrency: '   ',
        compensationPeriod: 'Annual',
      });
      c.save();
      expect(c.compensationError()).toContain('Fill in all four');
    });

    it('rejects min greater than max', () => {
      const { c } = setup(null);
      c.form.patchValue({
        title: 'Engineer',
        compensationMin: 200,
        compensationMax: 100,
        compensationCurrency: 'USD',
        compensationPeriod: 'Annual',
      });
      c.save();
      expect(c.compensationError()).toBe('Minimum compensation must not be greater than maximum.');
      expect(create).not.toHaveBeenCalled();
    });

    it('allows min equal to max and clears a previous error', () => {
      create.mockReturnValue(of(job()));
      const { c } = setup(null);
      c.form.patchValue({ title: 'Engineer', compensationMin: 1 });
      c.save();
      expect(c.compensationError()).not.toBeNull();
      c.form.patchValue({
        compensationMin: 100,
        compensationMax: 100,
        compensationCurrency: 'USD',
        compensationPeriod: 'Hourly',
      });
      c.save();
      expect(c.compensationError()).toBeNull();
      expect(create).toHaveBeenCalledTimes(1);
    });
  });

  describe('edit mode', () => {
    it('shows a form skeleton (not text) while the job loads', () => {
      get.mockReturnValue(NEVER);
      const { c, fixture } = setup('j1');
      const el = fixture.nativeElement as HTMLElement;
      expect(c.loading()).toBe(true);
      expect(el.querySelector('[aria-busy="true"][aria-label="Loading job"] app-skeleton')).not.toBeNull();
      expect(el.querySelector('form')).toBeNull();
      expect(el.textContent).not.toContain('Loading job…');
    });

    it('loads the job and patches the form, without loading pipelines', () => {
      get.mockReturnValue(
        of(
          job({
            title: 'Staff Eng',
            description: 'desc',
            location: 'Remote',
            compensationMin: 1,
            compensationMax: 2,
            compensationCurrency: 'EUR',
            compensationPeriod: CompensationPeriodConstants.Hourly,
          }),
        ),
      );
      const { c } = setup('j1');
      expect(get).toHaveBeenCalledWith('j1');
      expect(pipelines).not.toHaveBeenCalled();
      expect(c.isEditMode).toBe(true);
      expect(c.heading()).toBe('Edit job');
      expect(c.loading()).toBe(false);
      expect(c.form.getRawValue()).toMatchObject({
        title: 'Staff Eng',
        description: 'desc',
        location: 'Remote',
        compensationMin: 1,
        compensationMax: 2,
        compensationCurrency: 'EUR',
        compensationPeriod: 'Hourly',
      });
    });

    it('shows a Managed by badge and locks the form for a job an integration client owns', () => {
      get.mockReturnValue(of(job({ integrationClientId: 'c1', integrationClientName: 'Northwind Therapy' })));
      const { c, fixture } = setup('j1');
      fixture.detectChanges();
      const el = fixture.nativeElement as HTMLElement;
      expect(c.managedBy()).toBe('Northwind Therapy');
      expect(c.form.disabled).toBe(true);
      expect(el.querySelector('.job-form-page__managed')?.textContent).toContain('Managed by Northwind Therapy');
      expect(el.querySelector('button[type="submit"]')).toBeNull();
    });

    it('never sends an update for a managed job', () => {
      get.mockReturnValue(of(job({ integrationClientId: 'c1', integrationClientName: 'Northwind Therapy' })));
      const { c } = setup('j1');
      c.save();
      expect(update).not.toHaveBeenCalled();
    });

    it('leaves a staff-managed job editable and without the badge', () => {
      const { c, fixture } = setup('j1');
      fixture.detectChanges();
      expect(c.managedBy()).toBeNull();
      expect(c.form.enabled).toBe(true);
      expect((fixture.nativeElement as HTMLElement).querySelector('.job-form-page__managed')).toBeNull();
    });

    it('defaults missing optional fields to blank/null', () => {
      const { c } = setup('j1');
      expect(c.form.getRawValue()).toMatchObject({
        description: '',
        location: '',
        compensationMin: null,
        compensationCurrency: '',
        compensationPeriod: '',
      });
    });

    it('flags a load error', () => {
      get.mockReturnValue(throwError(() => ({ status: 404 })));
      const { c } = setup('j1');
      expect(c.loadError()).toBe(true);
      expect(c.loading()).toBe(false);
    });

    it('updates without pipeline/confidential and returns to the list', () => {
      update.mockReturnValue(of(job()));
      const { c, navigate } = setup('j1');
      c.save();
      expect(update).toHaveBeenCalledWith('j1', {
        title: 'Engineer',
        description: null,
        location: null,
        color: null,
        compensationMin: null,
        compensationMax: null,
        compensationCurrency: null,
        compensationPeriod: null,
      });
      expect(create).not.toHaveBeenCalled();
      expect(toast.success).toHaveBeenCalledWith('Job updated.');
      expect(navigate).toHaveBeenCalledWith(['/jobs']);
    });

    it('loads the job colour into the form, ignoring a value that is not a palette key', () => {
      get.mockReturnValue(of(job({ color: 'teal' })));
      expect(setup('j1').c.form.getRawValue().color).toBe('teal');
      TestBed.resetTestingModule();
      get.mockReturnValue(of(job({ color: '#ff0000' })));
      expect(setup('j1').c.form.getRawValue().color).toBe('');
    });

    it('sends the chosen colour on update, and null when none is chosen', () => {
      update.mockReturnValue(of(job()));
      const { c } = setup('j1');
      c.form.patchValue({ color: 'rose' });
      c.save();
      expect(update.mock.calls[0][1]).toMatchObject({ color: 'rose' });
      c.form.patchValue({ color: '' });
      c.save();
      expect(update.mock.calls[1][1]).toMatchObject({ color: null });
    });

    it('sends the chosen colour on create', () => {
      create.mockReturnValue(of(job()));
      const { c } = setup(null);
      c.form.patchValue({ title: 'Engineer', color: 'violet' });
      c.save();
      expect(create.mock.calls[0][0]).toMatchObject({ color: 'violet' });
    });

    it('picking a swatch in the form sets the colour, and a managed job cannot change it', () => {
      const { c, fixture } = setup(null);
      fixture.detectChanges();
      const el = fixture.nativeElement as HTMLElement;
      (el.querySelector('button[aria-label="Card colour: Cyan"]') as HTMLButtonElement).click();
      expect(c.form.controls.color.value).toBe('cyan');
      (el.querySelector('button[aria-label="Card colour: none"]') as HTMLButtonElement).click();
      expect(c.form.controls.color.value).toBe('');
      TestBed.resetTestingModule();
      get.mockReturnValue(of(job({ integrationClientId: 'c1', integrationClientName: 'X', color: 'teal' })));
      const managed = setup('j1');
      managed.fixture.detectChanges();
      const swatch = (managed.fixture.nativeElement as HTMLElement).querySelector('button[aria-label="Card colour: Cyan"]') as HTMLButtonElement;
      expect(swatch.disabled).toBe(true);
    });

    it('toasts when the update fails', () => {
      update.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 500 })));
      const { c, navigate } = setup('j1');
      c.save();
      expect(toast.error).toHaveBeenCalledWith("Couldn't save the job. Please try again.");
      expect(navigate).not.toHaveBeenCalled();
      expect(c.saving()).toBe(false);
    });
  });

  describe('facility (Chunk 57a)', () => {
    const facility = { id: 'f1', name: 'Mercy North', clientId: 'c1', clientName: 'Mercy Health' } as never;

    it('creates a job at the picked facility', () => {
      create.mockReturnValue(of(job({ id: 'new1' })));
      const { c } = setup(null);
      c.form.patchValue({ title: 'Engineer' });
      c.onFacilityPicked(facility);
      c.save();
      expect(create).toHaveBeenCalledWith(expect.objectContaining({ facilityId: 'f1' }));
    });

    it('sends no facility when none is picked', () => {
      create.mockReturnValue(of(job({ id: 'new1' })));
      const { c } = setup(null);
      c.form.patchValue({ title: 'Engineer' });
      c.save();
      expect(create.mock.calls[0][0]).not.toHaveProperty('facilityId');
    });

    it('shows the job\'s facility when editing and sends nothing when it is unchanged', () => {
      get.mockReturnValue(of(job({ facilityId: 'f1', facility: 'Mercy North', clientName: 'Mercy Health' })));
      update.mockReturnValue(of(job()));
      const { c } = setup('j1');
      expect(c.facilityId()).toBe('f1');
      expect(c.facilityName()).toBe('Mercy North');
      c.save();
      const sent = update.mock.calls[0][1] as Record<string, unknown>;
      expect(sent).not.toHaveProperty('facilityId');
      expect(sent).not.toHaveProperty('clearFacility');
    });

    it('sends the new facility when it is changed while editing', () => {
      get.mockReturnValue(of(job({ facilityId: 'f1' })));
      update.mockReturnValue(of(job()));
      const { c } = setup('j1');
      c.onFacilityPicked({ id: 'f2', name: 'Mercy South', clientId: 'c1', clientName: 'Mercy Health' } as never);
      c.save();
      expect(update.mock.calls[0][1]).toEqual(expect.objectContaining({ facilityId: 'f2' }));
    });

    it('asks to clear the facility when a linked one is removed', () => {
      get.mockReturnValue(of(job({ facilityId: 'f1' })));
      update.mockReturnValue(of(job()));
      const { c } = setup('j1');
      c.onFacilityPicked(null);
      c.save();
      expect(update.mock.calls[0][1]).toEqual(expect.objectContaining({ clearFacility: true }));
    });

    it('leaves a job that has only the older text facility alone', () => {
      get.mockReturnValue(of(job({ facility: 'Old General' })));
      update.mockReturnValue(of(job()));
      const { c } = setup('j1');
      expect(c.facilityName()).toBe('Old General');
      c.save();
      const sent = update.mock.calls[0][1] as Record<string, unknown>;
      expect(sent).not.toHaveProperty('facilityId');
      expect(sent).not.toHaveProperty('clearFacility');
    });
  });
});
