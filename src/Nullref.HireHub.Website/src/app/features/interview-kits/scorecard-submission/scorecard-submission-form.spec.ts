import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { NEVER, Observable, of, throwError } from 'rxjs';
import { ScorecardRatingConstants as R } from '../../../api/models/scorecard-rating-constants';
import { ScorecardSubmissionStatusConstants as S } from '../../../api/models/scorecard-submission-status-constants';
import { InterviewKit } from '../../../shared/models/interview-kit';
import { Scorecard } from '../../../shared/models/scorecard';
import { SaveScorecardSubmissionPayload, ScorecardSubmission } from '../../../shared/models/scorecard-submission';
import { Ticket } from '../../../shared/models/ticket';
import { ToastService } from '../../../shared/notifications/toast.service';
import { InterviewKitService } from '../../../shared/services/interview-kit.service';
import { ScorecardService } from '../../../shared/services/scorecard.service';
import { ScorecardSubmissionService } from '../../../shared/services/scorecard-submission.service';
import { TicketService } from '../../board/ticket.service';
import { ScorecardSubmissionFormComponent } from './scorecard-submission-form';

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
      attributes: [
        { id: 'a1', scorecardCategoryId: 'c1', name: 'Coding', displayOrder: 0 },
        { id: 'a2', scorecardCategoryId: 'c1', name: 'Design', displayOrder: 1 },
      ],
    },
  ],
};
const kit: InterviewKit = {
  id: 'k1',
  interviewPanelId: 'p1',
  focusAttributeIds: ['a1'],
  customQuestions: [{ id: 'q1', interviewKitId: 'k1', text: 'Why?' }],
};
const sub = (over: Partial<ScorecardSubmission> = {}): ScorecardSubmission => ({
  id: 's1',
  interviewKitId: 'k1',
  interviewerUserId: 'u1',
  status: S.Draft,
  overallRecommendation: R.Yes,
  generalNotes: 'notes',
  ratings: [{ scorecardAttributeId: 'a1', rating: R.StrongYes }],
  answers: [{ customQuestionId: 'q1', answerText: 'because' }],
  ...over,
});
const notFound = () => throwError(() => new HttpErrorResponse({ status: 404 }));
const serverError = () => throwError(() => new HttpErrorResponse({ status: 500 }));
const val = (value: string) => ({ target: { value } }) as unknown as Event;

