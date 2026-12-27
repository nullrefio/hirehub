import { EndingSoonAssignmentModel } from '../../../api/models/ending-soon-assignment-model';
import { EndingSoonModel } from '../../../api/models/ending-soon-model';
import { RedeployMatchModel } from '../../../api/models/redeploy-match-model';
import { RedeployOutcomeConstants } from '../../../api/models/redeploy-outcome-constants';
import { RedeployOutcomeModel } from '../../../api/models/redeploy-outcome-model';

/** Specs: today is Monday 5 Oct 2026. */
export const TODAY = '2026-10-05';

export function makeMatch(over: Partial<RedeployMatchModel> = {}): RedeployMatchModel {
  return {
    jobId: 'j1',
    title: 'ICU RN days',
    facility: 'Oak Valley',
    location: 'Austin, TX',
    specialty: 'ICU',
    shift: 'Days',
    startDate: '2026-11-01',
    durationWeeks: 13,
    startsDaysAfterEnd: 3,
    reasons: ['ICU', 'TX licence', 'Starts 3 days after the end date'],
    inPipeline: false,
    ticketId: null,
    ...over,
  };
}

export function makeOutcome(over: Partial<RedeployOutcomeModel> = {}): RedeployOutcomeModel {
  return {
    id: 'o1',
    assignmentId: 'a1',
    outcome: RedeployOutcomeConstants.NotInterested,
    note: 'Wants a break',
    recordedByUserId: 'u1',
    recordedByName: 'Rae Recruiter',
    recordedAt: '2026-10-02T09:30:00Z',
    ...over,
  };
}

export function makeItem(over: Partial<EndingSoonAssignmentModel> = {}): EndingSoonAssignmentModel {
  return {
    assignmentId: 'a1',
    ticketId: 't1',
    candidateId: 'c1',
    candidateName: 'Ada Nurse',
    jobId: 'jc',
    jobTitle: 'ICU RN nights',
    facility: 'Cedar Grove',
    shift: 'Nights',
    startDate: '2026-08-03',
    endDate: '2026-10-26',
    daysLeft: 21,
    extensionCount: 0,
    usedAvailability: true,
    matches: [makeMatch(), makeMatch({ jobId: 'j2', title: 'ICU RN nights', facility: 'Pine Ridge', startsDaysAfterEnd: 9, reasons: ['ICU', 'Nights', 'Starts 9 days after the end date'] })],
    lastOutcome: null,
    doNotReturnNotes: [],
    ...over,
  };
}

export function makeQueue(over: Partial<EndingSoonModel> = {}): EndingSoonModel {
  return {
    today: TODAY,
    days: 28,
    truncated: false,
    items: [
      makeItem(),
      makeItem({ assignmentId: 'a2', ticketId: 't2', candidateId: 'c2', candidateName: 'Bea Cole', jobTitle: 'ER RN', facility: 'Oak Valley', daysLeft: 5, endDate: '2026-10-10', matches: [] }),
    ],
    ...over,
  };
}
