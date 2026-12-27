import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { NEVER, Observable, of, throwError } from 'rxjs';
import { ApplicationFunnelEventTypeConstants } from '../../../api/models/application-funnel-event-type-constants';
import { CompensationPeriodConstants } from '../../../api/models/compensation-period-constants';
import { CustomFieldTypeConstants } from '../../../api/models/custom-field-type-constants';
import { JobQuestionModel } from '../../../api/models/job-question-model';
import { PublicApplicationService } from '../../../api/services/public-application.service';
import { CareersService, PublicCompanyModel, PublicJobDetailModel } from '../careers.service';
import { ApplyComponent } from './apply';

const job: PublicJobDetailModel = {
  id: 'j1',
  title: 'Engineer',
  location: 'Remote',
  description: 'desc',
  postedAt: null,
};
const company: PublicCompanyModel = {
  name: 'Acme',
  website: null,
  logoUrl: null,
  primaryColorHex: null,
  headline: null,
  careerSiteDescription: null,
};
const q = (id: string, order: number, required: boolean): JobQuestionModel => ({
  id: 'q' + id,
  customFieldId: id,
  displayOrder: order,
  isRequired: required,
  name: 'Question ' + id,
  type: CustomFieldTypeConstants.Text,
});

describe('ApplyComponent', () => {
  const getCompany = vi.fn<(s: string) => Observable<PublicCompanyModel>>();
  const getJob = vi.fn<(s: string, j: string) => Observable<PublicJobDetailModel>>();
  const questionsGet = vi.fn<(p: unknown) => Observable<{ items: JobQuestionModel[] }>>();
  const applyPost = vi.fn<(p: unknown) => Observable<unknown>>();
  const funnelPost = vi.fn<(p: unknown) => Observable<void>>();
  const resumePost = vi.fn<(p: unknown) => Observable<unknown>>();

  let fixture: ComponentFixture<ApplyComponent>;

  function create(query: Record<string, string> = {}): ApplyComponent {
    TestBed.configureTestingModule({
      imports: [ApplyComponent],
      providers: [
        provideRouter([]),
        {
          provide: ActivatedRoute,
          useValue: {
            snapshot: {
              paramMap: convertToParamMap({ tenantSlug: 'acme', jobId: 'j1' }),
              queryParamMap: convertToParamMap(query),
            },
          },
        },
        { provide: CareersService, useValue: { getCompany, getJob } },
        {
          provide: PublicApplicationService,
          useValue: {
            apiV1PublicTenantSlugJobsJobIdQuestionsGet: questionsGet,
            apiV1PublicTenantSlugJobsJobIdApplyPost: applyPost,
            apiV1PublicTenantSlugJobsJobIdFunnelEventsPost: funnelPost,
            apiV1PublicTenantSlugJobsJobIdResumePost$FormData: resumePost,
          },
        },
      ],
    });
    fixture = TestBed.createComponent(ApplyComponent);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  function fill(c: ApplyComponent): void {
    c.firstName.set(' Jane ');
    c.lastName.set('Doe');
    c.email.set(' jane@x.io ');
  }

  const funnelTypes = () =>
    funnelPost.mock.calls.map((c) => (c[0] as { body: { eventType: string }[] }).body[0].eventType);

  beforeEach(() => {
    sessionStorage.clear();
    getCompany.mockReset().mockReturnValue(of(company));
    getJob.mockReset().mockReturnValue(of(job));
    questionsGet.mockReset().mockReturnValue(of({ items: [] }));
    applyPost.mockReset().mockReturnValue(of({}));
    funnelPost.mockReset().mockReturnValue(of(undefined));
    resumePost.mockReset();
  });

  describe('loading', () => {
    it('shows a busy skeleton while the job is loading', () => {
      getJob.mockReturnValue(NEVER);
      const c = create();
      expect(c.loading()).toBe(true);
      const el = fixture.nativeElement as HTMLElement;
      expect(el.querySelector('[aria-busy="true"]')).not.toBeNull();
      expect(el.textContent).not.toContain('no longer accepting');
    });

    it('loads job, company and sorted questions and tracks Started', () => {
      questionsGet.mockReturnValue(of({ items: [q('b', 2, false), q('a', 1, true)] }));
      const c = create();
      expect(getJob).toHaveBeenCalledWith('acme', 'j1');
      expect(getCompany).toHaveBeenCalledWith('acme');
      expect(c.job()).toBe(job);
      expect(c.company()).toBe(company);
      expect(c.loading()).toBe(false);
      expect(c.notFound()).toBe(false);
      expect(c.questions().map((x) => x.customFieldId)).toEqual(['a', 'b']);
      expect(funnelTypes()).toEqual([ApplicationFunnelEventTypeConstants.Started]);
      expect(c.step()).toBe('form');
    });

    it('shows "Apply on {source}" instead of the form for a client-owned job, and tracks nothing', () => {
      getJob.mockReturnValue(of({ ...job, externalUrl: 'https://board.example/jobs/1', externalSourceLabel: 'Northwind Therapy' }));
      create();
      const el = fixture.nativeElement as HTMLElement;
      expect(el.querySelector('form')).toBeNull();
      expect(el.textContent).toContain('Apply on Northwind Therapy');
      expect((el.querySelector('a[href="https://board.example/jobs/1"]') as HTMLAnchorElement).textContent).toContain('Continue to Northwind Therapy');
      expect(funnelPost).not.toHaveBeenCalled();
    });

    it('sets notFound when the job fails to load', () => {
      getJob.mockReturnValue(throwError(() => ({ status: 404 })));
      const c = create();
      expect(c.notFound()).toBe(true);
      expect(c.loading()).toBe(false);
      expect(c.job()).toBeNull();
      expect(funnelPost).not.toHaveBeenCalled();
    });

    it('treats company and question load failures as non-fatal', () => {
      getCompany.mockReturnValue(throwError(() => ({ status: 500 })));
      questionsGet.mockReturnValue(throwError(() => ({ status: 500 })));
      const c = create();
      expect(c.company()).toBeNull();
      expect(c.questions()).toEqual([]);
      expect(c.notFound()).toBe(false);
      expect(c.job()).toBe(job);
    });

    it('ignores telemetry failures', () => {
      funnelPost.mockReturnValue(throwError(() => ({ status: 500 })));
      const c = create();
      expect(c.job()).toBe(job);
      expect(c.notFound()).toBe(false);
    });
  });

  describe('onSubmit validation', () => {
    it('requires first and last name', () => {
      const c = create();
      c.email.set('a@b.c');
      c.onSubmit();
      expect(c.errorMessage()).toBe('First name and last name are required.');
      c.firstName.set('  ');
      c.lastName.set('Doe');
      c.onSubmit();
      expect(c.errorMessage()).toBe('First name and last name are required.');
      expect(applyPost).not.toHaveBeenCalled();
      expect(c.step()).toBe('form');
    });

    it('requires an email', () => {
      const c = create();
      c.firstName.set('Jane');
      c.lastName.set('Doe');
      c.email.set('   ');
      c.onSubmit();
      expect(c.errorMessage()).toBe('Email address is required.');
      expect(applyPost).not.toHaveBeenCalled();
    });

    it('requires answers to required questions only', () => {
      questionsGet.mockReturnValue(of({ items: [q('a', 1, true), q('b', 2, false)] }));
      const c = create();
      fill(c);
      c.onSubmit();
      expect(c.errorMessage()).toBe('Please answer the required question: "Question a"');
      expect(applyPost).not.toHaveBeenCalled();

      c.onQuestionChange('a', '   ');
      c.onSubmit();
      expect(c.errorMessage()).toBe('Please answer the required question: "Question a"');

      c.onQuestionChange('a', 'yes');
      c.onSubmit();
      expect(applyPost).toHaveBeenCalledTimes(1);
    });
  });

  describe('onSubmit outcomes', () => {
    const sentSource = () => (applyPost.mock.calls[0][0] as { body: { source: string | null } }).body.source;

    it('sends source "flyer" when the page was opened with ?src=flyer', () => {
      const c = create({ src: 'flyer' });
      fill(c);
      c.onSubmit();
      expect(sentSource()).toBe('flyer');
    });

    it('sends no source for an unknown ?src value', () => {
      const c = create({ src: 'linkedin' });
      fill(c);
      c.onSubmit();
      expect(sentSource()).toBeNull();
    });

    const sentReferral = () => (applyPost.mock.calls[0][0] as { body: { referralCode: string | null } }).body.referralCode;

    it('sends the referral code of a ?ref= link', () => {
      const c = create({ ref: 'ABCDEFGHJKLM' });
      fill(c);
      c.onSubmit();
      expect(sentReferral()).toBe('ABCDEFGHJKLM');
    });

    it('sends the referral code remembered from the board or the job page', () => {
      sessionStorage.setItem('hirehub.referral.acme', 'ABCDEFGHJKLM');
      const c = create();
      fill(c);
      c.onSubmit();
      expect(sentReferral()).toBe('ABCDEFGHJKLM');
    });

    it('does not send a ?ref= value that cannot be a code, and does not use another agency\'s remembered one', () => {
      sessionStorage.setItem('hirehub.referral.other', 'ZZZZZZZZZZZZ');
      const c = create({ ref: '<script>' });
      fill(c);
      c.onSubmit();
      expect(sentReferral()).toBeNull();
    });

    it('submits trimmed values and confirms on success', () => {
      const c = create();
      fill(c);
      c.phone.set('  ');
      c.optOutOfIntegrityChecks.set(true);
      c.onQuestionChange('a', 'answer');
      c.onSubmit();
      expect(applyPost).toHaveBeenCalledWith({
        tenantSlug: 'acme',
        jobId: 'j1',
        body: {
          firstName: 'Jane',
          lastName: 'Doe',
          email: 'jane@x.io',
          phone: null,
          resumeFileName: null,
          resumeStorageKey: null,
          answers: { a: 'answer' },
          optOutOfIntegrityChecks: true,
          source: null,
          referralCode: null,
        },
      });
      expect(c.step()).toBe('confirmed');
      expect(c.errorMessage()).toBeNull();
      expect(funnelTypes()).toContain(ApplicationFunnelEventTypeConstants.Submitted);
    });

    it('409 shows the already-applied step', () => {
      applyPost.mockReturnValue(throwError(() => ({ status: 409 })));
      const c = create();
      fill(c);
      c.onSubmit();
      expect(c.step()).toBe('already-applied');
    });

    it('404 shows the error step with a closed-position message', () => {
      applyPost.mockReturnValue(throwError(() => ({ status: 404 })));
      const c = create();
      fill(c);
      c.onSubmit();
      expect(c.step()).toBe('error');
      expect(c.errorMessage()).toBe('This position is no longer accepting applications.');
    });

    it('other errors return to the form with the server message', () => {
      applyPost.mockReturnValue(throwError(() => ({ status: 400, error: { message: 'Bad email' } })));
      const c = create();
      fill(c);
      c.onSubmit();
      expect(c.step()).toBe('form');
      expect(c.errorMessage()).toBe('Bad email');
    });

    it('other errors without a message use the fallback text', () => {
      applyPost.mockReturnValue(throwError(() => ({ status: 500 })));
      const c = create();
      fill(c);
      c.onSubmit();
      expect(c.step()).toBe('form');
      expect(c.errorMessage()).toBe('Submission failed. Please check your information and try again.');
    });
  });

  describe('funnel telemetry', () => {
    it('tracks QuestionViewed once per question and QuestionAnswered only for non-blank values', () => {
      const c = create();
      funnelPost.mockClear();
      c.onQuestionFocus('a');
      c.onQuestionFocus('a');
      c.onQuestionChange('a', '  ');
      c.onQuestionChange('a', 'x');
      expect(funnelTypes()).toEqual([
        ApplicationFunnelEventTypeConstants.QuestionViewed,
        ApplicationFunnelEventTypeConstants.QuestionAnswered,
      ]);
    });
  });

  describe('resume upload', () => {
    it('does nothing when no file is chosen', () => {
      const c = create();
      c.onResumeFileSelected(null);
      expect(resumePost).not.toHaveBeenCalled();
    });

    it('stores the key and only autofills empty fields', () => {
      resumePost.mockReturnValue(
        of({
          resumeFileName: 'cv.pdf',
          resumeStorageKey: 'key1',
          parsedFields: { firstName: 'Parsed', lastName: 'Name', email: 'p@x.io', phone: '123' },
        }),
      );
      const c = create();
      c.firstName.set('Keep');
      c.onResumeFileSelected(new File(['x'], 'cv.pdf'));
      expect(c.resumeFileName()).toBe('cv.pdf');
      expect(c.resumeStorageKey()).toBe('key1');
      expect(c.firstName()).toBe('Keep');
      expect(c.lastName()).toBe('Name');
      expect(c.email()).toBe('p@x.io');
      expect(c.phone()).toBe('123');
      expect(c.autofillDetected()).toBe(true);
      expect(c.resumeUploading()).toBe(false);
    });

    it('reports upload errors', () => {
      resumePost.mockReturnValue(throwError(() => ({ status: 400, error: { message: 'Too big' } })));
      const c = create();
      c.onResumeFileSelected(new File(['x'], 'cv.pdf'));
      expect(c.resumeUploadError()).toBe('Too big');
      expect(c.resumeUploading()).toBe(false);
    });

    describe('dropzone', () => {
      const dropEvent = (files: File[]) =>
        Object.assign(new Event('drop', { bubbles: true, cancelable: true }), { dataTransfer: { files } });
      const root = () => fixture.nativeElement as HTMLElement;
      const zone = () => root().querySelector('.dropzone') as HTMLElement;

      it('renders the shared dropzone (no bare native input) with the resume rules', () => {
        create();
        expect(zone().textContent).toContain('Drag and drop your resume here, or browse');
        expect(zone().textContent).toContain('PDF, DOC, DOCX or TXT (Max 10MB)');
        expect((root().querySelector('input[type="file"]') as HTMLInputElement).accept).toBe('.pdf,.doc,.docx,.txt');
      });

      it('uploads a dropped pdf and keeps its card showing', () => {
        resumePost.mockReturnValue(of({ resumeFileName: 'cv.pdf', resumeStorageKey: 'k' }));
        const c = create();
        zone().dispatchEvent(dropEvent([new File(['x'], 'cv.pdf')]));
        fixture.detectChanges();
        expect(resumePost).toHaveBeenCalledTimes(1);
        expect(c.resumeStorageKey()).toBe('k');
        expect(root().querySelector('[data-testid="dropzone-file"]')?.textContent).toContain('cv.pdf');
      });

      it('rejects an unsupported type without uploading', () => {
        create();
        zone().dispatchEvent(dropEvent([new File(['x'], 'cv.png')]));
        fixture.detectChanges();
        expect(resumePost).not.toHaveBeenCalled();
        expect(root().textContent).toContain('Please choose a valid PDF, Word or Text document.');
      });

      it('rejects a file over 10MB without uploading', () => {
        create();
        const big = new File(['x'], 'cv.pdf');
        Object.defineProperty(big, 'size', { value: 10 * 1024 * 1024 + 1 });
        zone().dispatchEvent(dropEvent([big]));
        fixture.detectChanges();
        expect(resumePost).not.toHaveBeenCalled();
        expect(root().textContent).toContain('Please choose a document under 10MB.');
      });

      it('shows the uploading status and locks the control meanwhile', () => {
        resumePost.mockReturnValue(NEVER);
        create();
        zone().dispatchEvent(dropEvent([new File(['x'], 'cv.pdf')]));
        fixture.detectChanges();
        expect(root().textContent).toContain('Parsing and uploading resume…');
        expect((root().querySelector('[data-testid="dropzone-file"] button') as HTMLButtonElement).disabled).toBe(true);
      });
    });

    it('empties the dropzone after a failed upload so the applicant can retry', () => {
      resumePost.mockReturnValue(throwError(() => ({ status: 400, error: { message: 'Too big' } })));
      const c = create();
      c.onResumeFileSelected(new File(['x'], 'cv.pdf'));
      expect(c.resumeFile()).toBeNull();
    });

    it('removing the file forgets the uploaded resume', () => {
      resumePost.mockReturnValue(of({ resumeFileName: 'cv.pdf', resumeStorageKey: 'key1' }));
      const c = create();
      c.onResumeFileSelected(new File(['x'], 'cv.pdf'));
      expect(c.resumeStorageKey()).toBe('key1');
      c.onResumeFileSelected(null);
      expect(c.resumeFileName()).toBeNull();
      expect(c.resumeStorageKey()).toBeNull();
      expect(c.autofillDetected()).toBe(false);
    });
  });

  describe('formatCompensation', () => {
    it('is null when the job has no compensation', () => {
      expect(create().formatCompensation()).toBeNull();
    });

    it('formats an annual range', () => {
      getJob.mockReturnValue(
        of({
          ...job,
          compensationMin: 120000,
          compensationMax: 150000,
          compensationCurrency: 'USD',
          compensationPeriod: CompensationPeriodConstants.Annual,
        }),
      );
      expect(create().formatCompensation()).toBe('$120,000 - $150,000 per year');
    });

    it('formats an hourly range with cents', () => {
      getJob.mockReturnValue(
        of({
          ...job,
          compensationMin: 28,
          compensationMax: 34,
          compensationCurrency: 'USD',
          compensationPeriod: CompensationPeriodConstants.Hourly,
        }),
      );
      expect(create().formatCompensation()).toBe('$28.00 - $34.00 per hour');
    });

    it('is null before the job loads', () => {
      getJob.mockReturnValue(throwError(() => ({ status: 404 })));
      expect(create().formatCompensation()).toBeNull();
    });
  });
});
