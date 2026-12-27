import { LicenceReachBucketConstants as B } from '../../../api/models/licence-reach-bucket-constants';
import { LicenceReachCandidateModel } from '../../../api/models/licence-reach-candidate-model';
import { LicenceReachModel } from '../../../api/models/licence-reach-model';

const person = (id: string, name: string, bucket: B, reason: string, alreadyOnJob = false): LicenceReachCandidateModel => ({ candidateId: id, name, bucket, reason, alreadyOnJob });

/** A reach for an OR Med/Surg job: 2 licensed now, 1 privilege, 1 expired, 3 needing a new licence (7 people). */
export function reachFixture(over: Partial<LicenceReachModel> = {}): LicenceReachModel {
  return {
    jobId: 'j1',
    jobState: 'OR',
    specialty: 'Med/Surg',
    asOf: '2026-10-29',
    total: 7,
    message: null,
    compacts: [],
    buckets: [
      { bucket: B.LicensedNow, count: 2, truncated: false, candidates: [person('c1', 'Ada Lovelace', B.LicensedNow, 'Oregon licence, valid until 3 Oct 2027', true), person('c2', 'Grace Hopper', B.LicensedNow, 'Oregon licence, valid until 1 Jan 2028')] },
      { bucket: B.CompactPrivilege, count: 1, truncated: false, candidates: [person('c3', 'Alan Turing', B.CompactPrivilege, 'PT Compact privilege for OR, valid until 3 Oct 2027')] },
      { bucket: B.ExpiredRenewable, count: 1, truncated: false, candidates: [person('c4', 'Edsger Dijkstra', B.ExpiredRenewable, 'Oregon licence expired 30 days ago')] },
      { bucket: B.NeedsNewLicence, count: 3, truncated: false, candidates: [person('c5', 'Barbara Liskov', B.NeedsNewLicence, 'No licence for OR on file'), person('c6', 'Donald Knuth', B.NeedsNewLicence, 'No licence for OR on file'), person('c7', 'Margaret Hamilton', B.NeedsNewLicence, 'No licence for OR on file')] },
    ],
    ...over,
  };
}
