import { CdkDragDrop } from '@angular/cdk/drag-drop';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { CalendarEventKindConstants } from '../../api/models/calendar-event-kind-constants';
import { AuthService } from '../../core/auth/auth.service';
import { HelpPreferencesService } from '../../shared/tours/help-preferences.service';
import { CalendarDataService } from './calendar-data.service';
import { makeAllDay, makeCalendar, makeEvent, makeUnscheduled, makeUnscheduledList } from './calendar-fixtures';
import { CalendarPageComponent } from './calendar-page';
import { PREFS_KEY } from './calendar-view';

describe('CalendarPageComponent', () => {
  const events = vi.fn();
  const unscheduled = vi.fn();

  /** Wednesday 14 October 2026, 10:00 local. */
  const TODAY = new Date(2026, 9, 14, 10, 0);

  function create(query: Record<string, string> = {}) {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        { provide: CalendarDataService, useValue: { events, unscheduled } },
        { provide: HelpPreferencesService, useValue: { hintsEnabled: signal(true) } },
        { provide: AuthService, useValue: { currentUser: () => ({ userId: 'me' }), hasPermission: () => true } },
        { provide: ActivatedRoute, useValue: { snapshot: { queryParamMap: { get: (k: string) => query[k] ?? null } } } },
      ],
    });
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const fixture = TestBed.createComponent(CalendarPageComponent);
    fixture.detectChanges();
    return { fixture, component: fixture.componentInstance, navigate, el: fixture.nativeElement as HTMLElement };
  }

  const q = (el: HTMLElement, id: string) => el.querySelector(`[data-testid="${id}"]`) as HTMLElement | null;
  const cell = (el: HTMLElement, day: string) => el.querySelector(`td[data-day="${day}"]`) as HTMLElement;

  beforeEach(() => {
    vi.useFakeTimers({ toFake: ['Date'] });
    vi.setSystemTime(TODAY);
    localStorage.removeItem(PREFS_KEY);
    events.mockReset();
    unscheduled.mockReset();
    events.mockReturnValue(
      of(
        makeCalendar([
          makeEvent(),
          makeEvent({ kind: CalendarEventKindConstants.Submittal, title: 'Sent to client: Ada Lovelace, ICU RN', start: new Date(2026, 9, 14, 15, 0).toISOString(), end: null }),
          makeAllDay(CalendarEventKindConstants.AssignmentStart, '2026-10-20', 'Starts: Grace Hopper at Mercy North'),
          makeAllDay(CalendarEventKindConstants.CredentialExpiry, '2026-10-22', 'BLS expires: Ada Lovelace', { ticketId: null }),
        ]),
      ),
    );
    unscheduled.mockReturnValue(of(makeUnscheduledList([makeUnscheduled(), makeUnscheduled({ ticketId: 'u2', candidateName: 'Alan Turing' })], 2)));
  });

  afterEach(() => vi.useRealTimers());

  it('asks for the whole month grid with every kind, and puts each event on its day with the kind in words', () => {
    const { el } = create();

    expect(events).toHaveBeenCalledWith({ from: '2026-09-28', to: '2026-11-01', mine: false });
    expect(q(el, 'calendar-period')?.textContent?.trim()).toBe('October 2026');
    expect(el.querySelectorAll('td[data-day]').length).toBe(35);
    const wednesday = cell(el, '2026-10-14');
    expect(wednesday.querySelectorAll('li.calendar-page__event').length).toBe(2);
    expect(wednesday.textContent).toContain('Interview:');
    expect(wednesday.textContent).toContain('Submittal:');
    expect(cell(el, '2026-10-20').querySelector('li')?.getAttribute('data-kind')).toBe('AssignmentStart');
    expect(cell(el, '2026-10-20').textContent).toContain('Assignment start:');
    expect(cell(el, '2026-10-22').textContent).toContain('Credential expiry:');
  });

  it('marks today with aria-current, a tag and a word in the label, and describes every day', () => {
    const { el } = create();

    const today = cell(el, '2026-10-14');
    expect(today.getAttribute('aria-current')).toBe('date');
    expect(today.textContent).toContain('Today');
    expect(today.getAttribute('aria-label')).toBe('Wednesday 14 October 2026, today, 2 events');
    expect(cell(el, '2026-10-15').getAttribute('aria-label')).toBe('Thursday 15 October 2026, no events');
    expect(cell(el, '2026-10-15').getAttribute('aria-current')).toBeNull();
    expect(cell(el, '2026-10-20').getAttribute('aria-label')).toBe('Tuesday 20 October 2026, 1 event');
  });

  it('opens a details dialog from an event, linking to its application or, with none, to the candidate', () => {
    const { el, fixture, component } = create();

    (cell(el, '2026-10-14').querySelector('.calendar-page__event-button') as HTMLElement).click();
    fixture.detectChanges();
    expect(q(el, 'calendar-event-dialog')?.textContent).toContain('Interview');
    expect(q(el, 'calendar-event-open')?.getAttribute('href')).toBe('/tickets/t1');

    component.closeEvent();
    fixture.detectChanges();
    expect(q(el, 'calendar-event-dialog')).toBeNull();

    (cell(el, '2026-10-22').querySelector('.calendar-page__event-button') as HTMLElement).click();
    fixture.detectChanges();
    expect(q(el, 'calendar-event-open')?.getAttribute('href')).toBe('/candidates/c2');
    expect(q(el, 'calendar-event-dialog')?.textContent).toContain('BLS expires: Ada Lovelace');
    expect(q(el, 'calendar-event-dialog')?.textContent).toContain('All day');
  });

  it('clicking an event opens the dialog without selecting its day', () => {
    const { el, fixture, component } = create();

    (cell(el, '2026-10-14').querySelector('.calendar-page__event-button') as HTMLElement).click();
    fixture.detectChanges();

    expect(component.selectedDay()).toBeNull();
    expect(q(el, 'calendar-day-panel')).toBeNull();
  });

  it('selecting a day lists its events under the grid, and selecting it again closes the list', () => {
    const { el, fixture } = create();

    cell(el, '2026-10-14').click();
    fixture.detectChanges();

    expect(cell(el, '2026-10-14').getAttribute('aria-selected')).toBe('true');
    const panel = q(el, 'calendar-day-panel')!;
    expect(panel.textContent).toContain('Wednesday');
    expect(panel.querySelectorAll('li').length).toBe(2);

    cell(el, '2026-10-14').click();
    fixture.detectChanges();
    expect(q(el, 'calendar-day-panel')).toBeNull();
  });

  it('selects the focused day with Enter and says so when a selected day is empty', () => {
    const { el, fixture } = create();
    const day = cell(el, '2026-10-15');

    day.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
    fixture.detectChanges();

    expect(q(el, 'calendar-day-empty')).not.toBeNull();
  });

  it('opens an event from the day panel', () => {
    const { el, fixture } = create();
    cell(el, '2026-10-14').click();
    fixture.detectChanges();

    (q(el, 'calendar-day-panel')!.querySelector('button.calendar-page__link') as HTMLElement).click();
    fixture.detectChanges();

    expect(q(el, 'calendar-event-dialog')).not.toBeNull();
  });

  it('tells a screen reader how many events of which kinds there are', () => {
    const { el } = create();

    expect(q(el, 'calendar-summary')?.textContent).toBe('4 events in October 2026 (all tickets): 1 interview, 1 submittal, 1 assignment start, 1 credential expiry.');
    expect(q(el, 'calendar-summary')?.getAttribute('aria-live')).toBe('polite');
  });

  it('offers a toggle per kind with its count, hides a kind without a new request, and remembers it', () => {
    const { el, fixture } = create();
    events.mockClear();

    expect(q(el, 'calendar-kind-Interview')?.getAttribute('aria-pressed')).toBe('true');
    expect(q(el, 'calendar-kind-Interview')?.textContent).toContain('Interview');
    q(el, 'calendar-kind-Interview')!.click();

    expect(events).not.toHaveBeenCalled();
    fixture.detectChanges();
    expect(q(el, 'calendar-kind-Interview')?.getAttribute('aria-pressed')).toBe('false');
    expect(cell(el, '2026-10-14').querySelectorAll('li').length).toBe(1);
    expect(JSON.parse(localStorage.getItem(PREFS_KEY)!).hidden).toEqual(['Interview']);
  });

  it('shows only the kinds the server says the viewer has', () => {
    events.mockReturnValue(of(makeCalendar([makeEvent()], { kinds: [CalendarEventKindConstants.Interview, CalendarEventKindConstants.SlotOffer, CalendarEventKindConstants.Submittal] })));
    const { el } = create();

    expect(q(el, 'calendar-kind-Interview')).not.toBeNull();
    expect(q(el, 'calendar-kind-AssignmentStart')).toBeNull();
    expect(q(el, 'calendar-kind-CredentialExpiry')).toBeNull();
  });

  it('reloads both the events and the unscheduled list for Mine', () => {
    const { el, fixture } = create();
    events.mockClear();
    unscheduled.mockClear();

    q(el, 'calendar-mine')!.click();

    expect(events).toHaveBeenCalledWith({ from: '2026-09-28', to: '2026-11-01', mine: true });
    expect(unscheduled).toHaveBeenCalledWith(true);
    fixture.detectChanges();
    expect(q(el, 'calendar-mine')?.getAttribute('aria-pressed')).toBe('true');
    expect(q(el, 'calendar-everyone')?.getAttribute('aria-pressed')).toBe('false');
  });

  it('starts on Mine, week and a day from the address', () => {
    const { el } = create({ mine: '1', span: 'week', date: '2026-10-21' });

    expect(events).toHaveBeenCalledWith({ from: '2026-10-19', to: '2026-10-25', mine: true });
    expect(q(el, 'calendar-period')?.textContent?.trim()).toBe('19 to 25 October 2026');
    expect(el.querySelectorAll('td[data-day]').length).toBe(7);
  });

  it('moves by month and by week, and Today comes back', () => {
    const { el, fixture } = create();

    q(el, 'calendar-next')!.click();
    fixture.detectChanges();
    expect(q(el, 'calendar-period')?.textContent?.trim()).toBe('November 2026');
    expect(events).toHaveBeenLastCalledWith({ from: '2026-10-26', to: '2026-12-06', mine: false });

    q(el, 'calendar-prev')!.click();
    q(el, 'calendar-prev')!.click();
    fixture.detectChanges();
    expect(q(el, 'calendar-period')?.textContent?.trim()).toBe('September 2026');

    q(el, 'calendar-today')!.click();
    fixture.detectChanges();
    expect(q(el, 'calendar-period')?.textContent?.trim()).toBe('October 2026');

    q(el, 'calendar-span-week')!.click();
    fixture.detectChanges();
    expect(q(el, 'calendar-period')?.textContent?.trim()).toBe('12 to 18 October 2026');
    q(el, 'calendar-next')!.click();
    fixture.detectChanges();
    expect(q(el, 'calendar-period')?.textContent?.trim()).toBe('19 to 25 October 2026');
    expect(events).toHaveBeenLastCalledWith({ from: '2026-10-19', to: '2026-10-25', mine: false });
  });

  it('is one tab stop; arrow keys move focus between days, Page Down changes the month', () => {
    const { el, fixture, component } = create();

    expect(cell(el, '2026-10-14').getAttribute('tabindex')).toBe('0');
    expect(cell(el, '2026-10-15').getAttribute('tabindex')).toBe('-1');
    expect(el.querySelectorAll('td[tabindex="0"]').length).toBe(1);

    cell(el, '2026-10-14').dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight', bubbles: true }));
    fixture.detectChanges();
    expect(component.focusedDay()).toBe('2026-10-15');
    expect(cell(el, '2026-10-15').getAttribute('tabindex')).toBe('0');
    expect(cell(el, '2026-10-14').getAttribute('tabindex')).toBe('-1');

    cell(el, '2026-10-15').dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowDown', bubbles: true }));
    expect(component.focusedDay()).toBe('2026-10-22');

    cell(el, '2026-10-22').dispatchEvent(new KeyboardEvent('keydown', { key: 'PageDown', bubbles: true }));
    fixture.detectChanges();
    expect(q(el, 'calendar-period')?.textContent?.trim()).toBe('November 2026');
    expect(component.focusedDay()).toBe('2026-11-01');
  });

  it('follows the focus into the next month when an arrow key leaves the grid', () => {
    const { el, fixture, component } = create();
    component.focusedDay.set('2026-11-01');
    fixture.detectChanges();

    cell(el, '2026-11-01').dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight', bubbles: true }));
    fixture.detectChanges();

    expect(component.focusedDay()).toBe('2026-11-02');
    expect(q(el, 'calendar-period')?.textContent?.trim()).toBe('November 2026');
  });

  it('leaves keys alone when they come from a link inside a day', () => {
    const { el, component } = create();
    const link = cell(el, '2026-10-14').querySelector('.calendar-page__event-button')!;

    link.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight', bubbles: true }));

    expect(component.focusedDay()).toBe('2026-10-14');
  });

  it('lists only the first events of a busy month day and opens the whole day for the rest', () => {
    const crowded = Array.from({ length: 5 }, (_, i) => makeEvent({ title: `Interview ${i}`, start: new Date(2026, 9, 14, 8 + i, 0).toISOString() }));
    events.mockReturnValue(of(makeCalendar(crowded)));
    const { el, fixture } = create();

    expect(cell(el, '2026-10-14').querySelectorAll('li').length).toBe(3);
    const more = cell(el, '2026-10-14').querySelector('.calendar-page__more') as HTMLElement;
    expect(more.textContent?.trim()).toBe('+2 more');

    more.click();
    fixture.detectChanges();

    expect(q(el, 'calendar-day-panel')!.querySelectorAll('li').length).toBe(5);

    (q(el, 'calendar-day-week') as HTMLElement).click();
    fixture.detectChanges();

    expect(q(el, 'calendar-period')?.textContent?.trim()).toBe('12 to 18 October 2026');
    expect(cell(el, '2026-10-14').querySelectorAll('li').length).toBe(5);
  });

  it('has a list layout by day for screen readers, with the kind written out and no grid', () => {
    const { el, fixture } = create();

    q(el, 'calendar-layout-list')!.click();
    fixture.detectChanges();

    expect(q(el, 'calendar-grid')).toBeNull();
    const list = q(el, 'calendar-list')!;
    expect([...list.querySelectorAll('h3')].map((h) => h.textContent?.trim())).toEqual(['Wednesday 14 October 2026', 'Tuesday 20 October 2026', 'Thursday 22 October 2026']);
    expect(list.textContent).toContain('Assignment start');
    expect(list.textContent).toContain('All day');
    expect(list.querySelectorAll('li').length).toBe(4);
    expect(JSON.parse(localStorage.getItem(PREFS_KEY)!).layout).toBe('list');
  });

  it('says so when the list has nothing to show', () => {
    events.mockReturnValue(of(makeCalendar([])));
    const { el, fixture } = create();

    q(el, 'calendar-layout-list')!.click();
    fixture.detectChanges();

    expect(q(el, 'calendar-empty')?.textContent).toContain('Nothing to show in October 2026');
  });

  it('shows a retry when the events cannot be loaded, and warns when the answer was cut short', () => {
    events.mockReturnValueOnce(throwError(() => new Error('boom')));
    const { el, fixture } = create();

    expect(q(el, 'calendar-error')?.getAttribute('role')).toBe('alert');
    events.mockReturnValue(of(makeCalendar([], { truncated: true })));
    (q(el, 'calendar-error')!.querySelector('button') as HTMLElement).click();
    fixture.detectChanges();

    expect(q(el, 'calendar-error')).toBeNull();
    expect(q(el, 'calendar-truncated')).not.toBeNull();
  });

  describe('Unscheduled panel', () => {
    it('lists the candidates waiting for a time, with a count and a Schedule button each', () => {
      const { el } = create();

      expect(unscheduled).toHaveBeenCalledWith(false);
      expect(q(el, 'calendar-unscheduled-count')?.textContent?.trim()).toBe('2');
      expect(q(el, 'calendar-card-u1')?.textContent).toContain('Grace Hopper');
      expect(q(el, 'calendar-card-u1')?.textContent).toContain('ER Nurse');
      expect(q(el, 'calendar-card-u1')?.textContent).toContain('Nothing booked; in Interview for 5d');
      expect(q(el, 'calendar-card-u1')?.querySelector('a')?.getAttribute('href')).toBe('/tickets/u1');
      expect(q(el, 'calendar-card-u2')?.querySelector('button')?.getAttribute('aria-label')).toBe('Schedule Alan Turing');
    });

    it('says so when nobody is waiting, and offers a retry when the list cannot load', () => {
      unscheduled.mockReturnValueOnce(of(makeUnscheduledList([])));
      const first = create();
      expect(q(first.el, 'calendar-unscheduled-empty')).not.toBeNull();
      TestBed.resetTestingModule();

      unscheduled.mockReturnValueOnce(throwError(() => new Error('boom')));
      const { el } = create();
      expect(q(el, 'calendar-unscheduled-error')?.getAttribute('role')).toBe('alert');
    });

    it('says how many are not shown when the list is longer than what came back', () => {
      unscheduled.mockReturnValue(of(makeUnscheduledList([makeUnscheduled()], 250)));
      const { el } = create();

      expect(el.querySelector('.calendar-page__note')?.textContent).toContain('Showing 1 of 250');
    });

    it('opens the scheduling choice on a drop onto a day, with that day filled in', async () => {
      const { el, fixture, component } = create();
      const item = makeUnscheduled();
      const from = {} as never;

      component.onDrop({ item: { data: item }, previousContainer: from, container: {} as never } as unknown as CdkDragDrop<string, string, typeof item>, '2026-10-20');
      fixture.detectChanges();
      await fixture.whenStable();

      expect(component.schedulePick()).toBe(item);
      expect(q(el, 'calendar-schedule-dialog')).not.toBeNull();
      expect((q(el, 'calendar-schedule-date') as HTMLInputElement).value).toBe('2026-10-20');
      expect(document.body.textContent).toContain('Grace Hopper');
    });

    it('ignores a drop back onto the list it came from', () => {
      const { component } = create();
      const same = {} as never;

      component.onDrop({ item: { data: makeUnscheduled() }, previousContainer: same, container: same } as unknown as CdkDragDrop<string, string, ReturnType<typeof makeUnscheduled>>, '2026-10-20');

      expect(component.schedulePick()).toBeNull();
    });

    it('bumps the drag epoch on a drop so the dropped card is drawn again', () => {
      const { component } = create();
      const before = component.dragEpoch();

      component.onDrop({ item: { data: makeUnscheduled() }, previousContainer: {} as never, container: {} as never } as unknown as CdkDragDrop<string, string, ReturnType<typeof makeUnscheduled>>, '2026-10-20');

      expect(component.dragEpoch()).toBe(before + 1);
    });

    it('opens the same choice from the Schedule button (the keyboard way), starting from today', () => {
      const { el, fixture, component } = create();

      (q(el, 'calendar-card-u2')!.querySelector('[data-testid="calendar-schedule"]') as HTMLElement).click();
      fixture.detectChanges();

      expect(component.schedulePick()?.ticketId).toBe('u2');
      expect(component.scheduleDate()).toBe('2026-10-14');
    });

    it('opens the application with the offer builder and the day when asked for times to be offered', () => {
      const { fixture, component, navigate } = create();
      component.openSchedule(makeUnscheduled(), '2026-10-20');
      fixture.detectChanges();

      (document.querySelector('[data-testid="calendar-choose-offer"] button') as HTMLElement).click();

      expect(navigate).toHaveBeenCalledWith(['/tickets', 'u1'], { queryParams: { schedule: 'offer', date: '2026-10-20' } });
      expect(component.schedulePick()).toBeNull();
    });

    it('opens the application with the direct booking form and the day when asked to book', () => {
      const { fixture, component, navigate } = create();
      component.openSchedule(makeUnscheduled(), '2026-10-21');
      fixture.detectChanges();

      (document.querySelector('[data-testid="calendar-choose-panel"] button') as HTMLElement).click();

      expect(navigate).toHaveBeenCalledWith(['/tickets', 'u1'], { queryParams: { schedule: 'panel', date: '2026-10-21' } });
    });

    it('does not offer a day in the past', () => {
      const { fixture, component, navigate } = create();
      component.openSchedule(makeUnscheduled(), '2026-10-13');
      fixture.detectChanges();

      expect(document.querySelector('[data-testid="calendar-schedule-past"]')?.textContent).toContain('today or a later day');
      expect(component.canChooseSchedule()).toBe(false);
      component.choose('panel');

      expect(navigate).not.toHaveBeenCalled();
    });

    it('closes the choice without going anywhere', () => {
      const { fixture, component, navigate } = create();
      component.openSchedule(makeUnscheduled(), '2026-10-20');
      fixture.detectChanges();

      component.closeSchedule();
      fixture.detectChanges();

      expect(document.querySelector('[data-testid="calendar-schedule-dialog"]')).toBeNull();
      expect(navigate).not.toHaveBeenCalled();
    });
  });
});
