import { HttpErrorResponse } from '@angular/common/http';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { NEVER, Observable, of, throwError } from 'rxjs';
import { ScorecardRatingConstants as R } from '../../../api/models/scorecard-rating-constants';
import { ScorecardSubmissionStatusConstants as S } from '../../../api/models/scorecard-submission-status-constants';
import { CurrentUser } from '../../../core/auth/auth.models';
import { AuthService } from '../../../core/auth/auth.service';
import { InterviewKit } from '../../../shared/models/interview-kit';
import { Scorecard } from '../../../shared/models/scorecard';
import { ScorecardSubmission } from '../../../shared/models/scorecard-submission';
import { Ticket } from '../../../shared/models/ticket';
import { InterviewKitService } from '../../../shared/services/interview-kit.service';
import { ScorecardService } from '../../../shared/services/scorecard.service';
import { ScorecardSubmissionService } from '../../../shared/services/scorecard-submission.service';
import { TicketLookupService } from '../../../shared/services/ticket-lookup.service';
import { TicketService } from '../../board/ticket.service';
import { SubmissionReviewComponent } from './submission-review';

const scorecard: Scorecard = {
  id: 'sc1',
  jobId: 'j1',
  name: 'SC',
  categories: [
    {
      id: 'c1',
      scorecardId: 'sc1',
      name: 'Tech',
      displayOrder: 0,
      attributes: [{ id: 'a1', scorecardCategoryId: 'c1', name: 'Coding', displayOrder: 0 }],
    },
  ],
};
const kit: InterviewKit = {
  id: 'k1',
  interviewPanelId: 'p1',
  focusAttributeIds: [],
  customQuestions: [{ id: 'q1', interviewKitId: 'k1', text: 'Why?' }],
};
const sub = (over: Partial<ScorecardSubmission> = {}): ScorecardSubmission => ({
  id: 's1',
  interviewKitId: 'k1',
  interviewerUserId: 'u2',
  status: S.Submitted,
  overallRecommendation: R.Yes,
  generalNotes: 'good',
  submittedAt: '2026-03-01T10:00:00Z',
  ratings: [{ scorecardAttributeId: 'a1', rating: R.StrongYes }],
  answers: [{ customQuestionId: 'q1', answerText: 'because' }],
  ...over,
});
const serverError = () => throwError(() => new HttpErrorResponse({ status: 500 }));

