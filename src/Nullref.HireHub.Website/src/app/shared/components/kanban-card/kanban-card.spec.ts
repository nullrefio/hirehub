import { ComponentFixture, TestBed } from '@angular/core/testing';
import { BoardStageTimeStateConstants } from '../../../api/models/board-stage-time-state-constants';
import { CredentialReadinessReasonConstants } from '../../../api/models/credential-readiness-reason-constants';
import { OfferStatusConstants } from '../../../api/models/offer-status-constants';
import { SubmittalStatusConstants } from '../../../api/models/submittal-status-constants';
import { BoardCardSignals } from '../../models/board-signals';
import { KanbanCardComponent, KanbanCardTicket } from './kanban-card';

const signals = (over: Partial<BoardCardSignals> = {}): BoardCardSignals => ({
  ticketId: 't1',
  daysInStage: 2,
  targetDays: 3,
  stageTimeState: BoardStageTimeStateConstants.Within,
  hasResume: false,
  isReferral: false,
  jobIsConfidential: false,
  tags: [],
  tagOverflowCount: 0,
  noteCount: 0,
  unreadMessageCount: 0,
  otherActiveApplicationCount: 0,
  doNotReturn: [],
  hasLegalHold: false,
  automationFailed: false,
  requiredFieldsMissingCount: 0,
  feedbackOverdue: false,
  feedbackRemindersSent: 0,
  isBlocked: false,
  ...over,
});

const makeTicket = (over: Partial<KanbanCardTicket> = {}): KanbanCardTicket => ({
  id: 't1',
  title: 'HH-1',
  candidateId: 'c1',
  jobId: 'j1',
  currentStageId: 's1',
  currentStageEnteredAt: '2026-09-01T00:00:00Z',
  integrityFlagged: false,
  candidateName: 'Alice Smith',
  roleTitle: 'ICU Nurse',
  ...over,
});

