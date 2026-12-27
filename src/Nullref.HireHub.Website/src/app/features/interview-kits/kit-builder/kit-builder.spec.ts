import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { NEVER, Observable, of, throwError } from 'rxjs';
import { InterviewKit, SaveInterviewKitPayload, ScorecardAttributeCoverage } from '../../../shared/models/interview-kit';
import { Scorecard } from '../../../shared/models/scorecard';
import { Ticket } from '../../../shared/models/ticket';
import { ToastService } from '../../../shared/notifications/toast.service';
import { InterviewKitService } from '../../../shared/services/interview-kit.service';
import { ScorecardService } from '../../../shared/services/scorecard.service';
import { TicketService } from '../../board/ticket.service';
import { KitBuilderComponent } from './kit-builder';
import { ConfirmService } from '../../../shared/services/confirm.service';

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
    {
      id: 'c2',
      scorecardId: 'sc1',
      name: 'Team',
      displayOrder: 1,
      attributes: [{ id: 'a3', scorecardCategoryId: 'c2', name: 'Comms', displayOrder: 0 }],
    },
  ],
};
const kit = (over: Partial<InterviewKit> = {}): InterviewKit => ({
  id: 'k1',
  interviewPanelId: 'p1',
  name: 'Kit',
  focusAttributeIds: ['a1'],
  customQuestions: [{ id: 'q1', interviewKitId: 'k1', text: 'Why?', scorecardAttributeId: 'a2' }],
  ...over,
});
const notFound = () => throwError(() => new HttpErrorResponse({ status: 404 }));
const serverError = () => throwError(() => new HttpErrorResponse({ status: 500 }));
const input = (value: string) => ({ target: { value } }) as unknown as Event;

