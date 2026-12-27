import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap, provideRouter } from '@angular/router';
import { NEVER, Observable, Subject, of, throwError } from 'rxjs';
import {
  Candidate,
  CandidateNote,
  CandidateResumeUploadResult,
  CandidateTimelineEvent,
} from '../../../shared/models/candidate';
import { Permission } from '../../../core/auth/auth.models';
import { AuthService } from '../../../core/auth/auth.service';
import { ToastService } from '../../../shared/notifications/toast.service';
import { CandidateService } from '../candidate.service';
import { CandidateCredentialService } from '../candidate-credential.service';
import { CandidateProfileComponent } from './candidate-profile';
import { ConfirmService } from '../../../shared/services/confirm.service';

const candidate = (over: Partial<Candidate> = {}): Candidate => ({
  id: 'c1',
  firstName: 'Ann',
  lastName: 'Lee',
  email: 'ann@old.io',
  phone: '111',
  source: 'Referral',
  resumeUrl: 'r',
  resumeFileName: 'ann.pdf',
  tags: ['a'],
  hasHomePoint: false,
  ...over,
});

const note = (id: string): CandidateNote => ({
  id,
  candidateId: 'c1',
  authorUserId: 'u1',
  body: 'body-' + id,
  createdTimestamp: '2026-01-01T00:00:00Z',
});

