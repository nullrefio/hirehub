import { HttpErrorResponse } from '@angular/common/http';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { NEVER, Observable, of, throwError } from 'rxjs';
import { CompensationPeriodConstants } from '../../../api/models/compensation-period-constants';
import { JobRoleConstants } from '../../../api/models/job-role-constants';
import { AuthService } from '../../../core/auth/auth.service';
import { CurrentUser, Permission } from '../../../core/auth/auth.models';
import { JobKickoff } from '../../../shared/models/job-kickoff';
import { JobPostingSnapshot } from '../../../shared/models/job-posting-snapshot';
import { JobRoleActor } from '../../../shared/models/job-role-actor';
import { Scorecard, ScorecardAttribute, ScorecardCategory } from '../../../shared/models/scorecard';
import { ToastService } from '../../../shared/notifications/toast.service';
import { JobKickoffService } from '../../../shared/services/job-kickoff.service';
import { JobRoleActorService } from '../../../shared/services/job-role-actor.service';
import { JobService } from '../../../shared/services/job.service';
import { ScorecardService } from '../../../shared/services/scorecard.service';
import { TicketLookupService } from '../../../shared/services/ticket-lookup.service';
import { JobScorecardComponent } from './job-scorecard';
import { ConfirmService } from '../../../shared/services/confirm.service';

const attr = (id: string, name = 'A' + id): ScorecardAttribute => ({
  id,
  scorecardCategoryId: 'cat1',
  name,
  displayOrder: 0,
});
const cat = (id: string, attrs: ScorecardAttribute[] = [], name = 'C' + id): ScorecardCategory => ({
  id,
  scorecardId: 'sc1',
  name,
  displayOrder: 0,
  attributes: attrs,
});
const scorecard = (cats: ScorecardCategory[] = []): Scorecard => ({
  id: 'sc1',
  jobId: 'j1',
  name: 'Eng scorecard',
  categories: cats,
});
const kickoff = (over: Partial<JobKickoff> = {}): JobKickoff => ({
  id: 'k1',
  jobId: 'j1',
  objectives: 'obj',
  qualifications: 'qual',
  isFullySignedOff: false,
  ...over,
});
const snap = (over: Partial<JobPostingSnapshot> = {}): JobPostingSnapshot => ({
  id: 's',
  jobId: 'j1',
  capturedAt: '2026-01-01T00:00:00Z',
  title: 'T',
  ...over,
});
const notFound = () => throwError(() => new HttpErrorResponse({ status: 404 }));
const serverError = () => throwError(() => new HttpErrorResponse({ status: 500 }));

