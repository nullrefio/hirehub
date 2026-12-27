import { BoardDueStateConstants } from '../../api/models/board-due-state-constants';
import { QueueCountsModel } from '../../api/models/queue-counts-model';
import { QueueItemModel } from '../../api/models/queue-item-model';
import { QueueKindConstants } from '../../api/models/queue-kind-constants';
import { StageKindConstants } from '../../api/models/stage-kind-constants';

/** One queue row for the Queues specs. */
export function makeQueueItem(over: Partial<QueueItemModel> & { ticketId?: string; candidateName?: string } = {}): QueueItemModel {
  const { ticketId = 't1', candidateName = 'Ada Lovelace', ...rest } = over;
  return {
    detail: 'Phone screen: 2d past its 4-day target',
    dueAt: '2026-10-07T09:00:00Z',
    dueState: BoardDueStateConstants.Late,
    row: {
      ticketId,
      title: 'card',
      candidateId: 'c1',
      candidateName,
      jobId: 'j1',
      jobTitle: 'ICU RN',
      facilityName: 'Mercy North',
      pipelineId: 'p1',
      stageId: 's1',
      stageName: 'Phone screen',
      stageKind: StageKindConstants.Active,
      currentStageEnteredAt: '2026-10-03T09:00:00Z',
      integrityFlagged: false,
      lastActivityAt: '2026-10-08T09:00:00Z',
      customFieldValues: {},
      licenceStates: [],
      assignedToName: 'Rae Recruiter',
    },
    ...rest,
  };
}

/** The rail: every queue the server sends, in order, with the counts given (default 0), plus the pinned views. */
export function makeCounts(counts: Partial<Record<QueueKindConstants, number>> = {}, pinned: { savedViewId: string; name: string; count: number }[] = [], mine = false): QueueCountsModel {
  const order = [
    QueueKindConstants.NotContacted,
    QueueKindConstants.AwaitingClient,
    QueueKindConstants.PastTarget,
    QueueKindConstants.InterviewsNotScheduled,
    QueueKindConstants.FeedbackOwed,
    QueueKindConstants.CredentialsExpiring,
    QueueKindConstants.EndingSoon,
  ];
  return { generatedAt: '2026-10-09T12:00:00Z', mine, items: order.filter((k) => !(k in counts) || counts[k] !== undefined).map((kind) => ({ kind, count: counts[kind] ?? 0 })), pinned };
}

export function makePage(items: QueueItemModel[], over: Partial<{ totalItems: number; totalPages: number; pageNumber: number; pageSize: number }> = {}) {
  return { items, pageNumber: 1, pageSize: 10, totalItems: items.length, totalPages: items.length ? 1 : 0, ...over };
}
