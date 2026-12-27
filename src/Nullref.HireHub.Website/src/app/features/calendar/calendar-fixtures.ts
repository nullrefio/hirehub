import { CalendarEventKindConstants } from '../../api/models/calendar-event-kind-constants';
import { CalendarEventModel } from '../../api/models/calendar-event-model';
import { CalendarModel } from '../../api/models/calendar-model';
import { UnscheduledInterviewModel } from '../../api/models/unscheduled-interview-model';
import { UnscheduledInterviewsModel } from '../../api/models/unscheduled-interviews-model';

/** One calendar event for the Calendar specs. A timed event is given in local time (year, month 1-12, day, hour); an all-day one is the date at 00:00 UTC, as the server sends it. */
export function makeEvent(over: Partial<CalendarEventModel> = {}): CalendarEventModel {
  return {
    kind: CalendarEventKindConstants.Interview,
    start: new Date(2026, 9, 14, 9, 0).toISOString(),
    end: new Date(2026, 9, 14, 10, 0).toISOString(),
    isAllDay: false,
    title: 'Interview: Ada Lovelace, ICU RN',
    ticketId: 't1',
    candidateId: 'c1',
    ...over,
  };
}

export function makeAllDay(kind: CalendarEventKindConstants, day: string, title: string, over: Partial<CalendarEventModel> = {}): CalendarEventModel {
  return { kind, start: `${day}T00:00:00Z`, end: null, isAllDay: true, title, ticketId: 't2', candidateId: 'c2', assignmentId: kind === CalendarEventKindConstants.CredentialExpiry ? null : 'a1', ...over };
}

export function makeCalendar(events: CalendarEventModel[] = [], over: Partial<CalendarModel> = {}): CalendarModel {
  return {
    from: '2026-09-28',
    to: '2026-11-01',
    mine: false,
    truncated: false,
    kinds: [
      CalendarEventKindConstants.Interview,
      CalendarEventKindConstants.SlotOffer,
      CalendarEventKindConstants.AssignmentStart,
      CalendarEventKindConstants.AssignmentEnd,
      CalendarEventKindConstants.CredentialExpiry,
      CalendarEventKindConstants.Submittal,
    ],
    events,
    ...over,
  };
}

export function makeUnscheduled(over: Partial<UnscheduledInterviewModel> = {}): UnscheduledInterviewModel {
  return {
    ticketId: 'u1',
    candidateId: 'c9',
    candidateName: 'Grace Hopper',
    jobTitle: 'ER Nurse',
    stageName: 'Interview',
    since: '2026-10-08T09:00:00Z',
    dueAt: '2026-10-11T09:00:00Z',
    detail: 'Nothing booked; in Interview for 5d',
    ...over,
  };
}

export function makeUnscheduledList(items: UnscheduledInterviewModel[] = [makeUnscheduled()], total = items.length): UnscheduledInterviewsModel {
  return { generatedAt: '2026-10-14T10:00:00Z', mine: false, total, items };
}