describe('SubmissionReviewComponent', () => {
  const ticketGet = vi.fn<(id: string) => Observable<Ticket>>();
  const scGet = vi.fn<(id: string) => Observable<Scorecard>>();
  const kitGet = vi.fn<(id: string) => Observable<InterviewKit>>();
  const list = vi.fn<(id: string) => Observable<ScorecardSubmission[]>>();
  const userName = vi.fn<(id: string) => string | undefined>();
  const ensureLoaded = vi.fn<() => Observable<void>>();
  const currentUser = signal<CurrentUser | null>(null);

  function create() {
    TestBed.configureTestingModule({
      imports: [SubmissionReviewComponent],
      providers: [
        provideRouter([]),
        {
          provide: ActivatedRoute,
          useValue: { snapshot: { paramMap: convertToParamMap({ ticketId: 't1', panelId: 'p1' }) } },
        },
        { provide: AuthService, useValue: { currentUser } },
        { provide: TicketLookupService, useValue: { ensureLoaded, userName } },
        { provide: TicketService, useValue: { get: ticketGet } },
        { provide: ScorecardService, useValue: { get: scGet } },
        { provide: InterviewKitService, useValue: { get: kitGet } },
        { provide: ScorecardSubmissionService, useValue: { list } },
      ],
    });
    const fixture = TestBed.createComponent(SubmissionReviewComponent);
    fixture.detectChanges();
    return { c: fixture.componentInstance, fixture, el: fixture.nativeElement as HTMLElement };
  }

  beforeEach(() => {
    [ticketGet, scGet, kitGet, list, userName, ensureLoaded].forEach((f) => f.mockReset());
    ensureLoaded.mockReturnValue(of(undefined));
    ticketGet.mockReturnValue(of({ id: 't1', jobId: 'j1' } as Ticket));
    scGet.mockReturnValue(of(scorecard));
    kitGet.mockReturnValue(of(kit));
    list.mockReturnValue(of([sub()]));
    userName.mockImplementation((id) => (id === 'u2' ? 'Bob Builder' : undefined));
    currentUser.set({ userId: 'u1' } as CurrentUser);
  });

  it('shows a busy skeleton (and no empty/error state) while loading', () => {
    ticketGet.mockReturnValue(NEVER);
    const { c, el } = create();
    expect(c.loading()).toBe(true);
    expect(el.querySelector('[aria-busy="true"] app-skeleton')).not.toBeNull();
    expect(el.textContent).not.toContain('No submissions yet');
    expect(el.textContent).not.toContain("Couldn't load");
  });

  it('loads lookup, ticket, kit, scorecard and submissions', () => {
    const { c } = create();
    expect(ensureLoaded).toHaveBeenCalled();
    expect(ticketGet).toHaveBeenCalledWith('t1');
    expect(kitGet).toHaveBeenCalledWith('p1');
    expect(scGet).toHaveBeenCalledWith('j1');
    expect(list).toHaveBeenCalledWith('k1');
    expect(c.loading()).toBe(false);
    expect(c.loadError()).toBe(false);
    expect(c.submissions()).toHaveLength(1);
  });

  it('errors when the ticket fetch fails', () => {
    ticketGet.mockReturnValue(serverError());
    const { c, el } = create();
    expect(c.loadError()).toBe(true);
    expect(c.loading()).toBe(false);
    expect(el.querySelector('.submission-review-page__load-error')).not.toBeNull();
  });

  it('errors when the kit fetch fails', () => {
    kitGet.mockReturnValue(serverError());
    const { c } = create();
    expect(c.loadError()).toBe(true);
    expect(list).not.toHaveBeenCalled();
  });

  it('errors when the submissions fetch fails', () => {
    list.mockReturnValue(serverError());
    const { c } = create();
    expect(c.loadError()).toBe(true);
    expect(c.loading()).toBe(false);
  });

  it('still lists submissions when the scorecard fetch fails (raw attribute ids shown)', () => {
    scGet.mockReturnValue(serverError());
    const { c, el } = create();
    expect(c.loadError()).toBe(false);
    expect(c.scorecard()).toBeNull();
    expect(c.attributeName('a1')).toBe('a1');
    expect(el.textContent).toContain('a1: StrongYes');
  });

  it('shows the empty state for no submissions', () => {
    list.mockReturnValue(of([]));
    const { c, el } = create();
    expect(c.showSubmitYoursHint()).toBe(false);
    expect(el.textContent).toContain('No submissions yet.');
  });

  describe('showSubmitYoursHint', () => {
    it('is true when the only row is the caller own draft', () => {
      list.mockReturnValue(of([sub({ interviewerUserId: 'u1', status: S.Draft })]));
      const { c, el } = create();
      expect(c.showSubmitYoursHint()).toBe(true);
      expect(el.querySelector('.submission-review-page__hint')).not.toBeNull();
      expect(el.querySelector('.submission-review-page__submit-link')?.getAttribute('href')).toBe(
        '/tickets/t1/interview-panels/p1/kit/submission',
      );
    });

    it('is false when the only own row is already submitted', () => {
      list.mockReturnValue(of([sub({ interviewerUserId: 'u1' })]));
      expect(create().c.showSubmitYoursHint()).toBe(false);
    });

    it('is false when the only draft belongs to someone else', () => {
      list.mockReturnValue(of([sub({ interviewerUserId: 'u2', status: S.Draft })]));
      expect(create().c.showSubmitYoursHint()).toBe(false);
    });

    it('is false with more than one row', () => {
      list.mockReturnValue(
        of([sub({ interviewerUserId: 'u1', status: S.Draft }), sub({ id: 's2', interviewerUserId: 'u2' })]),
      );
      expect(create().c.showSubmitYoursHint()).toBe(false);
    });
  });

  describe('helpers', () => {
    it('interviewerName falls back to the raw id', () => {
      const { c } = create();
      expect(c.interviewerName('u2')).toBe('Bob Builder');
      expect(c.interviewerName('u9')).toBe('u9');
    });

    it('attributeName resolves "Category — Attribute" or falls back to the id', () => {
      const { c } = create();
      expect(c.attributeName('a1')).toBe('Tech — Coding');
      expect(c.attributeName('zzz')).toBe('zzz');
    });

    it('questionText resolves from the kit or falls back to the id', () => {
      const { c } = create();
      expect(c.questionText('q1')).toBe('Why?');
      expect(c.questionText('qX')).toBe('qX');
    });

    it('isMine compares against the current user', () => {
      const { c } = create();
      expect(c.isMine(sub({ interviewerUserId: 'u1' }))).toBe(true);
      expect(c.isMine(sub({ interviewerUserId: 'u2' }))).toBe(false);
      currentUser.set(null);
      expect(c.currentUserId()).toBeUndefined();
    });
  });

  describe('rendering', () => {
    it('renders each row with name, mine tag, ratings, answers, notes and status', () => {
      list.mockReturnValue(of([sub(), sub({ id: 's2', interviewerUserId: 'u1', status: S.Draft, submittedAt: null })]));
      const { el } = create();
      const text = el.textContent ?? '';
      expect(text).toContain('Bob Builder');
      expect(text).toContain('Tech — Coding: StrongYes');
      expect(text).toContain('Why?');
      expect(text).toContain('because');
      expect(text).toContain('good');
      expect(el.querySelectorAll('.submission-review-page__mine-tag')).toHaveLength(1);
      const statuses = Array.from(el.querySelectorAll('.submission-review-page__status-tag')).map((e) =>
        e.textContent?.trim(),
      );
      expect(statuses).toEqual(['Submitted', 'Draft']);
      expect(el.querySelectorAll('.submission-review-page__submitted-at')).toHaveLength(1);
    });

    it('omits empty optional sections', () => {
      list.mockReturnValue(
        of([sub({ overallRecommendation: null, generalNotes: null, ratings: [], answers: [], submittedAt: null })]),
      );
      const text = create().el.textContent ?? '';
      expect(text).not.toContain('Overall recommendation');
      expect(text).not.toContain('Ratings');
      expect(text).not.toContain('Custom question answers');
      expect(text).not.toContain('General notes');
    });
  });
});