describe('KanbanCardComponent', () => {
  let fixture: ComponentFixture<KanbanCardComponent>;
  let el: HTMLElement;

  function render(ticket: KanbanCardTicket, inputs: { compact?: boolean; stageName?: string } = {}): void {
    fixture = TestBed.createComponent(KanbanCardComponent);
    fixture.componentRef.setInput('ticket', ticket);
    fixture.componentRef.setInput('stageName', inputs.stageName ?? 'Phone screen');
    fixture.componentRef.setInput('compact', inputs.compact ?? false);
    fixture.detectChanges();
    el = fixture.nativeElement as HTMLElement;
  }

  const card = () => el.querySelector('.kanban-card') as HTMLElement;
  const filledDots = () => el.querySelectorAll('.kanban-card__dot.is-filled').length;
  const allDots = () => el.querySelectorAll('.kanban-card__dot').length;
  const pillTexts = () => [...el.querySelectorAll('.kanban-card__pill')].map((p) => p.textContent?.replace(/\s+/g, ' ').trim());

  beforeEach(() => TestBed.configureTestingModule({ imports: [KanbanCardComponent] }));

  describe('without signals', () => {
    it('renders as before: name, role, key, avatar, and no bar, dots, pills or icons', () => {
      render(makeTicket());
      expect(el.querySelector('.kanban-card__title')?.textContent).toContain('Alice Smith');
      expect(el.querySelector('.kanban-card__role')?.textContent).toContain('ICU Nurse');
      expect(el.querySelector('.kanban-card__id')?.textContent).toContain('HH-1');
      expect(card().className).not.toMatch(/kanban-card--stage-/);
      expect(el.querySelector('.kanban-card__stage-time')).toBeNull();
      expect(el.querySelector('.kanban-card__pills')).toBeNull();
      expect(el.querySelector('.kanban-card__signal')).toBeNull();
    });
  });

  describe('stage-time bar', () => {
    const cases: [BoardStageTimeStateConstants, string][] = [
      [BoardStageTimeStateConstants.Within, 'kanban-card--stage-within'],
      [BoardStageTimeStateConstants.AtTarget, 'kanban-card--stage-at-target'],
      [BoardStageTimeStateConstants.Over, 'kanban-card--stage-over'],
      [BoardStageTimeStateConstants.NoTarget, 'kanban-card--stage-none'],
    ];
    for (const [state, cls] of cases) {
      it(`${state} sets ${cls} and only that class`, () => {
        render(makeTicket({ signals: signals({ stageTimeState: state }) }));
        const stageClasses = [...card().classList].filter((c) => c.startsWith('kanban-card--stage-'));
        expect(stageClasses).toEqual([cls]);
      });
    }

    it('says the state in words on the stage-time element, not by colour alone', () => {
      render(makeTicket({ signals: signals({ stageTimeState: BoardStageTimeStateConstants.Over, daysInStage: 6 }) }));
      const st = el.querySelector('.kanban-card__stage-time') as HTMLElement;
      expect(st.getAttribute('title')).toBe('6 days in Phone screen (target 3)');
      expect(st.getAttribute('aria-label')).toBe('6 days in Phone screen (target 3). Over target.');
    });
  });

  describe('stage-time dots', () => {
    it('0 days fills no dots but still draws the five', () => {
      render(makeTicket({ signals: signals({ daysInStage: 0 }) }));
      expect(allDots()).toBe(5);
      expect(filledDots()).toBe(0);
      expect(el.querySelector('.kanban-card__days')?.textContent).toBe('0d');
    });

    it('partial: 1 day of a 3 day target fills 2', () => {
      render(makeTicket({ signals: signals({ daysInStage: 1 }) }));
      expect(filledDots()).toBe(2);
    });

    it('caps at 5 however long over target', () => {
      render(makeTicket({ signals: signals({ daysInStage: 40, stageTimeState: BoardStageTimeStateConstants.Over }) }));
      expect(filledDots()).toBe(5);
      expect(allDots()).toBe(5);
    });

    it('no target: no dots, just the plain text', () => {
      render(
        makeTicket({
          signals: signals({ targetDays: null, daysInStage: 3, stageTimeState: BoardStageTimeStateConstants.NoTarget }),
        }),
      );
      expect(allDots()).toBe(0);
      expect(el.querySelector('.kanban-card__days')?.textContent).toBe('3d');
      expect(el.querySelector('.kanban-card__stage-time')?.getAttribute('title')).toBe('3 days in Phone screen (no target)');
    });
  });

  describe('pills', () => {
    const many = signals({
      automationFailed: true,
      feedbackOverdue: true,
      feedbackExpected: 2,
      feedbackSubmitted: 0,
      offerStatus: OfferStatusConstants.Extended,
      jobShift: 'Day',
      requiredFieldsMissingCount: 1,
      tags: ['ICU'],
    });

    it('shows the credential readiness pill with a tooltip of what is missing and a spoken label (Chunk 53a)', () => {
      render(
        makeTicket({
          signals: signals({
            readiness: { required: 6, satisfied: 4, missing: [{ typeId: 'a', name: 'BLS', reason: CredentialReadinessReasonConstants.Missing }, { typeId: 'b', name: 'TB test', reason: CredentialReadinessReasonConstants.Expired }] },
          }),
        }),
      );
      expect(pillTexts()).toEqual(['4/6 ready']);
      const pill = el.querySelector('.kanban-card__pill--warning') as HTMLElement;
      expect(pill.getAttribute('title')).toContain('BLS (missing), TB test (expired)');
      expect(pill.getAttribute('aria-label')).toContain('2 required credentials not ready');
      expect(pill.getAttribute('role')).toBe('img');
    });

    it('shows at most three pills and a +n chip whose tooltip lists the rest', () => {
      render(makeTicket({ signals: many }));
      const texts = pillTexts();
      expect(texts.length).toBe(4);
      expect(texts.slice(0, 3)).toEqual(['Feedback overdue', 'Automation failed', 'Offer extended']);
      expect(texts[3]).toBe('+4');
      const chip = el.querySelector('.kanban-card__pill--more') as HTMLElement;
      const listed = chip.getAttribute('title')?.split('\n') ?? [];
      expect(listed.length).toBe(4);
      expect(listed.join(' ')).toContain('Shift: Day');
      expect(chip.getAttribute('aria-label')).toContain('4 more');
    });

    it('no chip with three or fewer pills', () => {
      render(makeTicket({ signals: signals({ automationFailed: true, jobShift: 'Day' }) }));
      expect(pillTexts().length).toBe(2);
      expect(el.querySelector('.kanban-card__pill--more')).toBeNull();
    });

    it('no pills row at all when nothing applies', () => {
      render(makeTicket({ signals: signals() }));
      expect(el.querySelector('.kanban-card__pills')).toBeNull();
    });

    it('every pill has text and a tooltip', () => {
      render(makeTicket({ signals: many }));
      for (const pill of el.querySelectorAll('.kanban-card__pill')) {
        expect(pill.textContent?.trim().length).toBeGreaterThan(0);
        expect(pill.getAttribute('title')?.length).toBeGreaterThan(0);
      }
    });
  });

  describe('footer icons and referral star', () => {
    const full = signals({
      hasResume: true,
      noteCount: 3,
      unreadMessageCount: 2,
      jobIsConfidential: true,
      hasLegalHold: true,
      isReferral: true,
    });

    it('shows resume, notes, unread, confidential and legal hold, each with title and aria-label', () => {
      render(makeTicket({ signals: full }));
      const signalEls = [...el.querySelectorAll('.kanban-card__signal')];
      expect(signalEls.length).toBe(6); // five footer icons + the referral star
      for (const s of signalEls) {
        expect(s.getAttribute('aria-label')?.length).toBeGreaterThan(0);
        expect(s.getAttribute('title')).toBe(s.getAttribute('aria-label'));
      }
      const labels = signalEls.map((s) => s.getAttribute('aria-label'));
      expect(labels).toEqual(
        expect.arrayContaining(['Resume attached', '3 notes', '2 unread messages', 'Confidential job', 'Legal hold', 'Referral']),
      );
    });

    it('unread is an accent dot plus the count', () => {
      render(makeTicket({ signals: signals({ unreadMessageCount: 1 }) }));
      const unread = el.querySelector('.kanban-card__signal--unread') as HTMLElement;
      expect(unread.querySelector('.kanban-card__unread-dot')).not.toBeNull();
      expect(unread.textContent?.trim()).toBe('1');
      expect(unread.getAttribute('aria-label')).toBe('1 unread message');
    });

    it('the referral star sits next to the name, in the head row', () => {
      render(makeTicket({ signals: full }));
      expect(el.querySelector('.kanban-card__head .kanban-card__referral')?.getAttribute('aria-label')).toBe('Referral');
    });

    it('draws no icons for signals that are zero or false', () => {
      render(makeTicket({ signals: signals() }));
      expect(el.querySelector('.kanban-card__signal')).toBeNull();
    });
  });

  describe('compact density', () => {
    it('keeps name, bar, dots and avatar; drops role, key, pills and footer icons', () => {
      render(
        makeTicket({
          assigneeName: 'Uma User',
          signals: signals({ automationFailed: true, hasResume: true, noteCount: 1, isReferral: true }),
        }),
        { compact: true },
      );
      expect(card().classList).toContain('kanban-card--compact');
      expect(card().classList).toContain('kanban-card--stage-within');
      expect(el.querySelector('.kanban-card__title')?.textContent).toContain('Alice Smith');
      expect(allDots()).toBe(5);
      expect(el.querySelector('.kanban-card__avatar')?.textContent?.trim()).toBe('UU');
      expect(el.querySelector('.kanban-card__role')).toBeNull();
      expect(el.querySelector('.kanban-card__id')).toBeNull();
      expect(el.querySelector('.kanban-card__pills')).toBeNull();
      expect(el.querySelector('.kanban-card__footer .kanban-card__signal')).toBeNull();
    });

    it('switching density re-derives the card', () => {
      render(makeTicket({ signals: signals({ automationFailed: true, hasResume: true }) }));
      expect(pillTexts().length).toBe(1);
      fixture.componentRef.setInput('compact', true);
      fixture.detectChanges();
      expect(pillTexts().length).toBe(0);
      fixture.componentRef.setInput('compact', false);
      fixture.detectChanges();
      expect(pillTexts().length).toBe(1);
    });
  });

  describe('integrity badge and confidential names (unchanged)', () => {
    it('shows the Flagged badge with the reason as its tooltip', () => {
      render(makeTicket({ integrityFlagged: true, integrityFlagReason: '5 applications from this IP' }));
      const badge = el.querySelector('.kanban-card__integrity-badge') as HTMLElement;
      expect(badge.textContent).toContain('Flagged');
      expect(badge.getAttribute('title')).toBe('5 applications from this IP');
    });

    it('falls back to the generic tooltip and stays visible in compact', () => {
      render(makeTicket({ integrityFlagged: true }), { compact: true });
      expect(el.querySelector('.kanban-card__integrity-badge')?.getAttribute('title')).toBe(
        'Flagged by application integrity checks',
      );
    });

    it('no badge when not flagged', () => {
      render(makeTicket({ signals: signals() }));
      expect(el.querySelector('.kanban-card__integrity-badge')).toBeNull();
    });

    it('shows whatever name it is given, untouched by signals (masking happens upstream)', () => {
      render(makeTicket({ candidateName: 'Confidential candidate', signals: signals({ jobIsConfidential: true }) }));
      expect(el.querySelector('.kanban-card__title')?.textContent).toContain('Confidential candidate');
    });
  });

  describe('accessibility', () => {
    it('every icon-bearing element carries an aria-label, and the icons themselves are hidden', () => {
      render(
        makeTicket({
          signals: signals({
            hasResume: true,
            noteCount: 1,
            unreadMessageCount: 1,
            jobIsConfidential: true,
            hasLegalHold: true,
            isReferral: true,
            automationFailed: true,
            nextInterviewStart: new Date(2026, 9, 20, 9, 0).toISOString(),
          }),
        }),
      );
      const icons = el.querySelectorAll('app-icon');
      expect(icons.length).toBeGreaterThan(0);
      for (const icon of icons) {
        expect(icon.getAttribute('aria-hidden')).toBe('true');
        const owner = icon.closest('[aria-label], .kanban-card__pill') as HTMLElement | null;
        expect(owner).not.toBeNull();
        expect((owner as HTMLElement).getAttribute('aria-label') ?? (owner as HTMLElement).textContent?.trim()).toBeTruthy();
      }
      for (const s of el.querySelectorAll('.kanban-card__signal')) {
        expect(s.getAttribute('aria-label')).toBeTruthy();
      }
    });
  });

  describe('no demographic data', () => {
    it('renders only text derived from the fields it is given', () => {
      render(makeTicket({ signals: signals({ jobSpecialty: 'Cardiology', tags: ['ICU'] }) }));
      expect(el.textContent).not.toMatch(/gender|race|ethnic|veteran|disab|age\b/i);
    });
  });

  describe('blocked (Chunk 52c)', () => {
    const blocked = (over: Partial<KanbanCardTicket> = {}) =>
      makeTicket({ blockedReason: 'Waiting on references', signals: signals({ isBlocked: true, blockedReason: 'Waiting on references' }), ...over });

    it('an unblocked card has no blocked class, flag icon or pill', () => {
      render(makeTicket({ signals: signals() }));
      expect(card().classList.contains('kanban-card--blocked')).toBe(false);
      expect(el.querySelector('.kanban-card__blocked-icon')).toBeNull();
      expect(pillTexts().join(' ')).not.toContain('Blocked');
    });

    it('a blocked card gets the blocked look and a flag pill that carries the reason as text', () => {
      render(blocked());
      expect(card().classList.contains('kanban-card--blocked')).toBe(true);
      expect(pillTexts()).toContain('Blocked: Waiting on references');
      const pill = el.querySelector('.kanban-card__pill--flag') as HTMLElement;
      expect(pill).not.toBeNull();
      expect(pill.getAttribute('title')).toBe('Blocked: Waiting on references');
      expect(pill.querySelector('app-icon')).not.toBeNull();
      // Distinct from the neutral integrity badge: a different element and class.
      expect(el.querySelector('.kanban-card__integrity-badge')).toBeNull();
    });

    it('stays visually and textually distinct from the integrity badge when both apply', () => {
      render(blocked({ integrityFlagged: true }));
      expect(el.querySelector('.kanban-card__integrity-badge')).not.toBeNull();
      expect(el.querySelector('.kanban-card__pill--flag')).not.toBe(el.querySelector('.kanban-card__integrity-badge'));
      expect(el.querySelector('.kanban-card__integrity-badge')?.textContent).not.toContain('Blocked');
    });

    it('a compact blocked card keeps a labelled flag icon, since the pill row is hidden', () => {
      render(blocked(), { compact: true });
      expect(el.querySelector('.kanban-card__pills')).toBeNull();
      const icon = el.querySelector('.kanban-card__blocked-icon') as HTMLElement;
      expect(icon.getAttribute('aria-label')).toBe('Blocked: Waiting on references');
      expect(icon.getAttribute('title')).toBe('Blocked: Waiting on references');
    });

    it('a blocked card whose signals have not loaded still shows the flag icon and blocked look', () => {
      render(makeTicket({ blockedReason: 'Waiting on references' }));
      expect(card().classList.contains('kanban-card--blocked')).toBe(true);
      expect(el.querySelector('.kanban-card__blocked-icon')).not.toBeNull();
    });

    it('a full card shows the pill, not a second flag icon', () => {
      render(blocked());
      expect(el.querySelector('.kanban-card__blocked-icon')).toBeNull();
    });
  });

  describe('card menu (Chunk 52c)', () => {
    function renderWithMenu(canBlock: boolean, selectable = false) {
      fixture = TestBed.createComponent(KanbanCardComponent);
      fixture.componentRef.setInput('ticket', makeTicket());
      fixture.componentRef.setInput('canBlock', canBlock);
      fixture.componentRef.setInput('selectable', selectable);
      const requests: { x: number; y: number; id: string }[] = [];
      const opened: unknown[] = [];
      fixture.componentInstance.menuRequested.subscribe((r) => requests.push({ x: r.x, y: r.y, id: r.ticket.id }));
      fixture.componentInstance.opened.subscribe((t) => opened.push(t));
      fixture.detectChanges();
      el = fixture.nativeElement as HTMLElement;
      return { requests, opened };
    }
    const menuBtn = () => el.querySelector('.kanban-card__menu-btn') as HTMLButtonElement | null;

    it('has no menu button and ignores the context menu without EditCandidates', () => {
      const { requests } = renderWithMenu(false);
      expect(menuBtn()).toBeNull();
      const event = new MouseEvent('contextmenu', { bubbles: true, cancelable: true });
      card().dispatchEvent(event);
      expect(requests).toEqual([]);
      expect(event.defaultPrevented).toBe(false);
    });

    it('the button is labelled with the candidate, requests the menu and does not open the ticket', () => {
      const { requests, opened } = renderWithMenu(true);
      expect(menuBtn()!.getAttribute('aria-label')).toBe('Actions for Alice Smith');
      expect(menuBtn()!.getAttribute('aria-haspopup')).toBe('menu');
      menuBtn()!.click();
      expect(requests).toHaveLength(1);
      expect(requests[0].id).toBe('t1');
      expect(opened).toEqual([]);
    });

    it('Enter and Space on the button do not bubble up to open the ticket', () => {
      const { opened } = renderWithMenu(true);
      for (const key of ['Enter', ' ']) {
        const event = new KeyboardEvent('keydown', { key, bubbles: true });
        menuBtn()!.dispatchEvent(event);
      }
      expect(opened).toEqual([]);
    });

    it('right-click requests the menu at the pointer and suppresses the browser menu', () => {
      const { requests } = renderWithMenu(true);
      const event = new MouseEvent('contextmenu', { bubbles: true, cancelable: true, clientX: 11, clientY: 22 });
      card().dispatchEvent(event);
      expect(requests).toEqual([{ x: 11, y: 22, id: 't1' }]);
      expect(event.defaultPrevented).toBe(true);
    });

    it('is off in bulk-select mode', () => {
      const { requests } = renderWithMenu(true, true);
      expect(menuBtn()).toBeNull();
      card().dispatchEvent(new MouseEvent('contextmenu', { bubbles: true, cancelable: true }));
      expect(requests).toEqual([]);
    });
  });

  describe('colour bar (Chunk 52d)', () => {
    const bar = () => el.querySelector('.kanban-card__bar') as HTMLElement | null;

    it('keeps the stage-time bar, and draws no bar element, when the card has no colour', () => {
      render(makeTicket({ signals: signals() }));
      expect(bar()).toBeNull();
      expect(card().className).not.toContain('kanban-card--coloured');
      expect(card().className).toContain('kanban-card--stage-within');
    });

    it('draws a bar in the mode colour, with the meaning as its tooltip and accessible label', () => {
      render(makeTicket({ signals: signals(), colour: { key: 'palette:rose', css: 'var(--board-color-rose)', label: 'Night shift' } }));
      expect(card().className).toContain('kanban-card--coloured');
      expect(card().style.getPropertyValue('--card-bar')).toBe('var(--board-color-rose)');
      expect(bar()?.getAttribute('title')).toBe('Night shift');
      expect(bar()?.getAttribute('aria-label')).toBe('Colour: Night shift');
      expect(bar()?.getAttribute('role')).toBe('img');
    });

    it('keeps the dots in the stage-time colour even when the bar means something else', () => {
      render(makeTicket({ signals: signals(), colour: { key: 'palette:rose', css: 'var(--board-color-rose)', label: 'x' } }));
      expect(card().className).toContain('kanban-card--stage-within');
      expect(filledDots()).toBeGreaterThan(0);
    });

    it('None mode: no bar at all', () => {
      render(makeTicket({ signals: signals(), colour: { key: 'none', css: null, label: '' } }));
      expect(bar()).toBeNull();
      expect(card().className).toContain('kanban-card--no-bar');
    });

    it('says who the newest submittal went to and how long ago, in the detailed layout only (Chunk 58a)', () => {
      const latestSubmittal = { status: SubmittalStatusConstants.Sent, contactName: 'Jo Ortiz', submittedAt: new Date(Date.now() - 3 * 86_400_000 - 3_600_000).toISOString() };
      render(makeTicket({ signals: signals({ latestSubmittal }) }));
      expect(el.querySelector('[data-testid="card-submittal"]')?.textContent).toContain('Sent to J. Ortiz · 3d');

      render(makeTicket({ signals: signals({ latestSubmittal }) }), { compact: true });
      expect(el.querySelector('[data-testid="card-submittal"]')).toBeNull();

      render(makeTicket({ signals: signals({ latestSubmittal: null }) }));
      expect(el.querySelector('[data-testid="card-submittal"]')).toBeNull();
    });

    it('shows only the pills of the company layout', () => {
      render(makeTicket({ signals: signals({ jobShift: 'Nights', tags: ['ICU'] }), pillLayout: ['tags'] }));
      expect(pillTexts()).toEqual(['ICU']);
    });
  });
});
