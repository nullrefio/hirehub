import { ClientScorecardFigureConstants as F } from '../../../api/models/client-scorecard-figure-constants';
import { ClientScorecardFigureModel } from '../../../api/models/client-scorecard-figure-model';
import { ClientScorecardListModel } from '../../../api/models/client-scorecard-list-model';
import { ClientScorecardModel } from '../../../api/models/client-scorecard-model';
import { ClientScorecardReportModel } from '../../../api/models/client-scorecard-report-model';
import { ReportTypeConstants } from '../../../api/models/report-type-constants';

/** Test fixtures for the Chunk 65a scorecard specs (a plain module, not a spec, so three spec files share it). */

export const WEEK_ENDS = Array.from({ length: 13 }, (_, i) => {
  const d = new Date(Date.UTC(2026, 6, 12 + i * 7));
  return d.toISOString().slice(0, 10);
});

const META: Record<F, { name: string; money: boolean; higher: boolean }> = {
  [F.ResponseDays]: { name: 'Response time', money: false, higher: false },
  [F.SubmitToInterview]: { name: 'Submit to interview', money: false, higher: true },
  [F.SubmitToStart]: { name: 'Submit to start', money: false, higher: true },
  [F.FillRate]: { name: 'Fill rate', money: false, higher: true },
  [F.SpeedToSubmitDays]: { name: 'Speed to submit', money: false, higher: false },
  [F.ExtensionRate]: { name: 'Extension rate', money: false, higher: true },
  [F.GpPerHour]: { name: 'GP per hour', money: true, higher: true },
  [F.TotalGp]: { name: 'Total GP', money: true, higher: true },
  [F.SubmittalsPerStart]: { name: 'Submittals per start', money: false, higher: false },
  [F.GpPerStart]: { name: 'GP per start', money: true, higher: true },
};

export const FIGURE_ORDER: F[] = [
  F.ResponseDays,
  F.SubmitToInterview,
  F.SubmitToStart,
  F.FillRate,
  F.SpeedToSubmitDays,
  F.ExtensionRate,
  F.GpPerHour,
  F.TotalGp,
  F.SubmittalsPerStart,
  F.GpPerStart,
];

export function figure(id: F, over: Partial<ClientScorecardFigureModel> = {}): ClientScorecardFigureModel {
  const m = META[id];
  return {
    figure: id,
    name: m.name,
    description: `About ${m.name.toLowerCase()}`,
    isMoney: m.money,
    higherIsBetter: m.higher,
    value: 1,
    sampleSize: 12,
    isSuppressed: false,
    agencyValue: 1,
    agencySampleSize: 90,
    trend: [],
    ...over,
  };
}

const VALUES: Record<F, [number, number]> = {
  [F.ResponseDays]: [0.9, 1.6],
  [F.SubmitToInterview]: [0.5, 0.4],
  [F.SubmitToStart]: [0.43, 0.27],
  [F.FillRate]: [0.8, 0.8],
  [F.SpeedToSubmitDays]: [2.1, 1.4],
  [F.ExtensionRate]: [0.6, 0.5],
  [F.GpPerHour]: [14.2, 11],
  [F.TotalGp]: [18400, 120000],
  [F.SubmittalsPerStart]: [3.2, 4],
  [F.GpPerStart]: [2300, 2000],
};

/** A client with every figure filled; `over` replaces single figures. */
export function client(name: string, id: string | null, over: Partial<Record<F, Partial<ClientScorecardFigureModel>>> = {}, extra: Partial<ClientScorecardModel> = {}): ClientScorecardModel {
  return {
    clientId: id,
    name,
    isUnassigned: id === null,
    isActive: true,
    submittalCount: 14,
    unansweredCount: 1,
    startCount: 4,
    startsWithoutSubmittal: 0,
    awaitingFirstSubmittalCount: 0,
    activeHeads: 3,
    figures: FIGURE_ORDER.map((f) =>
      figure(f, {
        value: VALUES[f][0],
        agencyValue: VALUES[f][1],
        trend: [f === F.ResponseDays || f === F.SubmitToStart || f === F.GpPerHour || f === F.SubmittalsPerStart ? null : 1, null, 1.2, 1.4, 1.1, 1.3, 1.5, 1.2, 1.1, 1.4, 1.2, 1.3, 1.6] as number[], // the server sends null for a week without a sample; the generated type says number
        ...(over[f] ?? {}),
      }),
    ),
    ...extra,
  };
}

export function scorecardReport(over: Partial<ClientScorecardReportModel> = {}, c: ClientScorecardModel = client('Cedar Grove Health', 'c1')): ClientScorecardReportModel {
  return {
    reportType: ReportTypeConstants.Activity,
    from: '2026-08-01',
    to: '2026-10-29',
    extensionFrom: '2025-10-30',
    extensionTo: '2026-10-29',
    minimumSampleSize: 5,
    canViewRates: true,
    trendWeekEnds: WEEK_ENDS,
    client: c,
    ...over,
  };
}

export function listReport(over: Partial<ClientScorecardListModel> = {}): ClientScorecardListModel {
  return {
    reportType: ReportTypeConstants.Activity,
    from: '2026-08-01',
    to: '2026-10-29',
    minimumSampleSize: 5,
    canViewRates: true,
    agency: client('All clients', null, {}, { isUnassigned: false, submittalCount: 60, startCount: 14 }),
    clients: [
      client('Cedar Grove Health', 'c1'),
      client('Birch Hospital', 'c2', { [F.ResponseDays]: { value: 3.4, sampleSize: 20 }, [F.GpPerHour]: { value: 9.5 } }, { submittalCount: 30 }),
      client('Aspen Clinic', 'c3', { [F.ResponseDays]: { value: null, isSuppressed: true, sampleSize: 3 }, [F.SubmittalsPerStart]: { value: null } }, { submittalCount: 3, startCount: 0 }),
      client('No client', null, {}, { submittalCount: 5 }),
    ],
    ...over,
  };
}
