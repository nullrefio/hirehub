import { AssignmentCancelledByConstants } from '../../../api/models/assignment-cancelled-by-constants';
import { ClearToStartItemModel } from '../../../api/models/clear-to-start-item-model';
import { ClearToStartModel } from '../../../api/models/clear-to-start-model';
import { CredentialReadinessReasonConstants } from '../../../api/models/credential-readiness-reason-constants';
import { ClinicianLtvReportModel } from '../../../api/models/clinician-ltv-report-model';
import { PlacementEndingBandConstants } from '../../../api/models/placement-ending-band-constants';
import { PlacementFlowsModel } from '../../../api/models/placement-flows-model';
import { PlacementMapReportModel } from '../../../api/models/placement-map-report-model';
import { RetentionCohortReportModel } from '../../../api/models/retention-cohort-report-model';
import { EvaluationReportModel } from '../../../api/models/evaluation-report-model';
import { FallOffMonthModel } from '../../../api/models/fall-off-month-model';
import { FallOffReportModel } from '../../../api/models/fall-off-report-model';
import { BookedGpReportModel } from '../../../api/models/booked-gp-report-model';
import { BookedGpWeekModel } from '../../../api/models/booked-gp-week-model';
import { GpConcentrationReportModel } from '../../../api/models/gp-concentration-report-model';
import { HeadsOnBillingReportModel } from '../../../api/models/heads-on-billing-report-model';
import { HeadsOnBillingWeekModel } from '../../../api/models/heads-on-billing-week-model';
import { ReportTypeConstants } from '../../../api/models/report-type-constants';
import { FileCompletenessAssignmentTypeConstants } from '../../../api/models/file-completeness-assignment-type-constants';
import { FileCompletenessReportModel } from '../../../api/models/file-completeness-report-model';
import { FileCompletenessStratumModel } from '../../../api/models/file-completeness-stratum-model';
import { FileComponentConstants } from '../../../api/models/file-component-constants';
import { FileGapConstants } from '../../../api/models/file-gap-constants';
import { addDays } from '../flow/date-range';

/** Test data for the Owner tab specs (Chunk 64a): a 3-week booked GP report and a 6-week heads report. */
export const bgpWeek = (i: number, over: Partial<BookedGpWeekModel> = {}): BookedGpWeekModel => {
  const weekStart = addDays('2026-10-26', i * 7);
  return { weekStart, weekEnd: addDays(weekStart, 6), contracted: 10000 - i * 1000, upside: i === 1 ? 2000 : 0, expected: 10000 - i * 1000 + (i === 1 ? 760 : 0), contractedCount: 8 - i, endingCount: i === 1 ? 2 : 0, ...over };
};

export const bookedGpReport = (over: Partial<BookedGpReportModel> = {}): BookedGpReportModel => ({
  reportType: ReportTypeConstants.Snapshot, today: '2026-10-29', weekCount: 3, minimumSampleSize: 5, assignmentCount: 8, assignmentsWithoutRates: 0, endingCount: 2, endedCount: 13, extendedCount: 5, extensionRate: 0.38,
  isSuppressed: false, ratesHidden: false, totalContracted: 27000, totalUpside: 2000, totalExpected: 27760, weeks: [bgpWeek(0), bgpWeek(1), bgpWeek(2)], ...over,
});

export const headsWeek = (i: number, over: Partial<HeadsOnBillingWeekModel> = {}): HeadsOnBillingWeekModel => {
  const weekStart = addDays('2026-10-12', i * 7);
  return { weekStart, weekEnd: addDays(weekStart, 6), heads: 10 + i, isCurrent: i === 2, isFuture: i > 2, ...over };
};

export const headsReport = (over: Partial<HeadsOnBillingReportModel> = {}): HeadsOnBillingReportModel => ({
  reportType: ReportTypeConstants.Snapshot, from: '2026-10-12', to: '2026-11-22', today: '2026-10-29', minimumSampleSize: 5, candidateCount: 16, isSuppressed: false, weeks: [0, 1, 2, 3, 4, 5].map((i) => headsWeek(i)), ...over,
});