describe('KitBuilderComponent', () => {
  const confirmSvc = { confirmDelete: vi.fn().mockResolvedValue(true), confirm: vi.fn().mockResolvedValue(true) };
  const ticketGet = vi.fn<(id: string) => Observable<Ticket>>();
  const scGet = vi.fn<(id: string) => Observable<Scorecard>>();
  const kits = {
    get: vi.fn<(id: string) => Observable<InterviewKit>>(),
    create: vi.fn<(id: string, p: SaveInterviewKitPayload) => Observable<InterviewKit>>(),
    update: vi.fn<(id: string, p: SaveInterviewKitPayload) => Observable<InterviewKit>>(),
    getCoverage: vi.fn<(t: string, ex?: string) => Observable<ScorecardAttributeCoverage[]>>(),
  };
  const toast = { success: vi.fn(), error: vi.fn() };

  function create() {
    TestBed.configureTestingModule({
      imports: [KitBuilderComponent],
      providers: [
        { provide: ConfirmService, useValue: confirmSvc },
        provideRouter([]),
        {
          provide: ActivatedRoute,
          useValue: { snapshot: { paramMap: convertToParamMap({ ticketId: 't1', panelId: 'p1' }) } },
        },
        { provide: TicketService, useValue: { get: ticketGet } },
        { provide: ScorecardService, useValue: { get: scGet } },
        { provide: InterviewKitService, useValue: kits },
        { provide: ToastService, useValue: toast },
      ],
    });
    const fixture = TestBed.createComponent(KitBuilderComponent);
    fixture.detectChanges();
    return { c: fixture.componentInstance, fixture, el: fixture.nativeElement as HTMLElement };
  }

  beforeEach(() => {
    [ticketGet, scGet, ...Object.values(kits), toast.success, toast.error].forEach((f) => f.mockReset());
    ticketGet.mockReturnValue(of({ id: 't1', jobId: 'j1' } as Ticket));
    scGet.mockReturnValue(of(scorecard));
    kits.get.mockReturnValue(of(kit()));
    kits.getCoverage.mockReturnValue(of([{ scorecardAttributeId: 'a1', name: 'Coding', coverageCount: 2 }]));
  });

  describe('load', () => {
    it('shows a busy skeleton (and no error state) while loading', () => {
      ticketGet.mockReturnValue(NEVER);
      const { c, el } = create();
      expect(c.loading()).toBe(true);
      expect(el.querySelector('[aria-busy="true"] app-skeleton')).not.toBeNull();
      expect(el.textContent).not.toContain("Couldn't load");
    });

    it('loads ticket, scorecard, kit and coverage (excluding own kit) and fills the form', () => {
      const { c } = create();
      expect(ticketGet).toHaveBeenCalledWith('t1');
      expect(scGet).toHaveBeenCalledWith('j1');
      expect(kits.get).toHaveBeenCalledWith('p1');
      expect(kits.getCoverage).toHaveBeenCalledWith('t1', 'k1');
      expect(c.loading()).toBe(false);
      expect(c.jobId()).toBe('j1');
      expect(c.noKit()).toBe(false);
      expect(c.name()).toBe('Kit');
      expect(c.focusAttributeIds()).toEqual(['a1']);
      expect(c.customQuestions()).toEqual([{ text: 'Why?', scorecardAttributeId: 'a2' }]);
      expect(c.coverageCountFor('a1')).toBe(2);
      expect(c.coverageCountFor('a2')).toBe(0);
    });

    it('maps a null kit name and untagged question to empty strings', () => {
      kits.get.mockReturnValue(
        of(kit({ name: null, customQuestions: [{ id: 'q', interviewKitId: 'k1', text: 'x', scorecardAttributeId: null }] })),
      );
      const { c } = create();
      expect(c.name()).toBe('');
      expect(c.customQuestions()[0].scorecardAttributeId).toBe('');
    });

    it('sets loadError when the ticket fetch fails', () => {
      ticketGet.mockReturnValue(serverError());
      const { c, el } = create();
      expect(c.loadError()).toBe(true);
      expect(c.loading()).toBe(false);
      expect(scGet).not.toHaveBeenCalled();
      expect(el.querySelector('.kit-builder-page__load-error')).not.toBeNull();
    });

    it('treats a scorecard 404 as noScorecard with a link to set one up', () => {
      scGet.mockReturnValue(notFound());
      const { c, el } = create();
      expect(c.noScorecard()).toBe(true);
      expect(c.loadError()).toBe(false);
      expect(kits.get).not.toHaveBeenCalled();
      expect(el.querySelector('.kit-builder-page__scorecard-link')?.getAttribute('href')).toBe('/jobs/j1/scorecard');
    });

    it('treats other scorecard failures as loadError', () => {
      scGet.mockReturnValue(serverError());
      const { c } = create();
      expect(c.loadError()).toBe(true);
      expect(c.noScorecard()).toBe(false);
    });

    it('treats a kit 404 as "create" mode with an empty form and un-excluded coverage', () => {
      kits.get.mockReturnValue(notFound());
      const { c, el } = create();
      expect(c.noKit()).toBe(true);
      expect(c.kit()).toBeNull();
      expect(c.focusAttributeIds()).toEqual([]);
      expect(kits.getCoverage).toHaveBeenCalledWith('t1', undefined);
      expect(el.querySelector('h1')?.textContent).toContain('Create interview kit');
      expect(el.textContent).toContain('Create kit');
      expect(el.querySelector('.kit-builder-page__submissions-link')).toBeNull();
    });

    it('treats other kit failures as loadError', () => {
      kits.get.mockReturnValue(serverError());
      const { c } = create();
      expect(c.loadError()).toBe(true);
      expect(c.loading()).toBe(false);
    });

    it('ignores a coverage failure (informational only)', () => {
      kits.getCoverage.mockReturnValue(serverError());
      const { c } = create();
      expect(c.loading()).toBe(false);
      expect(c.loadError()).toBe(false);
      expect(c.coverage()).toEqual([]);
    });

    it('shows edit-mode links to submission pages for an existing kit', () => {
      const { el } = create();
      const hrefs = Array.from(el.querySelectorAll('.kit-builder-page__submissions-link')).map((a) =>
        a.getAttribute('href'),
      );
      expect(hrefs).toEqual([
        '/tickets/t1/interview-panels/p1/kit/submission',
        '/tickets/t1/interview-panels/p1/kit/submissions',
      ]);
    });
  });

  describe('helpers and focus attributes', () => {
    it('allAttributes flattens with category names; empty without a scorecard', () => {
      const { c } = create();
      expect(c.allAttributes().map((r) => [r.attribute.id, r.categoryName])).toEqual([
        ['a1', 'Tech'],
        ['a2', 'Tech'],
        ['a3', 'Team'],
      ]);
      c.scorecard.set(null);
      expect(c.allAttributes()).toEqual([]);
    });

    it('toggles focus attributes on and off', () => {
      const { c } = create();
      c.toggleFocusAttribute('a2');
      expect(c.isFocusAttribute('a2')).toBe(true);
      c.toggleFocusAttribute('a2');
      expect(c.isFocusAttribute('a2')).toBe(false);
    });

    it('rejects a 7th focus attribute with a toast, but still allows deselecting at the cap', () => {
      const { c } = create();
      c.focusAttributeIds.set(['1', '2', '3', '4', '5', '6']);
      expect(c.atFocusAttributeLimit()).toBe(true);
      c.toggleFocusAttribute('7');
      expect(c.focusAttributeIds()).toHaveLength(6);
      expect(toast.error).toHaveBeenCalledWith('You can pick at most 6 focus attributes.');
      c.toggleFocusAttribute('3');
      expect(c.focusAttributeIds()).toEqual(['1', '2', '4', '5', '6']);
      expect(c.atFocusAttributeLimit()).toBe(false);
    });

    it('disables unchecked checkboxes at the cap', () => {
      const { c, fixture, el } = create();
      c.focusAttributeIds.set(['a1', 'x2', 'x3', 'x4', 'x5', 'x6']);
      fixture.detectChanges();
      const boxes = el.querySelectorAll<HTMLInputElement>('.kit-builder-page__attribute-row input[type=checkbox]');
      expect(boxes[0].disabled).toBe(false);
      expect(boxes[1].disabled).toBe(true);
      expect(el.querySelector('.kit-builder-page__limit-note')).not.toBeNull();
    });
  });

  describe('custom questions', () => {
    it('adds, edits, tags and removes questions by index', async () => {
      const { c } = create();
      c.addCustomQuestion();
      expect(c.customQuestions()).toHaveLength(2);
      c.updateCustomQuestionText(1, input('New q'));
      c.updateCustomQuestionAttribute(1, input('a3'));
      expect(c.customQuestions()[1]).toEqual({ text: 'New q', scorecardAttributeId: 'a3' });
      expect(c.customQuestions()[0].text).toBe('Why?');
      await c.removeCustomQuestion(0);
      expect(c.customQuestions()).toEqual([{ text: 'New q', scorecardAttributeId: 'a3' }]);
    });

    it('onNameInput updates the name', () => {
      const { c } = create();
      c.onNameInput(input('Renamed'));
      expect(c.name()).toBe('Renamed');
    });
  });

  describe('submit', () => {
    it('updates an existing kit, dropping blank questions and empty tags', () => {
      kits.update.mockReturnValue(of(kit({ name: 'Saved' })));
      const { c } = create();
      c.addCustomQuestion();
      c.addCustomQuestion();
      c.updateCustomQuestionText(1, input('Tagless'));
      c.updateCustomQuestionText(2, input('   '));
      kits.getCoverage.mockClear();
      c.submit();
      expect(kits.create).not.toHaveBeenCalled();
      expect(kits.update).toHaveBeenCalledWith('p1', {
        name: 'Kit',
        focusAttributeIds: ['a1'],
        customQuestions: [
          { text: 'Why?', scorecardAttributeId: 'a2' },
          { text: 'Tagless', scorecardAttributeId: undefined },
        ],
      });
      expect(c.saving()).toBe(false);
      expect(c.name()).toBe('Saved');
      expect(kits.getCoverage).toHaveBeenCalledWith('t1', 'k1');
      expect(toast.success).toHaveBeenCalledWith('Interview kit updated.');
    });

    it('creates a new kit when none exists and omits an empty name', () => {
      kits.get.mockReturnValue(notFound());
      kits.create.mockReturnValue(of(kit()));
      const { c } = create();
      c.submit();
      expect(kits.update).not.toHaveBeenCalled();
      expect(kits.create).toHaveBeenCalledWith('p1', { name: undefined, focusAttributeIds: [], customQuestions: [] });
      expect(c.noKit()).toBe(false);
      expect(c.kit()?.id).toBe('k1');
      expect(toast.success).toHaveBeenCalledWith('Interview kit created.');
    });

    it('surfaces the server message on failure and clears saving', () => {
      kits.update.mockReturnValue(
        throwError(() => new HttpErrorResponse({ status: 400, error: { message: 'Too many attributes' } })),
      );
      const { c } = create();
      c.submit();
      expect(c.saving()).toBe(false);
      expect(toast.error).toHaveBeenCalledWith('Too many attributes');
      expect(toast.success).not.toHaveBeenCalled();
    });

    it('falls back to a generic message when the error has no body', () => {
      kits.update.mockReturnValue(serverError());
      const { c } = create();
      c.submit();
      expect(toast.error).toHaveBeenCalledWith("Couldn't save interview kit. Please try again.");
    });
  });
});
