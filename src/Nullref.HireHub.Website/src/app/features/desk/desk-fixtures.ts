import { DeskMetricConstants } from '../../api/models/desk-metric-constants';
import { DeskMetricModel } from '../../api/models/desk-metric-model';
import { DeskModel } from '../../api/models/desk-model';
import { DeskTodoGroupModel } from '../../api/models/desk-todo-group-model';
import { DeskTodoKindConstants } from '../../api/models/desk-todo-kind-constants';
import { DeskTrendConstants } from '../../api/models/desk-trend-constants';

/** Test data for the My Desk specs: twelve Monday-to-Sunday weeks ending on the Monday 2026-10-05. */
export const WEEK_STARTS: string[] = [
  '2026-07-20', '2026-07-27', '2026-08-03', '2026-08-10', '2026-08-17', '2026-08-24',
  '2026-08-31', '2026-09-07', '2026-09-14', '2026-09-21', '2026-09-28', '2026-10-05',
];

export function makeMetric(metric: DeskMetricConstants, counts: number[], overrides: Partial<DeskMetricModel> = {}): DeskMetricModel {
  const padded = [...Array(12 - counts.length).fill(0), ...counts];
  return {
    metric,
    thisWeek: padded[11],
    lastWeek: padded[10],
    lastWeekToDate: padded[10],
    trend: DeskTrendConstants.Level,
    weeks: padded.map((count, i) => ({ startsOn: WEEK_STARTS[i], count, isCurrentWeek: i === 11 })),
    ...overrides,
  };
}

export function makeModel(overrides: Partial<DeskModel> = {}): DeskModel {
  return {
    generatedAt: '2026-10-06T09:00:00Z',
    today: '2026-10-06',
    weekStartsOn: '2026-10-05',
    isHiringManagerMode: false,
    metrics: [
      makeMetric(DeskMetricConstants.Submittals, [0, 1, 2, 3], { trend: DeskTrendConstants.Up, lastWeekToDate: 1 }),
      makeMetric(DeskMetricConstants.Interviews, [2, 1], { trend: DeskTrendConstants.Down, lastWeekToDate: 2 }),
      makeMetric(DeskMetricConstants.Offers, [0, 0, 1, 1]),
      makeMetric(DeskMetricConstants.Starts, []),
    ],
    credentials: { expiringSoon: 3, alreadyExpired: 1, days: 30 },
    todo: [
      {
        kind: DeskTodoKindConstants.Stalled,
        total: 12,
        items: [{ title: 'Ada Nurse', ticketId: 't1', jobTitle: 'ICU RN', stageName: 'Screen', days: 9, targetDays: 5 }],
      },
      { kind: DeskTodoKindConstants.ScorecardOwed, total: 0, items: [] },
      {
        kind: DeskTodoKindConstants.UnreadMessage,
        total: 1,
        items: [{ title: 'Ben Carer', conversationId: 'c1', count: 2, at: '2026-10-05T08:00:00Z' }],
      },
      {
        kind: DeskTodoKindConstants.EndingSoon,
        total: 1,
        items: [{ title: 'Cy Aide', assignmentId: 'a1', jobTitle: 'CNA', days: 1, endsOn: '2026-10-07' }],
      },
      {
        kind: DeskTodoKindConstants.AwaitingClient,
        total: 2,
        items: [{ title: 'Di Nurse', ticketId: 't2', jobTitle: 'ICU RN', contactName: 'Jo Ortiz', at: '2026-10-02T09:00:00Z', days: 4 }],
      },
    ] as DeskTodoGroupModel[],
    todoTotal: 16,
    ...overrides,
  };
}