describe('CandidateProfileComponent', () => {
  const confirmSvc = { confirmDelete: vi.fn().mockResolvedValue(true), confirm: vi.fn().mockResolvedValue(true) };
  const svc = {
    get: vi.fn<(id: string) => Observable<Candidate>>(),
    getNotes: vi.fn<(id: string) => Observable<CandidateNote[]>>(),
    getTimeline: vi.fn<(id: string) => Observable<CandidateTimelineEvent[]>>(),
    addNote: vi.fn<(id: string, b: string) => Observable<CandidateNote>>(),
    addTag: vi.fn<(id: string, t: string) => Observable<Candidate>>(),
    removeTag: vi.fn<(id: string, t: string) => Observable<Candidate>>(),
    uploadResume: vi.fn<(id: string, f: File) => Observable<CandidateResumeUploadResult>>(),
    downloadResume: vi.fn<(id: string) => Observable<Blob>>(),
    update: vi.fn<(id: string, p: unknown) => Observable<Candidate>>(),
    setHomeLocation: vi.fn<(id: string, p: unknown) => Observable<Candidate>>(),
  };
  let canEdit = true;
  const credSvc = {
    list: vi.fn(() => of([])),
    file: vi.fn(),
    verify: vi.fn(),
    reject: vi.fn(),
    licenceStates: vi.fn(() => of({ asOf: '2026-10-03', candidateId: 'c1', compactListSource: 'https://www.nursecompact.com/', compactListVerified: false, compactListWrittenOn: '2026-10-03', states: [] })),
  };
  const toast = { success: vi.fn(), error: vi.fn() };

  let lastFixture: ComponentFixture<CandidateProfileComponent>;

  function create() {
    TestBed.configureTestingModule({
      imports: [CandidateProfileComponent],
      providers: [
        { provide: ConfirmService, useValue: confirmSvc },
        provideRouter([]),
        { provide: ActivatedRoute, useValue: { snapshot: { paramMap: convertToParamMap({ id: 'c1' }) } } },
        { provide: CandidateService, useValue: svc },
        { provide: CandidateCredentialService, useValue: credSvc },
        { provide: ToastService, useValue: toast },
        { provide: AuthService, useValue: { hasPermission: (p: Permission) => canEdit && p === Permission.EditCandidates, currentUser: () => null } },
      ],
    });
    const fixture = TestBed.createComponent(CandidateProfileComponent);
    lastFixture = fixture;
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  beforeEach(() => {
    Object.values(svc).forEach((f) => f.mockReset());
    toast.success.mockReset();
    toast.error.mockReset();
    canEdit = true;
    svc.get.mockReturnValue(of(candidate()));
    svc.getNotes.mockReturnValue(of([]));
    svc.getTimeline.mockReturnValue(of([]));
  });

  describe('loading', () => {
    it('shows a profile skeleton (not text) while the candidate loads', () => {
      svc.get.mockReturnValue(NEVER);
      create();
      const el = lastFixture.nativeElement as HTMLElement;
      expect(el.querySelector('[aria-busy="true"][aria-label="Loading candidate"] app-skeleton')).not.toBeNull();
      expect(el.textContent).not.toContain('Loading…');
      expect(el.textContent).not.toContain('Candidate not found.');
    });

    it('shows notes and timeline skeletons independently until they settle', () => {
      svc.getNotes.mockReturnValue(NEVER);
      svc.getTimeline.mockReturnValue(NEVER);
      const c = create();
      const el = lastFixture.nativeElement as HTMLElement;
      expect(c.notesLoading()).toBe(true);
      // Notes and timeline are separate tabs; each shows its own skeleton while it loads.
      c.activeTab.set('notes');
      lastFixture.detectChanges();
      expect(el.querySelector('app-skeleton-list[aria-label="Loading notes"]')).not.toBeNull();
      expect(el.textContent).not.toContain('No notes yet.');
      c.activeTab.set('timeline');
      lastFixture.detectChanges();
      expect(el.querySelector('app-skeleton-list[aria-label="Loading timeline"]')).not.toBeNull();
      expect(el.textContent).not.toContain('No activity yet.');
    });

    it('clears notes/timeline loading when their requests fail', () => {
      svc.getNotes.mockReturnValue(throwError(() => ({ status: 500 })));
      svc.getTimeline.mockReturnValue(throwError(() => ({ status: 500 })));
      const c = create();
      expect(c.notesLoading()).toBe(false);
      expect(c.timelineLoading()).toBe(false);
    });

    it('loads the candidate, notes and timeline by route id', () => {
      const ev: CandidateTimelineEvent = { occurredAt: '2026-01-01T00:00:00Z', eventType: 'Created', description: 'd' };
      svc.getNotes.mockReturnValue(of([note('1')]));
      svc.getTimeline.mockReturnValue(of([ev]));
      const c = create();
      expect(svc.get).toHaveBeenCalledWith('c1');
      expect(c.candidate()?.firstName).toBe('Ann');
      expect(c.loading()).toBe(false);
      expect(c.notFound()).toBe(false);
      expect(c.notes().length).toBe(1);
      expect(c.timeline()).toEqual([ev]);
    });

    it('marks not found when the candidate fetch fails', () => {
      svc.get.mockReturnValue(throwError(() => ({ status: 404 })));
      const c = create();
      expect(c.notFound()).toBe(true);
      expect(c.loading()).toBe(false);
      expect(c.candidate()).toBeNull();
    });

    it('still shows the candidate when notes and timeline fail', () => {
      svc.getNotes.mockReturnValue(throwError(() => ({ status: 500 })));
      svc.getTimeline.mockReturnValue(throwError(() => ({ status: 500 })));
      const c = create();
      expect(c.candidate()).not.toBeNull();
      expect(c.notes()).toEqual([]);
      expect(c.timeline()).toEqual([]);
    });
  });

  describe('popup dialog and tabs', () => {
    const tabButtons = () =>
      Array.from((lastFixture.nativeElement as HTMLElement).querySelectorAll<HTMLButtonElement>('[role="tab"]'));

    it('shows the candidate name as the dialog title and opens on the Details tab', () => {
      const c = create();
      const el = lastFixture.nativeElement as HTMLElement;
      expect(c.modalTitle()).toBe('Ann Lee');
      expect(el.querySelector('.modal__title')?.textContent).toContain('Ann Lee');
      expect(tabButtons().map((b) => b.textContent!.trim().replace(/\s+\d+$/, ''))).toEqual([
        'Details',
        'Tags',
        'Notes',
        'Timeline',
        'Documents',
        'Availability',
      ]);
      expect(c.activeTab()).toBe('details');
      expect(el.textContent).toContain('ann@old.io');
      expect(el.textContent).not.toContain('Add a tag');
    });

    it('renders one section per tab', () => {
      const c = create();
      const el = lastFixture.nativeElement as HTMLElement;
      tabButtons()[1].click();
      lastFixture.detectChanges();
      expect(c.activeTab()).toBe('tags');
      expect(el.textContent).toContain('Add a tag');
      tabButtons()[2].click();
      lastFixture.detectChanges();
      expect(el.textContent).toContain('Add a note');
      tabButtons()[3].click();
      lastFixture.detectChanges();
      expect(el.textContent).toContain('No activity yet.');
      expect(tabButtons()[3].getAttribute('aria-selected')).toBe('true');
    });

    it('shows the document wallet on the Documents tab', () => {
      create();
      const el = lastFixture.nativeElement as HTMLElement;
      tabButtons()[4].click();
      lastFixture.detectChanges();
      expect(credSvc.list).toHaveBeenCalledWith('c1');
      expect(el.querySelector('app-candidate-credentials')).not.toBeNull();
      expect(el.textContent).toContain('No documents yet.');
    });

    it('shows tag and note counts on their tabs', () => {
      svc.getNotes.mockReturnValue(of([note('1'), note('2')]));
      const c = create();
      expect(c.tabCount('tags')).toBe(1);
      expect(c.tabCount('notes')).toBe(2);
      expect(c.tabCount('details')).toBe(0);
    });

    it('closes back to the candidate list', () => {
      const c = create();
      const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
      c.close();
      expect(navigate).toHaveBeenCalledWith(['/candidates']);
    });
  });

  describe('display helpers', () => {
    it('notesForDisplay reverses without mutating', () => {
      svc.getNotes.mockReturnValue(of([note('1'), note('2')]));
      const c = create();
      expect(c.notesForDisplay().map((n) => n.id)).toEqual(['2', '1']);
      expect(c.notes().map((n) => n.id)).toEqual(['1', '2']);
    });

    it('resumeLabel falls back to "resume"', () => {
      expect(create().resumeLabel()).toBe('ann.pdf');
      svc.get.mockReturnValue(of(candidate({ resumeFileName: null })));
      TestBed.resetTestingModule();
      expect(create().resumeLabel()).toBe('resume');
    });

    it.each([
      ['Created', 'Created'],
      ['SourceChanged', 'Source'],
      ['Applied', 'Applied'],
      ['StageChanged', 'Stage'],
    ] as const)('timelineBadgeLabel(%s) = %s', (type, label) => {
      expect(create().timelineBadgeLabel(type)).toBe(label);
    });
  });

  describe('notes', () => {
    it('ignores a blank note', () => {
      const c = create();
      c.newNoteBody.set('   ');
      c.addNote();
      expect(svc.addNote).not.toHaveBeenCalled();
    });

    it('ignores a second add while the first note is in flight', () => {
      svc.addNote.mockReturnValue(NEVER);
      const c = create();
      c.newNoteBody.set('hello');
      c.addNote();
      c.addNote();
      expect(svc.addNote).toHaveBeenCalledTimes(1);
    });

    it('ignores a second add while the first tag is in flight', () => {
      svc.addTag.mockReturnValue(NEVER);
      const c = create();
      c.newTag.set('vip');
      c.addTag();
      c.addTag();
      expect(svc.addTag).toHaveBeenCalledTimes(1);
    });

    it('trims, appends and clears the input on success', () => {
      svc.addNote.mockReturnValue(of(note('9')));
      const c = create();
      c.newNoteBody.set('  hello ');
      c.addNote();
      expect(svc.addNote).toHaveBeenCalledWith('c1', 'hello');
      expect(c.notes().map((n) => n.id)).toEqual(['9']);
      expect(c.newNoteBody()).toBe('');
      expect(c.addingNote()).toBe(false);
    });

    it('toasts on failure and keeps the draft', () => {
      svc.addNote.mockReturnValue(throwError(() => ({ status: 500 })));
      const c = create();
      c.newNoteBody.set('hello');
      c.addNote();
      expect(toast.error).toHaveBeenCalledWith("Couldn't add note. Please try again.");
      expect(c.newNoteBody()).toBe('hello');
      expect(c.addingNote()).toBe(false);
    });
  });

  describe('tags', () => {
    it('ignores a blank tag', () => {
      const c = create();
      c.newTag.set(' ');
      c.addTag();
      expect(svc.addTag).not.toHaveBeenCalled();
    });

    it('adds a tag and replaces the candidate', () => {
      svc.addTag.mockReturnValue(of(candidate({ tags: ['a', 'b'] })));
      const c = create();
      c.newTag.set(' b ');
      c.addTag();
      expect(svc.addTag).toHaveBeenCalledWith('c1', 'b');
      expect(c.candidate()?.tags).toEqual(['a', 'b']);
      expect(c.newTag()).toBe('');
    });

    it('toasts when adding a tag fails', () => {
      svc.addTag.mockReturnValue(throwError(() => ({ status: 403 })));
      const c = create();
      c.newTag.set('b');
      c.addTag();
      expect(toast.error).toHaveBeenCalledWith("Couldn't add tag. Please try again.");
      expect(c.addingTag()).toBe(false);
    });

    it('removes a tag, and toasts on failure', async () => {
      svc.removeTag.mockReturnValueOnce(of(candidate({ tags: [] })));
      const c = create();
      await c.removeTag('a');
      expect(svc.removeTag).toHaveBeenCalledWith('c1', 'a');
      expect(c.candidate()?.tags).toEqual([]);
      svc.removeTag.mockReturnValueOnce(throwError(() => ({ status: 500 })));
      await c.removeTag('a');
      expect(toast.error).toHaveBeenCalledWith("Couldn't remove tag. Please try again.");
    });
  });

  describe('resume upload', () => {
    const file = new File(['x'], 'r.pdf');

    it('ignores an empty selection', () => {
      create().onResumeFileSelected(null);
      expect(svc.uploadResume).not.toHaveBeenCalled();
    });

    it('prompts with parsed fields when any were found', () => {
      svc.uploadResume.mockReturnValue(
        of({ candidate: candidate({ resumeFileName: 'r.pdf' }), parsedFields: { email: 'new@x.io' } }),
      );
      const c = create();
      c.onResumeFileSelected(file);
      expect(c.candidate()?.resumeFileName).toBe('r.pdf');
      expect(c.parsedFieldsPrompt()).toEqual({ email: 'new@x.io' });
      expect(c.resumeFile()).toBeNull();
      expect(c.uploadingResume()).toBe(false);
    });

    it('does not prompt when parsing found nothing', () => {
      svc.uploadResume.mockReturnValue(of({ candidate: candidate(), parsedFields: { email: null } }));
      const c = create();
      c.onResumeFileSelected(file);
      expect(c.parsedFieldsPrompt()).toBeNull();
    });

    it('does not prompt when parsedFields is missing', () => {
      svc.uploadResume.mockReturnValue(of({ candidate: candidate() }));
      const c = create();
      c.onResumeFileSelected(file);
      expect(c.parsedFieldsPrompt()).toBeNull();
    });

    it('records an upload error', () => {
      svc.uploadResume.mockReturnValue(throwError(() => ({ status: 500 })));
      const c = create();
      c.onResumeFileSelected(file);
      expect(c.resumeUploadError()).toBe("Couldn't upload resume. Please try again.");
      expect(c.uploadingResume()).toBe(false);
    });

    describe('dropzone', () => {
      const dropEvent = (files: File[]) =>
        Object.assign(new Event('drop', { bubbles: true, cancelable: true }), { dataTransfer: { files } });
      const zone = () => (lastFixture.nativeElement as HTMLElement).querySelector('.dropzone') as HTMLElement;

      it('replaces the native input: shared dropzone limited to pdf/doc/docx', () => {
        create();
        const el = lastFixture.nativeElement as HTMLElement;
        expect(el.querySelector('app-file-dropzone')).not.toBeNull();
        expect(zone().getAttribute('aria-label')).toContain('Replace resume');
        expect((el.querySelector('input[type="file"]') as HTMLInputElement).accept).toBe('.pdf,.doc,.docx');
      });

      it('uploads a dropped pdf, then shows the empty dropzone again', () => {
        const upload$ = new Subject<CandidateResumeUploadResult>();
        svc.uploadResume.mockReturnValue(upload$);
        create();
        zone().dispatchEvent(dropEvent([file]));
        lastFixture.detectChanges();
        expect(svc.uploadResume).toHaveBeenCalledWith('c1', file);
        expect((lastFixture.nativeElement as HTMLElement).querySelector('[data-testid="dropzone-file"]')).not.toBeNull();
        upload$.next({ candidate: candidate({ resumeFileName: 'r.pdf' }) });
        upload$.complete();
        lastFixture.detectChanges();
        expect((lastFixture.nativeElement as HTMLElement).querySelector('[data-testid="dropzone-file"]')).toBeNull();
        expect(zone()).not.toBeNull();
      });

      it('rejects a dropped file of another type without uploading', () => {
        create();
        zone().dispatchEvent(dropEvent([new File(['x'], 'r.exe')]));
        lastFixture.detectChanges();
        expect(svc.uploadResume).not.toHaveBeenCalled();
        expect((lastFixture.nativeElement as HTMLElement).textContent).toContain('.pdf, .doc, .docx');
      });

      it('is disabled while an upload is in flight', () => {
        svc.uploadResume.mockReturnValue(NEVER);
        create();
        zone().dispatchEvent(dropEvent([file]));
        lastFixture.detectChanges();
        expect(svc.uploadResume).toHaveBeenCalledTimes(1);
        const el = lastFixture.nativeElement as HTMLElement;
        expect((el.querySelector('[data-testid="dropzone-file"] button') as HTMLButtonElement).disabled).toBe(true);
        expect(el.textContent).toContain('Uploading…');
      });
    });
  });

  describe('applyParsedFields', () => {
    it('does nothing without a prompt', () => {
      create().applyParsedFields();
      expect(svc.update).not.toHaveBeenCalled();
    });

    it('merges only the parsed fields over the current contact info', () => {
      svc.update.mockReturnValue(of(candidate({ email: 'new@x.io' })));
      const c = create();
      c.parsedFieldsPrompt.set({ email: 'new@x.io', phone: null, firstName: '' });
      c.applyParsedFields();
      expect(svc.update).toHaveBeenCalledWith('c1', {
        firstName: 'Ann',
        lastName: 'Lee',
        email: 'new@x.io',
        phone: '111',
        source: 'Referral',
        resumeUrl: 'r',
      });
      expect(c.candidate()?.email).toBe('new@x.io');
      expect(c.parsedFieldsPrompt()).toBeNull();
      expect(toast.success).toHaveBeenCalledWith('Contact info updated from resume.');
    });

    it('toasts and keeps the prompt on failure', () => {
      svc.update.mockReturnValue(throwError(() => ({ status: 500 })));
      const c = create();
      c.parsedFieldsPrompt.set({ email: 'new@x.io' });
      c.applyParsedFields();
      expect(toast.error).toHaveBeenCalledWith("Couldn't update contact info. Please try again.");
      expect(c.parsedFieldsPrompt()).not.toBeNull();
      expect(c.applyingParsedFields()).toBe(false);
    });

    it('dismissParsedFields clears the prompt', () => {
      const c = create();
      c.parsedFieldsPrompt.set({ email: 'x' });
      c.dismissParsedFields();
      expect(c.parsedFieldsPrompt()).toBeNull();
    });
  });

  describe('home location (Chunk 68a)', () => {
    const el = () => lastFixture.nativeElement as HTMLElement;
    const text = (id: string) => el().querySelector(`[data-testid="${id}"]`)?.textContent?.trim();

    it('shows the saved location and a known status, with an Edit button for EditCandidates', () => {
      svc.get.mockReturnValue(of(candidate({ homeCity: 'Gresham', homeState: 'OR', homePostalCode: '97030', hasHomePoint: true })));
      create();
      expect(text('home-text')).toBe('Gresham, OR 97030');
      expect(text('home-status')).toBe('Location known');
      expect(el().textContent).toContain('Edit home location');
    });

    it('says a ZIP that was not found leaves the location unknown', () => {
      svc.get.mockReturnValue(of(candidate({ homePostalCode: '99999', hasHomePoint: false })));
      create();
      expect(text('home-status')).toBe('ZIP not found: location unknown');
    });

    it('says Not recorded, with no status, when nothing is saved', () => {
      create();
      expect(text('home-text')).toBe('Not recorded');
      expect(el().querySelector('[data-testid="home-status"]')).toBeNull();
    });

    it('is read-only without EditCandidates', () => {
      canEdit = false;
      svc.get.mockReturnValue(of(candidate({ homeCity: 'Gresham', homeState: 'OR', homePostalCode: '97030', hasHomePoint: true })));
      create();
      expect(text('home-text')).toBe('Gresham, OR 97030');
      expect(el().textContent).not.toContain('Edit home location');
      expect(el().textContent).not.toContain('Add home location');
    });

    it('edits and saves through the home-location endpoint, trimming and blanking to null', () => {
      svc.setHomeLocation.mockReturnValue(of(candidate({ homeCity: 'Gresham', homeState: 'OR', homePostalCode: '97030', hasHomePoint: true })));
      const c = create();
      c.startEditHome();
      lastFixture.detectChanges();
      expect(el().querySelector('[data-testid="home-form"]')).not.toBeNull();
      expect(el().textContent).toContain('no street address is stored');
      c.homeCity.set(' Gresham ');
      c.homeState.set('OR');
      c.homeZip.set('97030');
      c.saveHome();
      expect(svc.setHomeLocation).toHaveBeenCalledWith('c1', { homeCity: 'Gresham', homeState: 'OR', homePostalCode: '97030' });
      expect(c.candidate()?.homePostalCode).toBe('97030');
      expect(c.homeEditing()).toBe(false);
      c.startEditHome();
      c.homeCity.set('');
      c.homeState.set('');
      c.homeZip.set('  ');
      c.saveHome();
      expect(svc.setHomeLocation).toHaveBeenLastCalledWith('c1', { homeCity: null, homeState: null, homePostalCode: null });
    });

    it('shows the 422 message inline and keeps the form open', () => {
      svc.setHomeLocation.mockReturnValue(throwError(() => ({ status: 422, error: { message: 'Enter a ZIP like 97030 or 97030-1234.' } })));
      const c = create();
      c.startEditHome();
      c.homeZip.set('9703');
      c.saveHome();
      lastFixture.detectChanges();
      expect(text('home-error')).toBe('Enter a ZIP like 97030 or 97030-1234.');
      expect(c.homeEditing()).toBe(true);
      expect(c.savingHome()).toBe(false);
    });
  });

  describe('resume prompt with a home location (Chunk 68a)', () => {
    it('counts the home fields as parsed fields and lists them in the prompt', () => {
      svc.uploadResume.mockReturnValue(of({ candidate: candidate(), parsedFields: { homeCity: 'Gresham', homeState: 'OR', homePostalCode: '97030' } }));
      const c = create();
      c.onResumeFileSelected(new File(['x'], 'r.pdf'));
      lastFixture.detectChanges();
      expect(c.parsedFieldsPrompt()).not.toBeNull();
      expect(text('parsed-home')).toContain('Gresham, OR 97030');
    });

    it('accepting updates the contact info, then sets the location with the current values filling the gaps', () => {
      svc.update.mockReturnValue(of(candidate({ homeCity: 'Salem', homeState: 'OR' })));
      svc.setHomeLocation.mockReturnValue(of(candidate({ homeCity: 'Salem', homeState: 'OR', homePostalCode: '97030', hasHomePoint: true })));
      const c = create();
      c.parsedFieldsPrompt.set({ homePostalCode: '97030' });
      c.applyParsedFields();
      expect(svc.update).toHaveBeenCalledTimes(1);
      expect(svc.setHomeLocation).toHaveBeenCalledWith('c1', { homeCity: 'Salem', homeState: 'OR', homePostalCode: '97030' });
      expect(c.candidate()?.hasHomePoint).toBe(true);
      expect(c.parsedFieldsPrompt()).toBeNull();
    });

    it('does not call the home-location endpoint when nothing about the home was parsed', () => {
      svc.update.mockReturnValue(of(candidate()));
      const c = create();
      c.parsedFieldsPrompt.set({ email: 'a@b.io' });
      c.applyParsedFields();
      expect(svc.setHomeLocation).not.toHaveBeenCalled();
    });

    function text(id: string) {
      return (lastFixture.nativeElement as HTMLElement).querySelector(`[data-testid="${id}"]`)?.textContent;
    }
  });

  describe('downloadResume', () => {
    const originalCreate = URL.createObjectURL;
    const originalRevoke = URL.revokeObjectURL;

    afterEach(() => {
      URL.createObjectURL = originalCreate;
      URL.revokeObjectURL = originalRevoke;
      vi.restoreAllMocks();
    });

    it('does nothing when the candidate has no resume', () => {
      svc.get.mockReturnValue(of(candidate({ resumeUrl: null })));
      create().downloadResume();
      expect(svc.downloadResume).not.toHaveBeenCalled();
    });

    it('saves the blob via a temporary anchor named after the file', () => {
      svc.downloadResume.mockReturnValue(of(new Blob(['x'])));
      URL.createObjectURL = vi.fn(() => 'blob:abc');
      URL.revokeObjectURL = vi.fn();
      let downloadName = '';
      vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (this: HTMLAnchorElement) {
        downloadName = this.download;
      });
      create().downloadResume();
      expect(downloadName).toBe('ann.pdf');
      expect(URL.revokeObjectURL).toHaveBeenCalledWith('blob:abc');
    });

    it('toasts when the download fails', () => {
      svc.downloadResume.mockReturnValue(throwError(() => ({ status: 500 })));
      create().downloadResume();
      expect(toast.error).toHaveBeenCalledWith("Couldn't download resume. Please try again.");
    });
  });
});