/** Chunk 65b: a GP concentration report with two real clients (one with facilities), a folded "Other clients" block and an unassigned one. */
export const gpConcentrationReport = (over: Partial<GpConcentrationReportModel> = {}): GpConcentrationReportModel => ({
  reportType: ReportTypeConstants.Activity, from: '2026-08-01', to: '2026-10-29', minimumSampleSize: 5, assignmentCount: 40, assignmentsWithoutRates: 2, isSuppressed: false,
  totalGp: 100000, topClientShare: 0.41, topClientName: 'Cedar Grove Health', topThreeShare: 0.9,
  clients: [
    {
      key: 'c1', clientId: 'c1', name: 'Cedar Grove Health', isUnassigned: false, isOther: false, assignmentCount: 18, gp: 41000, share: 0.41,
      facilities: [
        { key: 'f1', facilityId: 'f1', name: 'North Campus', isOther: false, assignmentCount: 10, gp: 26000, shareOfClient: 0.634 },
        { key: 'f2', facilityId: 'f2', name: 'Rehab Wing', isOther: false, assignmentCount: 6, gp: 12000, shareOfClient: 0.293 },
        { key: 'other-facilities', facilityId: null, name: 'Other facilities', isOther: true, assignmentCount: 2, gp: 3000, shareOfClient: 0.073 },
      ],
    },
    {
      key: 'c2', clientId: 'c2', name: 'Birch Hospital', isUnassigned: false, isOther: false, assignmentCount: 12, gp: 30000, share: 0.3,
      facilities: [{ key: 'f3', facilityId: 'f3', name: 'Main Building', isOther: false, assignmentCount: 12, gp: 30000, shareOfClient: 1 }],
    },
    { key: 'none', clientId: null, name: 'No client', isUnassigned: true, isOther: false, assignmentCount: 6, gp: 19000, share: 0.19, facilities: [] },
    { key: 'other-clients', clientId: null, name: 'Other clients', isUnassigned: false, isOther: true, assignmentCount: 4, gp: 10000, share: 0.1, facilities: [] },
  ],
  ...over,
});

/**
 * Chunk 67a: a fall-off report for the last 12 months (Nov 2025 to Oct 2026): 140 placements due to start, 12 fell off (8.6%), 7 before the start and 5 during, with two withheld months (the first, Nov 2025, and the fifth),
 * four party x reason rows (one Unknown) and three groups (one withheld).
 */
export const fallOffReport = (over: Partial<FallOffReportModel> = {}): FallOffReportModel => ({
  from: '2025-11-01', to: '2026-10-31', groupBy: 'recruiter', minimumSampleSize: 5, isSuppressed: false, dueToStart: 140, fallOffs: 12, beforeStart: 7, afterStart: 5, rate: 0.086,
  summary: '12 of 140 placements due to start fell off (8.6%): 7 before the start, 5 during. Facilities called off the most (6).',
  months: Array.from({ length: 12 }, (_, i): FallOffMonthModel => {
    const monthStart = `${i < 2 ? 2025 : 2026}-${String(((i + 10) % 12) + 1).padStart(2, '0')}-01`;
    return i === 0 || i === 4 ? { monthStart, dueToStart: 3, fallOffs: null, rate: null, isSuppressed: true } : { monthStart, dueToStart: 12, fallOffs: i % 3, rate: (i % 3) / 12, isSuppressed: false };
  }),
  byParty: [
    { cancelledBy: AssignmentCancelledByConstants.Clinician, label: 'Clinician', reasonId: 'r2', reasonName: 'Found another job', beforeStart: 2, afterStart: 0 },
    { cancelledBy: AssignmentCancelledByConstants.Facility, label: 'Facility', reasonId: 'r1', reasonName: 'Census low', beforeStart: 2, afterStart: 3 },
    { cancelledBy: AssignmentCancelledByConstants.Agency, label: 'Agency', reasonId: 'r3', reasonName: 'Failed compliance', beforeStart: 1, afterStart: 0 },
    { cancelledBy: null, label: 'Unknown', reasonId: null, reasonName: 'Unknown', beforeStart: 2, afterStart: 2 },
  ],
  groups: [
    { key: 'u1', label: 'Maya Recruiter', dueToStart: 60, beforeStart: 4, afterStart: 2, rate: 0.1, isSuppressed: false },
    { key: 'u2', label: 'Omar Recruiter', dueToStart: 76, beforeStart: 3, afterStart: 3, rate: 0.079, isSuppressed: false },
    { key: null, label: 'Unassigned', dueToStart: 4, beforeStart: null, afterStart: null, rate: null, isSuppressed: true },
  ],
  ...over,
});

