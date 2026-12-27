import { AssignmentMarkerKindConstants } from '../../../api/models/assignment-marker-kind-constants';
import { AssignmentStatusConstants } from '../../../api/models/assignment-status-constants';
import { AssignmentTimelineBarModel } from '../../../api/models/assignment-timeline-bar-model';
import { AssignmentTimelineMarkerModel } from '../../../api/models/assignment-timeline-marker-model';
import { AssignmentTimelineModel } from '../../../api/models/assignment-timeline-model';
import { AssignmentTimelineRowModel } from '../../../api/models/assignment-timeline-row-model';

/** Specs: today is Monday 5 Oct 2026; the window runs 5 Sep 2026 to 5 Jun 2027. */
export const TODAY = '2026-10-05';

export function makeMarker(over: Partial<AssignmentTimelineMarkerModel> = {}): AssignmentTimelineMarkerModel {
  return { kind: AssignmentMarkerKindConstants.CredentialExpiry, date: '2026-11-20', label: 'BLS', daysBeforeEnd: 45, isExpired: false, credentialId: 'cred1', ...over };
}

export function makeBar(over: Partial<AssignmentTimelineBarModel> = {}): AssignmentTimelineBarModel {
  return {
    assignmentId: 'a1',
    ticketId: 't1',
    jobId: 'j1',
    jobTitle: 'ICU RN nights',
    facility: 'Cedar Grove',
    shift: 'Nights',
    startDate: '2026-09-21',
    endDate: '2027-01-04',
    status: AssignmentStatusConstants.Active,
    extensionCount: 0,
    canExtend: true,
    markers: [],
    ...over,
  };
}

export function makeRow(over: Partial<AssignmentTimelineRowModel> = {}): AssignmentTimelineRowModel {
  return { candidateId: 'c1', name: 'Ada Nurse', bars: [makeBar()], ...over };
}

export function makeTimeline(over: Partial<AssignmentTimelineModel> = {}): AssignmentTimelineModel {
  return {
    today: TODAY,
    from: '2026-09-05',
    to: '2027-06-05',
    rows: [makeRow()],
    facilities: ['Cedar Grove'],
    recruiters: [],
    truncated: false,
    markerHorizonEnd: '2027-04-04',
    markersMayBeIncomplete: false,
    ...over,
  };
}

/** Ada (extended, with a BLS diamond), Bea (Scheduled, job start), Cy (ended early, with a plan) and Dee (same start day as Bea, another facility). */
export function makeStory(): AssignmentTimelineModel {
  return makeTimeline({
    facilities: ['Cedar Grove', 'Mercy General'],
    recruiters: [
      { userId: 'u1', name: 'Maya Recruiter' },
      { userId: 'u2', name: 'Omar Recruiter' },
    ],
    rows: [
      makeRow({
        candidateId: 'ada',
        name: 'Ada Nurse',
        bars: [
          makeBar({
            assignmentId: 'ada1',
            ticketId: 'tAda',
            startDate: '2026-09-21',
            endDate: '2027-01-04',
            originalEndDate: '2026-12-21',
            extensionCount: 1,
            recruiterUserId: 'u1',
            recruiterName: 'Maya Recruiter',
            markers: [makeMarker()],
          }),
        ],
      }),
      makeRow({
        candidateId: 'bea',
        name: 'Bea Cole',
        bars: [
          makeBar({
            assignmentId: 'bea1',
            ticketId: 'tBea',
            startDate: '2026-10-26',
            endDate: '2027-01-24',
            status: AssignmentStatusConstants.Scheduled,
            facility: 'Mercy General',
            recruiterUserId: 'u2',
            recruiterName: 'Omar Recruiter',
            markers: [makeMarker({ kind: AssignmentMarkerKindConstants.JobStart, date: '2026-10-26', label: 'Job start', daysBeforeEnd: null }), makeMarker({ label: 'ACLS', date: '2026-12-01', daysBeforeEnd: 54 })],
          }),
        ],
      }),
      makeRow({
        candidateId: 'cy',
        name: 'Cy Dunn',
        bars: [
          makeBar({
            assignmentId: 'cy1',
            ticketId: 'tCy',
            startDate: '2026-08-24',
            endDate: '2026-10-02',
            plannedEndDate: '2026-11-22',
            status: AssignmentStatusConstants.EndedEarly,
            canExtend: false,
            recruiterUserId: 'u1',
            recruiterName: 'Maya Recruiter',
          }),
        ],
      }),
      makeRow({
        candidateId: 'dee',
        name: 'Dee Ellis',
        bars: [makeBar({ assignmentId: 'dee1', ticketId: 'tDee', startDate: '2026-10-26', endDate: '2027-01-24', status: AssignmentStatusConstants.Scheduled, facility: 'Cedar Grove' })],
      }),
    ],
  });
}
