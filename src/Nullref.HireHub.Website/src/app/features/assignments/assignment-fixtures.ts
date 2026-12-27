import { AssignmentModel } from '../../api/models/assignment-model';
import { AssignmentStatusConstants } from '../../api/models/assignment-status-constants';

/** A minimal assignment for specs. */
export function makeAssignment(overrides: Partial<AssignmentModel> = {}): AssignmentModel {
  return {
    id: 'a1',
    ticketId: 't1',
    candidateId: 'c1',
    candidateName: 'Ada Nurse',
    jobId: 'j1',
    jobTitle: 'ICU RN nights',
    status: AssignmentStatusConstants.Active,
    startDate: '2026-09-19',
    endDate: '2026-12-19',
    durationDays: 91,
    extensionCount: 0,
    extensions: [],
    canViewRates: false,
    createdAt: '2026-09-19T00:00:00Z',
    updatedAt: '2026-09-19T00:00:00Z',
    ...overrides,
  };
}