/** Chunk 67b-1: an evaluation report with three rated facilities (strong, mixed, low), one withheld, and two recruiters (one withheld). */
export const evaluationReport = (over: Partial<EvaluationReportModel> = {}): EvaluationReportModel => ({
  from: '2025-11-01', to: '2026-10-31', minimumSampleSize: 5,
  summary: 'Clinicians rated 4 facilities; Cedar Grove is highest (4.6 of 5 from 12 ratings). 3 placements ended up Do Not Return (6.0% of 50).',
  facilities: [
    { facilityId: 'f1', facilityName: 'Cedar Grove', clientName: 'Cedar Grove Health', ratedCount: 12, averageRating: 4.6, wouldRehireRate: 0.92, doNotReturnCount: 0, isSuppressed: false },
    { facilityId: 'f2', facilityName: "St. Mary's", clientName: 'Mercy Health', ratedCount: 8, averageRating: 3.4, wouldRehireRate: 0.5, doNotReturnCount: 1, isSuppressed: false },
    { facilityId: 'f3', facilityName: 'Pine Ridge', clientName: 'Mercy Health', ratedCount: 6, averageRating: 2.5, wouldRehireRate: 0.33, doNotReturnCount: 2, isSuppressed: false },
    { facilityId: 'f4', facilityName: 'Oak Valley', clientName: null, ratedCount: 2, averageRating: null, wouldRehireRate: null, doNotReturnCount: null, isSuppressed: true },
  ],
  recruiters: [
    { recruiterUserId: 'u1', name: 'Maya Recruiter', placements: 30, doNotReturns: 2, rate: 0.067, isSuppressed: false },
    { recruiterUserId: 'u2', name: 'Omar Recruiter', placements: 20, doNotReturns: 1, rate: 0.05, isSuppressed: false },
    { recruiterUserId: null, name: 'Unassigned', placements: 3, doNotReturns: null, rate: null, isSuppressed: true },
  ],
  ...over,
});

/** Chunk 67c: three cohorts (a full one with a partial last cell, a smaller one, a withheld one), a redeploy rate and groups (one withheld). */
export const retentionReport = (over: Partial<RetentionCohortReportModel> = {}): RetentionCohortReportModel => ({
  today: '2026-10-29', months: 12, windowDays: 30, minimumSampleSize: 5, from: '2025-11-01', to: '2026-10-31',
  summary: 'Of 38 clinicians who first started in the last 12 months, 74% were still on an assignment 3 months later.',
  cohorts: [
    { cohortMonth: '2026-07-01', size: 23, isSuppressed: false, cells: [{ offset: 0, retained: 23, rate: 1, isPartial: false }, { offset: 1, retained: 20, rate: 0.87, isPartial: false }, { offset: 2, retained: 17, rate: 0.739, isPartial: false }, { offset: 3, retained: 12, rate: 0.52, isPartial: true }] },
    { cohortMonth: '2026-08-01', size: 10, isSuppressed: false, cells: [{ offset: 0, retained: 10, rate: 1, isPartial: false }, { offset: 1, retained: 0, rate: 0, isPartial: false }, { offset: 2, retained: 6, rate: 0.6, isPartial: true }] },
    { cohortMonth: '2026-09-01', size: null, isSuppressed: true, cells: [] },
  ],
  redeploy: { ended: 29, redeployed: 12, rate: 0.414, isSuppressed: false },
  redeployByRecruiter: [
    { key: 'u1', label: 'Maya Recruiter', ended: 18, redeployed: 9, rate: 0.5, isSuppressed: false },
    { key: 'u2', label: 'Omar Recruiter', ended: 3, redeployed: null, rate: null, isSuppressed: true },
  ],
  redeployBySpecialty: [{ key: 's1', label: 'ICU', ended: 12, redeployed: 5, rate: 0.417, isSuppressed: false }],
  ...over,
});

/** Chunk 67c: the top clinicians; the second has an unrated assignment. */
export const clinicianLtvReport = (over: Partial<ClinicianLtvReportModel> = {}): ClinicianLtvReportModel => ({
  canViewRates: true,
  summary: 'Ana Rivera has the highest lifetime GP ($18,400 over 39 weeks); the top 2 clinicians bring in $30,000.',
  rows: [
    { candidateId: 'c1', name: 'Ana Rivera', assignments: 3, weeksWorked: 39, firstStart: '2025-12-01', lastEnd: '2026-09-04', grossProfit: 18400, hasUnratedAssignments: false },
    { candidateId: 'c2', name: 'Ben Okafor', assignments: 2, weeksWorked: 26, firstStart: '2026-01-05', lastEnd: '2026-07-03', grossProfit: 11600, hasUnratedAssignments: true },
  ],
  ...over,
});