describe('JobScorecardComponent', () => {
  const confirmSvc = { confirmDelete: vi.fn().mockResolvedValue(true), confirm: vi.fn().mockResolvedValue(true) };
  const sc = {
    get: vi.fn<(id: string) => Observable<Scorecard>>(),
    create: vi.fn<(id: string, p: unknown) => Observable<Scorecard>>(),
    addCategory: vi.fn<(id: string, p: unknown) => Observable<ScorecardCategory>>(),
    updateCategory: vi.fn<(id: string, cid: string, p: unknown) => Observable<ScorecardCategory>>(),
    deleteCategory: vi.fn<(id: string, cid: string) => Observable<void>>(),
    addAttribute: vi.fn<(id: string, cid: string, p: unknown) => Observable<ScorecardAttribute>>(),
    updateAttribute: vi.fn<(id: string, aid: string, p: unknown) => Observable<ScorecardAttribute>>(),
    deleteAttribute: vi.fn<(id: string, aid: string) => Observable<void>>(),
  };
  const ko = {
    get: vi.fn<(id: string) => Observable<JobKickoff>>(),
    create: vi.fn<(id: string, p: unknown) => Observable<JobKickoff>>(),
    update: vi.fn<(id: string, p: unknown) => Observable<JobKickoff>>(),
    signAsHiringManager: vi.fn<(id: string) => Observable<JobKickoff>>(),
    signAsRecruiter: vi.fn<(id: string) => Observable<JobKickoff>>(),
    signAsCoordinator: vi.fn<(id: string) => Observable<JobKickoff>>(),
  };
  const actors = vi.fn<(id: string) => Observable<JobRoleActor[]>>();
  const history = vi.fn<(id: string) => Observable<JobPostingSnapshot[]>>();
  const userName = vi.fn<(id: string) => string | undefined>();
  const toast = { success: vi.fn(), error: vi.fn() };
  const currentUser = signal<CurrentUser | null>(null);

  function create() {
    TestBed.configureTestingModule({
      imports: [JobScorecardComponent],
      providers: [
        { provide: ConfirmService, useValue: confirmSvc },
        provideRouter([]),
        { provide: ActivatedRoute, useValue: { snapshot: { paramMap: convertToParamMap({ id: 'j1' }) } } },
        { provide: ScorecardService, useValue: sc },
        { provide: JobKickoffService, useValue: ko },
        { provide: JobRoleActorService, useValue: { list: actors } },
        { provide: JobService, useValue: { getPostingHistory: history } },
        { provide: TicketLookupService, useValue: { ensureLoaded: () => of(undefined), userName } },
        { provide: ToastService, useValue: toast },
        {
          provide: AuthService,
          useValue: { hasPermission: (p: Permission) => p === Permission.ManageJobs, currentUser },
        },
      ],
    });
    const fixture = TestBed.createComponent(JobScorecardComponent);
    fixture.detectChanges();
    return { c: fixture.componentInstance, fixture };
  }

  beforeEach(() => {
    [...Object.values(sc), ...Object.values(ko), actors, history, userName, toast.success, toast.error].forEach(
      (f) => f.mockReset(),
    );
    sc.get.mockReturnValue(of(scorecard()));
    ko.get.mockReturnValue(of(kickoff()));
    actors.mockReturnValue(of([]));
    history.mockReturnValue(of([]));
    currentUser.set(null);
  });

  describe('initial load', () => {
    it('shows a skeleton for each of the three sections while it loads', () => {
      sc.get.mockReturnValue(NEVER);
      ko.get.mockReturnValue(NEVER);
      history.mockReturnValue(NEVER);
      const { c, fixture } = create();
      const el = fixture.nativeElement as HTMLElement;
      expect(c.loading() && c.kickoffLoading() && c.postingHistoryLoading()).toBe(true);
      const labels = Array.from(el.querySelectorAll('[aria-busy="true"]')).map((n) => n.getAttribute('aria-label'));
      expect(labels).toEqual(['Loading kickoff', 'Loading posting history', 'Loading scorecard']);
      expect(el.textContent).not.toContain('Loading…');
      expect(el.textContent).not.toContain("doesn't have a");
    });

    it('loads scorecard, kickoff, posting history and actors for the route job', () => {
      const { c } = create();
      expect(sc.get).toHaveBeenCalledWith('j1');
      expect(ko.get).toHaveBeenCalledWith('j1');
      expect(history).toHaveBeenCalledWith('j1');
      expect(actors).toHaveBeenCalledWith('j1');
      expect(c.scorecard()?.name).toBe('Eng scorecard');
      expect(c.loading()).toBe(false);
      expect(c.kickoffLoading()).toBe(false);
      expect(c.postingHistoryLoading()).toBe(false);
    });

    it('treats a scorecard 404 as "no scorecard yet", not an error', () => {
      sc.get.mockReturnValue(notFound());
      const { c } = create();
      expect(c.noScorecard()).toBe(true);
      expect(c.loadError()).toBe(false);
      expect(c.loading()).toBe(false);
    });

    it('treats other scorecard failures as a load error', () => {
      sc.get.mockReturnValue(serverError());
      const { c } = create();
      expect(c.loadError()).toBe(true);
      expect(c.noScorecard()).toBe(false);
    });

    it('treats a kickoff 404 as absent and other failures as errors, independent of the scorecard', () => {
      ko.get.mockReturnValue(notFound());
      const a = create().c;
      expect(a.noKickoff()).toBe(true);
      expect(a.kickoffLoadError()).toBe(false);
      expect(a.scorecard()).not.toBeNull();

      TestBed.resetTestingModule();
      ko.get.mockReturnValue(serverError());
      const b = create().c;
      expect(b.kickoffLoadError()).toBe(true);
      expect(b.noKickoff()).toBe(false);
    });

    it('flags a posting history failure without affecting other sections', () => {
      history.mockReturnValue(serverError());
      const { c } = create();
      expect(c.postingHistoryLoadError()).toBe(true);
      expect(c.postingHistoryLoading()).toBe(false);
      expect(c.scorecard()).not.toBeNull();
    });

    it('degrades to no role actors when that fetch fails', () => {
      actors.mockReturnValue(serverError());
      expect(create().c.jobRoleActors()).toEqual([]);
    });
  });

  describe('create scorecard', () => {
    beforeEach(() => sc.get.mockReturnValue(notFound()));

    it('shows and cancels the create form', () => {
      const { c } = create();
      c.createForm.setValue({ name: 'old' });
      c.startCreateScorecard();
      expect(c.creatingScorecard()).toBe(true);
      expect(c.createForm.getRawValue().name).toBe('');
      c.cancelCreateScorecard();
      expect(c.creatingScorecard()).toBe(false);
    });

    it('requires a name', () => {
      const { c } = create();
      c.submitCreateScorecard();
      expect(sc.create).not.toHaveBeenCalled();
      expect(c.createForm.controls.name.touched).toBe(true);
    });

    it('ignores a second submit while the first create is in flight', () => {
      sc.create.mockReturnValue(NEVER);
      const { c } = create();
      c.startCreateScorecard();
      c.createForm.setValue({ name: 'New' });
      c.submitCreateScorecard();
      c.submitCreateScorecard();
      expect(sc.create).toHaveBeenCalledTimes(1);
      expect(c.savingScorecard()).toBe(true);
    });

    it('creates and switches to the catalog', () => {
      sc.create.mockReturnValue(of(scorecard()));
      const { c } = create();
      c.startCreateScorecard();
      c.createForm.setValue({ name: 'New' });
      c.submitCreateScorecard();
      expect(sc.create).toHaveBeenCalledWith('j1', { name: 'New' });
      expect(c.scorecard()).not.toBeNull();
      expect(c.noScorecard()).toBe(false);
      expect(c.creatingScorecard()).toBe(false);
      expect(toast.success).toHaveBeenCalledWith('Scorecard created.');
    });

    it('toasts on failure', () => {
      sc.create.mockReturnValue(serverError());
      const { c } = create();
      c.createForm.setValue({ name: 'New' });
      c.submitCreateScorecard();
      expect(toast.error).toHaveBeenCalledWith("Couldn't create scorecard. Please try again.");
      expect(c.noScorecard()).toBe(true);
    });
  });

  describe('categories', () => {
    it('atCategoryLimit trips at 4 categories', () => {
      sc.get.mockReturnValue(of(scorecard([cat('1'), cat('2'), cat('3')])));
      const { c } = create();
      expect(c.atCategoryLimit()).toBe(false);
      c.scorecard.set(scorecard([cat('1'), cat('2'), cat('3'), cat('4')]));
      expect(c.atCategoryLimit()).toBe(true);
    });

    it('startCreateCategory defaults displayOrder to the current count', () => {
      sc.get.mockReturnValue(of(scorecard([cat('1'), cat('2')])));
      const { c } = create();
      c.startCreateCategory();
      expect(c.showCategoryForm()).toBe(true);
      expect(c.editingCategoryId()).toBeNull();
      expect(c.categoryForm.getRawValue()).toEqual({ name: '', displayOrder: 2 });
    });

    it('requires a category name', () => {
      const { c } = create();
      c.startCreateCategory();
      c.submitCategory();
      expect(sc.addCategory).not.toHaveBeenCalled();
      expect(c.categoryForm.controls.name.touched).toBe(true);
    });

    it('ignores a second category submit while the first is in flight', () => {
      sc.addCategory.mockReturnValue(NEVER);
      const { c } = create();
      c.startCreateCategory();
      c.categoryForm.patchValue({ name: 'Skills' });
      c.submitCategory();
      c.submitCategory();
      expect(sc.addCategory).toHaveBeenCalledTimes(1);
    });

    it('adds a category and closes the form', () => {
      sc.addCategory.mockReturnValue(of(cat('9')));
      const { c } = create();
      c.startCreateCategory();
      c.categoryForm.patchValue({ name: 'Skills' });
      c.submitCategory();
      expect(sc.addCategory).toHaveBeenCalledWith('j1', { name: 'Skills', displayOrder: 0 });
      expect(c.scorecard()?.categories.map((x) => x.id)).toEqual(['9']);
      expect(c.showCategoryForm()).toBe(false);
      expect(toast.success).toHaveBeenCalledWith('Category added.');
    });

    it('toasts and keeps the form open when adding fails', () => {
      sc.addCategory.mockReturnValue(serverError());
      const { c } = create();
      c.startCreateCategory();
      c.categoryForm.patchValue({ name: 'Skills' });
      c.submitCategory();
      expect(toast.error).toHaveBeenCalledWith("Couldn't add category. Please try again.");
      expect(c.showCategoryForm()).toBe(true);
    });

    it('edits a category, preserving its existing attributes', () => {
      sc.get.mockReturnValue(of(scorecard([cat('1', [attr('a1')], 'Old')])));
      sc.updateCategory.mockReturnValue(of({ ...cat('1', [], 'New'), attributes: [] }));
      const { c } = create();
      c.startEditCategory(c.scorecard()!.categories[0]);
      expect(c.editingCategoryId()).toBe('1');
      expect(c.categoryForm.getRawValue().name).toBe('Old');
      c.categoryForm.patchValue({ name: 'New' });
      c.submitCategory();
      expect(sc.updateCategory).toHaveBeenCalledWith('j1', '1', { name: 'New', displayOrder: 0 });
      const updated = c.scorecard()!.categories[0];
      expect(updated.name).toBe('New');
      expect(updated.attributes.map((a) => a.id)).toEqual(['a1']);
      expect(c.showCategoryForm()).toBe(false);
      expect(c.editingCategoryId()).toBeNull();
      expect(toast.success).toHaveBeenCalledWith('Category updated.');
    });

    it('toasts when updating fails', () => {
      sc.get.mockReturnValue(of(scorecard([cat('1')])));
      sc.updateCategory.mockReturnValue(serverError());
      const { c } = create();
      c.startEditCategory(c.scorecard()!.categories[0]);
      c.categoryForm.patchValue({ name: 'X' });
      c.submitCategory();
      expect(toast.error).toHaveBeenCalledWith("Couldn't update category. Please try again.");
    });

    it('cancelCategoryForm resets edit state', () => {
      const { c } = create();
      c.startCreateCategory();
      c.cancelCategoryForm();
      expect(c.showCategoryForm()).toBe(false);
    });

    it('deletes a category', async () => {
      sc.get.mockReturnValue(of(scorecard([cat('1'), cat('2')])));
      sc.deleteCategory.mockReturnValue(of(undefined));
      const { c } = create();
      await c.deleteCategory(c.scorecard()!.categories[0]);
      expect(sc.deleteCategory).toHaveBeenCalledWith('j1', '1');
      expect(c.scorecard()?.categories.map((x) => x.id)).toEqual(['2']);
      expect(toast.success).toHaveBeenCalledWith('Deleted "C1".');
    });

    it('explains a failed delete, keeping the category', async () => {
      sc.get.mockReturnValue(of(scorecard([cat('1')])));
      sc.deleteCategory.mockReturnValue(serverError());
      const { c } = create();
      await c.deleteCategory(c.scorecard()!.categories[0]);
      expect(toast.error).toHaveBeenCalledWith(
        `Couldn't delete "C1". It may already have interviewer ratings against it.`,
      );
      expect(c.scorecard()?.categories.length).toBe(1);
    });
  });

  describe('attributes', () => {
    const withCategory = () => {
      sc.get.mockReturnValue(of(scorecard([cat('cat1', [attr('a1'), attr('a2')])])));
      const r = create();
      return { ...r, category: r.c.scorecard()!.categories[0] };
    };

    it('atAttributeLimit trips at 6 attributes', () => {
      const { c } = create();
      const five = cat('x', Array.from({ length: 5 }, (_, i) => attr(String(i))));
      const six = cat('x', Array.from({ length: 6 }, (_, i) => attr(String(i))));
      expect(c.atAttributeLimit(five)).toBe(false);
      expect(c.atAttributeLimit(six)).toBe(true);
    });

    it('startCreateAttribute scopes the form to the category with next displayOrder', () => {
      const { c, category } = withCategory();
      c.startCreateAttribute(category);
      expect(c.activeAttributeCategoryId()).toBe('cat1');
      expect(c.editingAttributeId()).toBeNull();
      expect(c.attributeForm.getRawValue()).toEqual({ name: '', displayOrder: 2 });
    });

    it('requires an attribute name', () => {
      const { c, category } = withCategory();
      c.startCreateAttribute(category);
      c.submitAttribute(category);
      expect(sc.addAttribute).not.toHaveBeenCalled();
    });

    it('adds an attribute to only the target category', () => {
      sc.addAttribute.mockReturnValue(of(attr('a3')));
      const { c, category } = withCategory();
      c.startCreateAttribute(category);
      c.attributeForm.patchValue({ name: 'New' });
      c.submitAttribute(category);
      expect(sc.addAttribute).toHaveBeenCalledWith('j1', 'cat1', { name: 'New', displayOrder: 2 });
      expect(c.scorecard()!.categories[0].attributes.map((a) => a.id)).toEqual(['a1', 'a2', 'a3']);
      expect(c.activeAttributeCategoryId()).toBeNull();
      expect(toast.success).toHaveBeenCalledWith('Attribute added.');
    });

    it('toasts when adding an attribute fails', () => {
      sc.addAttribute.mockReturnValue(serverError());
      const { c, category } = withCategory();
      c.startCreateAttribute(category);
      c.attributeForm.patchValue({ name: 'New' });
      c.submitAttribute(category);
      expect(toast.error).toHaveBeenCalledWith("Couldn't add attribute. Please try again.");
    });

    it('edits an attribute in place', () => {
      sc.updateAttribute.mockReturnValue(of({ ...attr('a1'), name: 'Renamed' }));
      const { c, category } = withCategory();
      c.startEditAttribute(category, category.attributes[0]);
      expect(c.editingAttributeId()).toBe('a1');
      expect(c.attributeForm.getRawValue().name).toBe('Aa1');
      c.attributeForm.patchValue({ name: 'Renamed' });
      c.submitAttribute(category);
      expect(sc.updateAttribute).toHaveBeenCalledWith('j1', 'a1', { name: 'Renamed', displayOrder: 0 });
      expect(c.scorecard()!.categories[0].attributes.map((a) => a.name)).toEqual(['Renamed', 'Aa2']);
      expect(toast.success).toHaveBeenCalledWith('Attribute updated.');
    });

    it('toasts when updating an attribute fails', () => {
      sc.updateAttribute.mockReturnValue(serverError());
      const { c, category } = withCategory();
      c.startEditAttribute(category, category.attributes[0]);
      c.submitAttribute(category);
      expect(toast.error).toHaveBeenCalledWith("Couldn't update attribute. Please try again.");
    });

    it('deletes an attribute, or explains the failure', async () => {
      sc.deleteAttribute.mockReturnValueOnce(of(undefined));
      const { c, category } = withCategory();
      await c.deleteAttribute(category, category.attributes[0]);
      expect(sc.deleteAttribute).toHaveBeenCalledWith('j1', 'a1');
      expect(c.scorecard()!.categories[0].attributes.map((a) => a.id)).toEqual(['a2']);
      expect(toast.success).toHaveBeenCalledWith('Deleted "Aa1".');

      sc.deleteAttribute.mockReturnValueOnce(serverError());
      await c.deleteAttribute(category, category.attributes[1]);
      expect(toast.error).toHaveBeenCalledWith(
        `Couldn't delete "Aa2". It may already have interviewer ratings against it.`,
      );
      expect(c.scorecard()!.categories[0].attributes.length).toBe(1);
    });

    it('cancelAttributeForm clears the active form', () => {
      const { c, category } = withCategory();
      c.startEditAttribute(category, category.attributes[0]);
      c.cancelAttributeForm();
      expect(c.activeAttributeCategoryId()).toBeNull();
      expect(c.editingAttributeId()).toBeNull();
    });
  });

  describe('kickoff create/edit', () => {
    it('creates a kickoff when none exists', () => {
      ko.get.mockReturnValue(notFound());
      ko.create.mockReturnValue(of(kickoff()));
      const { c } = create();
      c.startCreateKickoff();
      expect(c.creatingKickoff()).toBe(true);
      c.kickoffForm.setValue({ objectives: 'o', qualifications: 'q' });
      c.submitCreateKickoff();
      expect(ko.create).toHaveBeenCalledWith('j1', { objectives: 'o', qualifications: 'q' });
      expect(c.kickoff()).not.toBeNull();
      expect(c.noKickoff()).toBe(false);
      expect(c.creatingKickoff()).toBe(false);
      expect(toast.success).toHaveBeenCalledWith('Kickoff created.');
    });

    it('requires both kickoff fields', () => {
      ko.get.mockReturnValue(notFound());
      const { c } = create();
      c.kickoffForm.setValue({ objectives: 'o', qualifications: '' });
      c.submitCreateKickoff();
      expect(ko.create).not.toHaveBeenCalled();
      c.submitEditKickoff();
      expect(ko.update).not.toHaveBeenCalled();
    });

    it('toasts when kickoff creation fails', () => {
      ko.get.mockReturnValue(notFound());
      ko.create.mockReturnValue(serverError());
      const { c } = create();
      c.kickoffForm.setValue({ objectives: 'o', qualifications: 'q' });
      c.submitCreateKickoff();
      expect(toast.error).toHaveBeenCalledWith("Couldn't create kickoff. Please try again.");
      expect(c.noKickoff()).toBe(true);
    });

    it('cancelCreateKickoff hides the form', () => {
      const { c } = create();
      c.startCreateKickoff();
      c.cancelCreateKickoff();
      expect(c.creatingKickoff()).toBe(false);
    });

    it('edits an existing kickoff prefilled from current values', () => {
      ko.update.mockReturnValue(of(kickoff({ objectives: 'new' })));
      const { c } = create();
      c.startEditKickoff();
      expect(c.editingKickoff()).toBe(true);
      expect(c.kickoffForm.getRawValue()).toEqual({ objectives: 'obj', qualifications: 'qual' });
      c.kickoffForm.patchValue({ objectives: 'new' });
      c.submitEditKickoff();
      expect(ko.update).toHaveBeenCalledWith('j1', { objectives: 'new', qualifications: 'qual' });
      expect(c.kickoff()?.objectives).toBe('new');
      expect(c.editingKickoff()).toBe(false);
      expect(toast.success).toHaveBeenCalledWith('Kickoff updated.');
    });

    it('startEditKickoff is a no-op without a kickoff', () => {
      ko.get.mockReturnValue(notFound());
      const { c } = create();
      c.startEditKickoff();
      expect(c.editingKickoff()).toBe(false);
    });

    it('toasts when the kickoff update fails, and cancel closes the editor', () => {
      ko.update.mockReturnValue(serverError());
      const { c } = create();
      c.startEditKickoff();
      c.submitEditKickoff();
      expect(toast.error).toHaveBeenCalledWith("Couldn't update kickoff. Please try again.");
      expect(c.editingKickoff()).toBe(true);
      c.cancelEditKickoff();
      expect(c.editingKickoff()).toBe(false);
    });
  });

  describe('sign-off', () => {
    const actor = (jobRole: JobRoleConstants, userId: string): JobRoleActor => ({
      id: 'x',
      jobId: 'j1',
      jobRole,
      userId,
    });

    it('signedOffCount counts filled approval slots', () => {
      const { c } = create();
      expect(c.signedOffCount()).toBe(0);
      c.kickoff.set(kickoff({ hiringManagerApprovedAt: 'd', coordinatorApprovedAt: 'd' }));
      expect(c.signedOffCount()).toBe(2);
      c.kickoff.set(null);
      expect(c.signedOffCount()).toBe(0);
    });

    it('signerName falls back to the raw id and blank for no id', () => {
      userName.mockImplementation((id) => (id === 'u1' ? 'Uma' : undefined));
      const { c } = create();
      expect(c.signerName('u1')).toBe('Uma');
      expect(c.signerName('u2')).toBe('u2');
      expect(c.signerName(null)).toBe('');
      expect(c.signerName(undefined)).toBe('');
    });

    it('canSign requires the caller to hold that exact role on this job', () => {
      actors.mockReturnValue(of([actor(JobRoleConstants.Recruiter, 'me'), actor(JobRoleConstants.Coordinator, 'other')]));
      const { c } = create();
      expect(c.canSign(JobRoleConstants.Recruiter)).toBe(false);
      currentUser.set({ userId: 'me' } as CurrentUser);
      expect(c.canSign(JobRoleConstants.Recruiter)).toBe(true);
      expect(c.canSign(JobRoleConstants.Coordinator)).toBe(false);
      expect(c.canSign(JobRoleConstants.HiringManager)).toBe(false);
    });

    it('signTooltip is empty only when the caller can sign', () => {
      actors.mockReturnValue(of([actor(JobRoleConstants.Recruiter, 'me')]));
      const { c } = create();
      currentUser.set({ userId: 'me' } as CurrentUser);
      expect(c.signTooltip(JobRoleConstants.Recruiter)).toBe('');
      expect(c.signTooltip(JobRoleConstants.Coordinator)).toBe("You don't hold this role on this job");
    });

    it.each([
      ['signAsHiringManager', 'signAsHiringManager', 'Hiring Manager'],
      ['signAsRecruiter', 'signAsRecruiter', 'Recruiter'],
      ['signAsCoordinator', 'signAsCoordinator', 'Coordinator'],
    ] as const)('%s calls the service and updates the kickoff', (method, svcMethod, label) => {
      ko[svcMethod].mockReturnValue(of(kickoff({ isFullySignedOff: true })));
      const { c } = create();
      c[method]();
      expect(ko[svcMethod]).toHaveBeenCalledWith('j1');
      expect(c.kickoff()?.isFullySignedOff).toBe(true);
      expect(c.signingRole()).toBeNull();
      expect(toast.success).toHaveBeenCalledWith(`Signed as ${label}.`);
    });

    it('toasts and releases the lock when signing fails', () => {
      ko.signAsRecruiter.mockReturnValue(
        throwError(() => new HttpErrorResponse({ status: 403, error: { message: 'Not your role' } })),
      );
      const { c } = create();
      c.signAsRecruiter();
      expect(toast.error).toHaveBeenCalledWith('Not your role');
      expect(c.signingRole()).toBeNull();
    });

    it('uses a role-specific fallback message', () => {
      ko.signAsCoordinator.mockReturnValue(serverError());
      const { c } = create();
      c.signAsCoordinator();
      expect(toast.error).toHaveBeenCalledWith("Couldn't sign as Coordinator. Please try again.");
    });

    it('ignores a second sign while one is in flight', () => {
      const { c } = create();
      c.signingRole.set(JobRoleConstants.Recruiter);
      ko.signAsHiringManager.mockReturnValue(of(kickoff()));
      c.signAsHiringManager();
      expect(c.signingRole()).toBe(JobRoleConstants.Recruiter);
      expect(toast.success).not.toHaveBeenCalled();
    });
  });

  describe('posting history helpers', () => {
    it('sortedPostingHistory is newest first and does not mutate the source', () => {
      history.mockReturnValue(
        of([
          snap({ id: 'old', capturedAt: '2026-01-01T00:00:00Z' }),
          snap({ id: 'new', capturedAt: '2026-03-01T00:00:00Z' }),
          snap({ id: 'mid', capturedAt: '2026-02-01T00:00:00Z' }),
        ]),
      );
      const { c } = create();
      expect(c.sortedPostingHistory().map((s) => s.id)).toEqual(['new', 'mid', 'old']);
      expect(c.postingHistory().map((s) => s.id)).toEqual(['old', 'new', 'mid']);
    });

    it('formatCompensation renders an em dash when there is no range', () => {
      const { c } = create();
      expect(c.formatCompensation(snap())).toBe('—');
      expect(c.formatCompensation(snap({ compensationCurrency: 'USD' }))).toBe('—');
    });

    it('formatCompensation renders range, currency and period', () => {
      const { c } = create();
      const out = c.formatCompensation(
        snap({
          compensationMin: 80000,
          compensationMax: 100000,
          compensationCurrency: 'USD',
          compensationPeriod: CompensationPeriodConstants.Annual,
        }),
      );
      expect(out).toBe(`${(80000).toLocaleString()}–${(100000).toLocaleString()} USD / Annual`);
    });

    it('formatCompensation handles a single bound and omits missing currency/period', () => {
      const { c } = create();
      expect(c.formatCompensation(snap({ compensationMin: 50 }))).toBe('50');
      expect(c.formatCompensation(snap({ compensationMax: 60, compensationCurrency: 'EUR' }))).toBe('60 EUR');
    });
  });
});
