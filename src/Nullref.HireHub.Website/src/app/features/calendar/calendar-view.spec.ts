import { CalendarEventKindConstants } from '../../api/models/calendar-event-kind-constants';
import { makeAllDay, makeEvent } from './calendar-fixtures';
import {
  DEFAULT_PREFS,
  KIND_ORDER,
  PREFS_KEY,
  addDays,
  chunkWeeks,
  compareEvents,
  countsByKind,
  dayHeading,
  dayKey,
  daysFor,
  eventDayKey,
  eventLabel,
  eventLink,
  groupByDay,
  isPastDay,
  kindMeta,
  monthGridDays,
  moveAnchor,
  moveFocusedDay,
  parseDayKey,
  periodLabel,
  rangeFor,
  readCalendarParams,
  readPrefs,
  startOfWeek,
  summaryText,
  timeText,
  weekDays,
  writePrefs,
} from './calendar-view';

describe('calendar-view', () => {
  describe('days and grids', () => {
    it('keys a local day and parses it back to local midnight', () => {
      expect(dayKey(new Date(2026, 9, 4, 23, 59))).toBe('2026-10-04');
      expect(parseDayKey('2026-10-04').getHours()).toBe(0);
      expect(dayKey(parseDayKey('2026-02-28'))).toBe('2026-02-28');
    });

    it('starts weeks on Monday', () => {
      expect(dayKey(startOfWeek(new Date(2026, 9, 14)))).toBe('2026-10-12');
      expect(dayKey(startOfWeek(new Date(2026, 9, 11)))).toBe('2026-10-05');
      expect(dayKey(startOfWeek(new Date(2026, 9, 12)))).toBe('2026-10-12');
    });

    it('builds a month grid of whole weeks that covers the month', () => {
      const october = monthGridDays(new Date(2026, 9, 14));
      expect(dayKey(october[0])).toBe('2026-09-28');
      expect(dayKey(october[october.length - 1])).toBe('2026-11-01');
      expect(october.length).toBe(35);
      expect(monthGridDays(new Date(2027, 1, 10)).length).toBe(28);                  // February 2027 starts on a Monday and has 28 days
      expect(monthGridDays(new Date(2026, 1, 10)).length).toBe(35);                  // February 2026 starts on a Sunday
    });

    it('never needs more than 42 days, so a month fits the server limit of 62', () => {
      for (let m = 0; m < 24; m++) {
        const days = monthGridDays(new Date(2026, m, 15));
        expect(days.length % 7).toBe(0);
        expect(days.length).toBeLessThanOrEqual(42);
        expect(days.length).toBeLessThanOrEqual(62);
      }
    });

    it('builds a week and the range to ask the server for', () => {
      expect(weekDays(new Date(2026, 9, 14)).map(dayKey)).toEqual(['2026-10-12', '2026-10-13', '2026-10-14', '2026-10-15', '2026-10-16', '2026-10-17', '2026-10-18']);
      expect(rangeFor('week', new Date(2026, 9, 14))).toEqual({ from: '2026-10-12', to: '2026-10-18' });
      expect(rangeFor('month', new Date(2026, 9, 14))).toEqual({ from: '2026-09-28', to: '2026-11-01' });
      expect(daysFor('week', new Date(2026, 9, 14)).length).toBe(7);
    });

    it('moves a month to the 1st (a 31st never skips a short month) and a week by seven days', () => {
      expect(dayKey(moveAnchor('month', new Date(2026, 0, 31), 1))).toBe('2026-02-01');
      expect(dayKey(moveAnchor('month', new Date(2026, 0, 15), -1))).toBe('2025-12-01');
      expect(dayKey(moveAnchor('week', new Date(2026, 9, 14), 1))).toBe('2026-10-21');
      expect(dayKey(moveAnchor('week', new Date(2026, 9, 14), -2))).toBe('2026-09-30');
    });

    it('splits days into weeks of seven', () => {
      expect(chunkWeeks(monthGridDays(new Date(2026, 9, 14))).map((w) => w.length)).toEqual([7, 7, 7, 7, 7]);
    });

    it('words the period and the day', () => {
      expect(periodLabel('month', new Date(2026, 9, 14))).toBe('October 2026');
      expect(periodLabel('week', new Date(2026, 9, 14))).toBe('12 to 18 October 2026');
      expect(periodLabel('week', new Date(2026, 9, 29))).toBe('26 October to 1 November 2026');
      expect(periodLabel('week', new Date(2026, 11, 30))).toBe('28 December 2026 to 3 January 2027');
      expect(dayHeading(new Date(2026, 9, 14))).toBe('Wednesday 14 October 2026');
    });

    it('knows a past day from today and later', () => {
      expect(isPastDay('2026-10-13', '2026-10-14')).toBe(true);
      expect(isPastDay('2026-10-14', '2026-10-14')).toBe(false);
      expect(isPastDay('2026-10-15', '2026-10-14')).toBe(false);
    });

    it('adds days across a month end', () => {
      expect(dayKey(addDays(new Date(2026, 9, 31), 1))).toBe('2026-11-01');
    });
  });

  describe('events', () => {
    it('puts a timed event on the viewer\'s local day and an all-day event on its own date', () => {
      expect(eventDayKey(makeEvent({ start: new Date(2026, 9, 14, 23, 30).toISOString() }))).toBe('2026-10-14');
      expect(eventDayKey(makeEvent({ start: new Date(2026, 9, 14, 0, 5).toISOString() }))).toBe('2026-10-14');
      expect(eventDayKey(makeAllDay(CalendarEventKindConstants.AssignmentStart, '2026-10-14', 'Starts'))).toBe('2026-10-14');
    });

    it('orders a day: all-day first, then by time, then kind', () => {
      const lateInterview = makeEvent({ title: 'b', start: new Date(2026, 9, 14, 15, 0).toISOString() });
      const earlyInterview = makeEvent({ title: 'a', start: new Date(2026, 9, 14, 9, 0).toISOString() });
      const allDay = makeAllDay(CalendarEventKindConstants.CredentialExpiry, '2026-10-14', 'BLS expires');
      const sameTimeSubmittal = makeEvent({ kind: CalendarEventKindConstants.Submittal, title: 'c', start: earlyInterview.start, end: null });

      const sorted = [lateInterview, sameTimeSubmittal, allDay, earlyInterview].sort(compareEvents);

      expect(sorted).toEqual([allDay, earlyInterview, sameTimeSubmittal, lateInterview]);
    });

    it('groups events by day and leaves out the hidden kinds', () => {
      const a = makeEvent({ title: 'a' });
      const b = makeEvent({ kind: CalendarEventKindConstants.Submittal, title: 'b', start: new Date(2026, 9, 15, 9, 0).toISOString(), end: null });

      const all = groupByDay([a, b]);
      const withoutSubmittals = groupByDay([a, b], new Set([CalendarEventKindConstants.Submittal]));

      expect([...all.keys()]).toEqual(['2026-10-14', '2026-10-15']);
      expect([...withoutSubmittals.keys()]).toEqual(['2026-10-14']);
    });

    it('says the time of a timed event and nothing for an all-day one', () => {
      expect(timeText(makeAllDay(CalendarEventKindConstants.AssignmentEnd, '2026-10-14', 'Ends'))).toBe('');
      expect(timeText(makeEvent({ end: null }))).toMatch(/9:00/);
      expect(timeText(makeEvent())).toMatch(/9:00.*to.*10:00/);
    });

    it('reads out the kind in words first', () => {
      expect(eventLabel(makeAllDay(CalendarEventKindConstants.CredentialExpiry, '2026-10-14', 'BLS expires: Ada'))).toBe('Credential expiry: BLS expires: Ada, all day');
      expect(eventLabel(makeEvent())).toMatch(/^Interview: Interview: Ada Lovelace, ICU RN, 9:00/);
    });

    it('links to the application, else the candidate, else nowhere', () => {
      expect(eventLink(makeEvent())?.route).toEqual(['/tickets', 't1']);
      expect(eventLink(makeEvent({ ticketId: null }))?.route).toEqual(['/candidates', 'c1']);
      expect(eventLink(makeEvent({ ticketId: null, candidateId: null }))).toBeNull();
    });

    it('gives every kind a different icon and a name, so colour is never the only cue', () => {
      const icons = KIND_ORDER.map((k) => kindMeta(k).icon);
      expect(new Set(icons).size).toBe(KIND_ORDER.length);
      for (const kind of KIND_ORDER) {
        expect(kindMeta(kind).label.length).toBeGreaterThan(3);
        expect(kindMeta(kind).plural.length).toBeGreaterThan(3);
      }
      expect(KIND_ORDER.length).toBe(Object.values(CalendarEventKindConstants).length);
    });

    it('counts and summarises the shown kinds', () => {
      const events = [makeEvent(), makeEvent(), makeAllDay(CalendarEventKindConstants.AssignmentStart, '2026-10-20', 'Starts')];
      expect(countsByKind(events).get(CalendarEventKindConstants.Interview)).toBe(2);
      expect(summaryText(events, new Set(), 'October 2026', false)).toBe('3 events in October 2026 (all tickets): 2 interviews, 1 assignment start.');
      expect(summaryText(events, new Set([CalendarEventKindConstants.Interview]), 'October 2026', true)).toBe('1 event in October 2026 (your own tickets): 1 assignment start.');
      expect(summaryText([], new Set(), 'October 2026', false)).toBe('No events in October 2026 (all tickets).');
    });
  });

  describe('keyboard', () => {
    it('moves a day with the arrows, a week up and down, and to the ends of the week', () => {
      expect(moveFocusedDay('2026-10-14', 'ArrowRight')).toBe('2026-10-15');
      expect(moveFocusedDay('2026-10-14', 'ArrowLeft')).toBe('2026-10-13');
      expect(moveFocusedDay('2026-10-14', 'ArrowDown')).toBe('2026-10-21');
      expect(moveFocusedDay('2026-10-14', 'ArrowUp')).toBe('2026-10-07');
      expect(moveFocusedDay('2026-10-14', 'Home')).toBe('2026-10-12');
      expect(moveFocusedDay('2026-10-14', 'End')).toBe('2026-10-18');
      expect(moveFocusedDay('2026-10-31', 'ArrowRight')).toBe('2026-11-01');
    });

    it('ignores any other key', () => {
      expect(moveFocusedDay('2026-10-14', 'Enter')).toBeNull();
      expect(moveFocusedDay('2026-10-14', 'a')).toBeNull();
    });
  });

  describe('remembered choices and the address', () => {
    it('reads defaults when nothing, garbage or a throwing store is there', () => {
      expect(readPrefs(null)).toEqual(DEFAULT_PREFS);
      expect(readPrefs({ getItem: () => null })).toEqual(DEFAULT_PREFS);
      expect(readPrefs({ getItem: () => 'not json' })).toEqual(DEFAULT_PREFS);
      expect(readPrefs({ getItem: () => { throw new Error('blocked'); } })).toEqual(DEFAULT_PREFS);
    });

    it('round-trips span, layout and the hidden kinds, and drops unknown kinds', () => {
      let saved = '';
      writePrefs({ setItem: (_k, v) => (saved = v) }, { span: 'week', layout: 'list', hidden: [CalendarEventKindConstants.Submittal] });
      expect(readPrefs({ getItem: () => saved })).toEqual({ span: 'week', layout: 'list', hidden: [CalendarEventKindConstants.Submittal] });
      expect(readPrefs({ getItem: () => JSON.stringify({ span: 'year', layout: 'cards', hidden: ['Nonsense', 'Interview'] }) })).toEqual({ span: 'month', layout: 'grid', hidden: ['Interview'] });
      expect(PREFS_KEY).toContain('calendar');
    });

    it('does not throw when the store refuses a write', () => {
      expect(() => writePrefs({ setItem: () => { throw new Error('full'); } }, DEFAULT_PREFS)).not.toThrow();
      expect(() => writePrefs(null, DEFAULT_PREFS)).not.toThrow();
    });

    it('reads mine, span and date from the address and ignores bad values', () => {
      const read = (params: Record<string, string>) => readCalendarParams((n) => params[n] ?? null, 'month');
      expect(read({ mine: '1', span: 'week', date: '2026-10-14' })).toEqual({ mine: true, span: 'week', anchor: parseDayKey('2026-10-14') });
      expect(read({})).toEqual({ mine: false, span: 'month', anchor: null });
      expect(read({ span: 'decade', date: '2026-02-30', mine: 'no' })).toEqual({ mine: false, span: 'month', anchor: null });
      expect(readCalendarParams(() => null, 'week').span).toBe('week');
    });
  });
});