/**
 * Chunk 68d: a placement map for 2026-10-29: 14 clinicians at 4 facilities (Portland OR square, Phoenix AZ triangle, Seattle WA circle with 5 assignments so its GP shows, Boise ID a hollow ring with 2 open orders and nobody
 * placed) plus one facility with no point ("Mobile Clinic Unit", 1 clinician). GP belongs to the two facilities with 5 or more assignments; the others are withheld.
 */
export const placementMapReport = (over: Partial<PlacementMapReportModel> = {}): PlacementMapReportModel => ({
  generatedAt: '2026-10-29T12:00:00Z', today: '2026-10-29', canViewRates: true, totalHeads: 14, totalOpenOpenings: 3, totalGrossProfitPerWeek: 21500, unmappedFacilityCount: 1,
  facilities: [
    { facilityId: 'f1', clientId: 'c1', name: 'Cedar Grove Riverside', clientName: 'Cedar Grove Health', state: 'OR', latitude: 45.52, longitude: -122.68, headsNow: 6, soonestEndDate: '2026-11-05', endingBand: PlacementEndingBandConstants.Within14Days, openOpenings: 1, grossProfitPerWeek: 11000, grossProfitSuppressed: false },
    { facilityId: 'f2', clientId: 'c2', name: 'Summit Desert Medical', clientName: 'Summit Travel', state: 'AZ', latitude: 33.45, longitude: -112.07, headsNow: 3, soonestEndDate: '2026-11-20', endingBand: PlacementEndingBandConstants.Within30Days, openOpenings: 0, grossProfitPerWeek: null, grossProfitSuppressed: true },
    { facilityId: 'f3', clientId: 'c2', name: 'Summit Sound Hospital', clientName: 'Summit Travel', state: 'WA', latitude: 47.61, longitude: -122.33, headsNow: 4, soonestEndDate: '2027-01-10', endingBand: PlacementEndingBandConstants.Later, openOpenings: 0, grossProfitPerWeek: 10500, grossProfitSuppressed: false },
    { facilityId: 'f4', clientId: 'c2', name: 'Summit Boise Clinic', clientName: 'Summit Travel', state: 'ID', latitude: 43.62, longitude: -116.2, headsNow: 0, soonestEndDate: null, endingBand: PlacementEndingBandConstants.NoneOnAssignment, openOpenings: 2, grossProfitPerWeek: null, grossProfitSuppressed: true },
    { facilityId: null, clientId: null, name: 'Mobile Clinic Unit', clientName: null, state: null, latitude: null, longitude: null, headsNow: 1, soonestEndDate: '2027-02-01', endingBand: PlacementEndingBandConstants.Later, openOpenings: 0, grossProfitPerWeek: null, grossProfitSuppressed: true },
  ],
  flows: null,
  ...over,
});

/** Chunk 68d: talent flows: two arcs of 5 or more (OR to WA, OR to AZ), 4 clinicians in the state they live in, 3 smaller flows withheld. */
export const placementFlows = (over: Partial<PlacementFlowsModel> = {}): PlacementFlowsModel => ({
  available: true, homeStateCoverage: 0.86, unavailableReason: null, sameStateCount: 4, withheldArcCount: 3,
  arcs: [{ fromState: 'OR', toState: 'WA', count: 6 }, { fromState: 'OR', toState: 'AZ', count: 5 }], ...over,
});

/** Chunk 64b: two starts that are not clear (a missing BLS, an unverified licence), with the money a ViewRates viewer sees. */
export function clearToStartItem(over: Partial<ClearToStartItemModel> = {}): ClearToStartItemModel {
  return {
    assignmentId: 'a1',
    ticketId: 't1',
    candidateId: 'p1',
    candidateName: 'Hannah Brandt',
    jobId: 'j1',
    jobTitle: 'Registered Nurse - Telemetry',
    facility: 'Cedar Grove Riverside',
    clientName: 'Cedar Grove',
    startDate: '2026-11-03',
    endDate: '2027-02-02',
    daysToStart: 5,
    required: 2,
    satisfied: 1,
    missing: [{ typeId: 'bls', name: 'BLS', reason: CredentialReadinessReasonConstants.Missing }],
    gpOverAssignment: 7200,
    ...over,
  };
}