describe('ScorecardSubmissionFormComponent', () => {
  const ticketGet = vi.fn<(id: string) => Observable<Ticket>>();
  const scGet = vi.fn<(id: string) => Observable<Scorecard>>();
  const kitGet = vi.fn<(id: string) => Observable<InterviewKit>>();
  const subs = {
    getMine: vi.fn<(id: string) => Observable<ScorecardSubmission>>(),
    saveMine: vi.fn<(id: string, p: SaveScorecardSubmissionPayload) => Observable<ScorecardSubmission>>(),
    submitMine: vi.fn<(id: string) => Observable<ScorecardSubmission>>(),
  };
  const toast = { success: vi.fn(), error: vi.fn() };

  function create() {
    TestBed.configureTestingModule({
      imports: [ScorecardSubmissionFormComponent],
      providers: [
        provideRouter([]),
        {
          provide: ActivatedRoute,
          useValue: { snapshot: { paramMap: convertToParamMap({ ticketId: 't1', panelId: 'p1' }) } },
        },
        { provide: TicketService, useValue: { get: ticketGet } },
        { provide: ScorecardService, useValue: { get: scGet } },
        { provide: InterviewKitService, useValue: { get: kitGet } },
        { provide: ScorecardSubmissionService, useValue: subs },
        { provide: ToastService, useValue: toast },
      ],
    });
    const fixture = TestBed.createComponent(ScorecardSubmissionFormComponent);
    fixture.detectChanges();
    return { c: fixture.componentInstance, fixture, el: fixture.nativeElement as HTMLElement };
  }

  beforeEach(() => {
    [ticketGet, scGet, kitGet, ...Object.values(subs), toast.success, toast.error].forEach((f) => f.mockReset());
    ticketGet.mockReturnValue(of({ id: 't1', jobId: 'j1' } as Ticket));
    scGet.mockReturnValue(of(scorecard));
    kitGet.mockReturnValue(of(kit));
    subs.getMine.mockReturnValue(of(sub()));
  });

  describe('load', () => {
    it('shows a busy skeleton (and no error state) while loading', () => {
      ticketGet.mockReturnValue(NEVER);
      kitGet.mockReturnValue(NEVER);
      const { c, el } = create();
      expect(c.loading()).toBe(true);
      expect(el.querySelector('[aria-busy="true"] app-skeleton')).not.toBeNull();
      expect(el.textContent).not.toContain("Couldn't load");
    });

    it('loads kit, scorecard and own submission and fills the form', () => {
      const { c } = create();
      expect(kitGet).toHaveBeenCalledWith('p1');
      expect(scGet).toHaveBeenCalledWith('j1');
      expect(subs.getMine).toHaveBeenCalledWith('k1');
      expect(c.loading()).toBe(false);
      expect(c.loadError()).toBe(false);
      expect(c.ratingFor('a1')).toBe(R.StrongYes);
      expect(c.ratingFor('a2')).toBe('');
      expect(c.answerFor('q1')).toBe('because');
      expect(c.overallRecommendation()).toBe(R.Yes);
      expect(c.generalNotes()).toBe('notes');
      expect(c.readOnly()).toBe(false);
    });

    it('starts from a fresh draft when the submission is a 404', () => {
      subs.getMine.mockReturnValue(notFound());
      const { c } = create();
      expect(c.loadError()).toBe(false);
      expect(c.submission()).toBeNull();
      expect(c.overallRecommendation()).toBe('');
      expect(c.generalNotes()).toBe('');
      expect(c.canSubmit()).toBe(false);
    });

    it('errors when the submission fetch fails with a non-404', () => {
      subs.getMine.mockReturnValue(serverError());
      const { c } = create();
      expect(c.loadError()).toBe(true);
      expect(c.loading()).toBe(false);
    });

    it('errors when the ticket, kit or scorecard fetch fails', () => {
      ticketGet.mockReturnValue(serverError());
      expect(create().c.loadError()).toBe(true);
      expect(kitGet).not.toHaveBeenCalled();
    });

    it('errors when there is no kit for the panel', () => {
      kitGet.mockReturnValue(notFound());
      const { c, el } = create();
      expect(c.loadError()).toBe(true);
      expect(scGet).not.toHaveBeenCalled();
      expect(el.querySelector('.submission-form-page__load-error')).not.toBeNull();
    });

    it('errors when the scorecard fetch fails', () => {
      scGet.mockReturnValue(serverError());
      const { c } = create();
      expect(c.loadError()).toBe(true);
      expect(subs.getMine).not.toHaveBeenCalled();
    });
  });

  describe('attribute grouping', () => {
    it('splits focus and other attributes by the kit focus ids', () => {
      const { c } = create();
      expect(c.focusAttributes().map((r) => r.attribute.id)).toEqual(['a1']);
      expect(c.otherAttributes().map((r) => r.attribute.id)).toEqual(['a2']);
      expect(c.focusAttributes()[0].categoryName).toBe('Tech');
    });

    it('treats every attribute as "other" when the kit has no focus', () => {
      kitGet.mockReturnValue(of({ ...kit, focusAttributeIds: [] }));
      const { c } = create();
      expect(c.focusAttributes()).toEqual([]);
      expect(c.otherAttributes()).toHaveLength(2);
    });
  });

  describe('read-only (submitted)', () => {
    beforeEach(() => {
      subs.getMine.mockReturnValue(of(sub({ status: S.Submitted, submittedAt: '2026-03-01T10:00:00Z' })));
    });

    it('is read-only, disables inputs and hides the action buttons', () => {
      const { c, el } = create();
      expect(c.readOnly()).toBe(true);
      expect(c.canSubmit()).toBe(false);
      expect(el.querySelector('.submission-form-page__submitted-note')).not.toBeNull();
      expect(el.querySelector('.submission-form-page__actions')).toBeNull();
      const controls = el.querySelectorAll<HTMLSelectElement | HTMLTextAreaElement>('select, textarea');
      expect(controls.length).toBeGreaterThan(0);
      controls.forEach((ctl) => expect(ctl.disabled).toBe(true));
    });

    it('saveDraft and submit are no-ops', () => {
      const { c } = create();
      c.saveDraft();
      c.submit();
      expect(subs.saveMine).not.toHaveBeenCalled();
      expect(subs.submitMine).not.toHaveBeenCalled();
    });
  });

  describe('editing and validation', () => {
    it('updates ratings, answers, recommendation and notes from events', () => {
      const { c } = create();
      c.onRatingChange('a2', val(R.No));
      c.onAnswerInput('q1', val('new'));
      c.onOverallRecommendationChange(val(R.StrongNo));
      c.onGeneralNotesInput(val('n2'));
      expect(c.ratingFor('a2')).toBe(R.No);
      expect(c.ratingFor('a1')).toBe(R.StrongYes);
      expect(c.answerFor('q1')).toBe('new');
      expect(c.overallRecommendation()).toBe(R.StrongNo);
      expect(c.generalNotes()).toBe('n2');
    });

    it('requires an overall recommendation to submit and shows a hint', () => {
      subs.getMine.mockReturnValue(notFound());
      const { c, fixture, el } = create();
      expect(c.canSubmit()).toBe(false);
      expect(el.querySelector('.submission-form-page__hint')).not.toBeNull();
      c.onOverallRecommendationChange(val(R.Yes));
      fixture.detectChanges();
      expect(c.canSubmit()).toBe(true);
      expect(el.querySelector('.submission-form-page__hint')).toBeNull();
    });

    it('submit does nothing without a recommendation', () => {
      subs.getMine.mockReturnValue(notFound());
      const { c } = create();
      c.submit();
      expect(subs.saveMine).not.toHaveBeenCalled();
    });

    it('offers the four-point rating scale', () => {
      const { c } = create();
      expect(c.ratingOptions).toEqual([R.StrongNo, R.No, R.Yes, R.StrongYes]);
    });
  });

  describe('saveDraft', () => {
    it('saves a payload without unrated attributes or blank answers', () => {
      subs.saveMine.mockReturnValue(of(sub({ generalNotes: 'saved' })));
      const { c } = create();
      c.onRatingChange('a2', val(''));
      c.onAnswerInput('q1', val('   '));
      c.onGeneralNotesInput(val(''));
      c.saveDraft();
      expect(subs.saveMine).toHaveBeenCalledWith('k1', {
        overallRecommendation: R.Yes,
        generalNotes: undefined,
        ratings: [{ scorecardAttributeId: 'a1', rating: R.StrongYes }],
        answers: [],
      });
      expect(c.saving()).toBe(false);
      expect(c.generalNotes()).toBe('saved');
      expect(toast.success).toHaveBeenCalledWith('Draft saved.');
    });

    it('shows the server error and clears saving on failure', () => {
      subs.saveMine.mockReturnValue(
        throwError(() => new HttpErrorResponse({ status: 409, error: { message: 'Already submitted' } })),
      );
      const { c } = create();
      c.saveDraft();
      expect(c.saving()).toBe(false);
      expect(toast.error).toHaveBeenCalledWith('Already submitted');
    });

    it('falls back to a generic message', () => {
      subs.saveMine.mockReturnValue(serverError());
      const { c } = create();
      c.saveDraft();
      expect(toast.error).toHaveBeenCalledWith("Couldn't save draft. Please try again.");
    });
  });

  describe('submit', () => {
    it('saves then submits, ending read-only', () => {
      subs.saveMine.mockReturnValue(of(sub()));
      subs.submitMine.mockReturnValue(of(sub({ status: S.Submitted, submittedAt: '2026-03-01T10:00:00Z' })));
      const { c } = create();
      c.submit();
      expect(subs.saveMine).toHaveBeenCalledWith('k1', expect.objectContaining({ overallRecommendation: R.Yes }));
      expect(subs.submitMine).toHaveBeenCalledWith('k1');
      expect(c.submitting()).toBe(false);
      expect(c.readOnly()).toBe(true);
      expect(toast.success).toHaveBeenCalledWith('Scorecard submitted.');
    });

    it('does not submit when the pre-save fails', () => {
      subs.saveMine.mockReturnValue(serverError());
      const { c } = create();
      c.submit();
      expect(subs.submitMine).not.toHaveBeenCalled();
      expect(c.submitting()).toBe(false);
      expect(toast.error).toHaveBeenCalledWith("Couldn't save draft before submitting. Please try again.");
    });

    it('reports a submit failure with the server message', () => {
      subs.saveMine.mockReturnValue(of(sub()));
      subs.submitMine.mockReturnValue(
        throwError(() => new HttpErrorResponse({ status: 400, error: { message: 'Recommendation required' } })),
      );
      const { c } = create();
      c.submit();
      expect(c.submitting()).toBe(false);
      expect(c.readOnly()).toBe(false);
      expect(toast.error).toHaveBeenCalledWith('Recommendation required');
    });

    it('falls back to a generic submit failure message', () => {
      subs.saveMine.mockReturnValue(of(sub()));
      subs.submitMine.mockReturnValue(serverError());
      const { c } = create();
      c.submit();
      expect(toast.error).toHaveBeenCalledWith("Couldn't submit scorecard. Please try again.");
    });
  });
});
