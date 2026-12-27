import { SubmittalDuplicateCheckModel } from '../../api/models/submittal-duplicate-check-model';
import { SubmittalDuplicateModel } from '../../api/models/submittal-duplicate-model';
import { SubmittalModel } from '../../api/models/submittal-model';
import { SubmittalStatusConstants } from '../../api/models/submittal-status-constants';
import { TicketSubmittalsModel } from '../../api/models/ticket-submittals-model';

/** A minimal submittal for specs. */
export function makeSubmittal(overrides: Partial<SubmittalModel> = {}): SubmittalModel {
  return {
    id: 's1',
    ticketId: 't1',
    clientContactId: 'cc1',
    contactName: 'Jo Ortiz',
    contactTitle: 'Nurse Manager',
    submittedAt: '2026-10-05T09:00:00Z',
    submittedByUserId: 'u1',
    submittedByName: 'Ann Recruiter',
    status: SubmittalStatusConstants.Sent,
    canViewRates: false,
    ...overrides,
  };
}

export function makeTicketSubmittals(overrides: Partial<TicketSubmittalsModel> = {}): TicketSubmittalsModel {
  return { ticketId: 't1', canViewRates: false, items: [], ...overrides };
}

/** An earlier submittal of the same candidate to the same client (Chunk 58c). */
export function makeDuplicate(overrides: Partial<SubmittalDuplicateModel> = {}): SubmittalDuplicateModel {
  return {
    submittalId: 'd1',
    submittedAt: '2026-09-12T14:00:00Z',
    submittedByUserId: 'u2',
    submittedByName: 'Devon Pike',
    clientName: 'Mercy Health',
    facilityName: 'Mercy General',
    jobTitle: 'Ortiz ICU',
    status: SubmittalStatusConstants.Sent,
    isThisTicket: false,
    matchedByEmail: false,
    message: 'Already submitted to Mercy Health by Devon Pike on 12 Sep (Ortiz ICU job)',
    ...overrides,
  };
}

/** The answer to "was this candidate already sent to the client?"; no matches unless `items` is given. */
export function makeDuplicateCheck(overrides: Partial<SubmittalDuplicateCheckModel> = {}): SubmittalDuplicateCheckModel {
  return { ticketId: 't1', ownershipDays: 90, blockDuplicates: false, isBlocked: false, items: [], ...overrides };
}