export function clearToStartReport(over: Partial<ClearToStartModel> = {}): ClearToStartModel {
  return {
    today: '2026-10-29',
    days: 14,
    ratesHidden: false,
    truncated: false,
    totalGpAtRisk: 11400,
    items: [
      clearToStartItem(),
      clearToStartItem({
        assignmentId: 'a2',
        ticketId: 't2',
        candidateId: 'p2',
        candidateName: 'Omar Reyes',
        jobTitle: 'Registered Nurse - Step-down',
        facility: null,
        clientName: 'Cedar Grove',
        startDate: '2026-11-10',
        daysToStart: 12,
        missing: [
          { typeId: 'bls', name: 'BLS', reason: CredentialReadinessReasonConstants.Unverified },
          { typeId: 'lic', name: 'State licence', reason: CredentialReadinessReasonConstants.ExpiresBeforeEnd },
        ],
        satisfied: 0,
        gpOverAssignment: 4200,
      }),
    ],
    ...over,
  };
}

/** Chunk 70: a stratum (per diem or travel) with its figures; `rate` is a fraction. */
export const fileStratum = (type: FileCompletenessAssignmentTypeConstants, numerator: number | null, denominator: number, over: Partial<FileCompletenessStratumModel> = {}): FileCompletenessStratumModel => ({
  assignmentType: type,
  label: type === FileCompletenessAssignmentTypeConstants.Travel ? 'Travel' : 'Per diem',
  denominator,
  isSuppressed: false,
  numerator,
  rate: numerator === null || denominator === 0 ? null : numerator / denominator,
  ...over,
});

/** Chunk 70: September 2026, 12 months of trend (Oct 2025 to Sep 2026), Travel 41 of 47 and Per diem 18 of 21, two incomplete files, no measure IDs. */
export function fileCompletenessReport(over: Partial<FileCompletenessReportModel> = {}): FileCompletenessReportModel {
  const T = FileCompletenessAssignmentTypeConstants;
  const trend = Array.from({ length: 12 }, (_, i) => {
    const index = 2025 * 12 + 9 + i;
    const month = `${Math.floor(index / 12)}-${String((index % 12) + 1).padStart(2, '0')}-01`;
    return { month, isMonthComplete: true, strata: [fileStratum(T.PerDiem, 10 + (i % 3), 14), fileStratum(T.Travel, 30 + i, 40 + i)] };
  });
  trend[11] = { month: '2026-09-01', isMonthComplete: true, strata: [fileStratum(T.PerDiem, 18, 21), fileStratum(T.Travel, 41, 47)] };
  return {
    reportType: ReportTypeConstants.Activity,
    month: '2026-09-01',
    isMonthComplete: true,
    minimumSampleSize: 5,
    showMeasureIds: false,
    canViewFiles: true,
    excludesConfidential: false,
    competencyTypeNames: ['Skills checklist / competency'],
    backgroundCheckTypeNames: ['Background check'],
    strata: [fileStratum(T.PerDiem, 18, 21), fileStratum(T.Travel, 41, 47)],
    trend,
    unclassified: { count: 0, employmentTypes: [] },
    incompleteFiles: [
      {
        assignmentId: 'a1', ticketId: 't1', candidateId: 'c1', candidateName: 'Maria Santos', jobId: 'j1', jobTitle: 'ICU RN', facilityName: 'Cedar Grove', assignmentType: T.Travel, startDate: '2026-07-06', endDate: '2026-10-03',
        gaps: [{ component: FileComponentConstants.BackgroundCheck, gap: FileGapConstants.Missing, name: 'Background check' }],
      },
      {
        assignmentId: 'a2', ticketId: 't2', candidateId: 'c2', candidateName: 'Dev Patel', jobId: 'j2', jobTitle: 'ER RN', facilityName: null, assignmentType: T.PerDiem, startDate: '2026-09-02', endDate: '2026-09-30',
        gaps: [
          { component: FileComponentConstants.JobCredentials, gap: FileGapConstants.LapsedDuringMonth, name: 'BLS', expiresOn: '2026-09-14' },
          { component: FileComponentConstants.BackgroundCheck, gap: FileGapConstants.Missing, name: 'Background check' },
        ],
      },
    ],
    ...over,
  };
}
