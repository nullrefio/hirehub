import { BoardStageTimeStateConstants } from '../../api/models/board-stage-time-state-constants';
import { KanbanCardTicket } from '../../shared/components/kanban-card/kanban-card';
import { BoardCardSignals } from '../../shared/models/board-signals';
import { attentionReasons, buildLanes, readCollapsedLanes, splitByStage, writeCollapsedLanes } from './board-lanes';

const signals = (over: Partial<BoardCardSignals> = {}): BoardCardSignals => ({
  ticketId: 't',
  daysInStage: 1,
  targetDays: 3,
  stageTimeState: BoardStageTimeStateConstants.Within,
  hasResume: false,
  isReferral: false,
  jobIsConfidential: false,
  tags: [],
  tagOverflowCount: 0,
  noteCount: 0,
  unreadMessageCount: 0,
  otherActiveApplicationCount: 0,
  doNotReturn: [],
  hasLegalHold: false,
  automationFailed: false,
  requiredFieldsMissingCount: 0,
  feedbackOverdue: false,
  feedbackRemindersSent: 0,
  isBlocked: false,
  ...over,
});

const t = (id: string, over: Partial<KanbanCardTicket> = {}): KanbanCardTicket => ({
  id,
  title: id,
  candidateId: 'c' + id,
  jobId: 'j1',
  currentStageId: 's1',
  currentStageEnteredAt: '2026-09-01T00:00:00Z',
  integrityFlagged: false,
  candidateName: 'Name ' + id,
  roleTitle: 'Nurse',
  ...over,
});

describe('attentionReasons', () => {
  it('lists each of the four reasons, in a fixed order', () => {
    const all = t('1', { signals: signals({ stageTimeState: BoardStageTimeStateConstants.Over, isBlocked: true, feedbackOverdue: true, automationFailed: true }) });
    expect(attentionReasons(all)).toEqual(['over-target', 'blocked', 'feedback-overdue', 'automation-failed']);
    expect(attentionReasons(t('2', { signals: signals() }))).toEqual([]);
    expect(attentionReasons(t('3', { signals: signals({ stageTimeState: BoardStageTimeStateConstants.AtTarget }) }))).toEqual([]);
  });

  it('a ticket without signals can still be blocked, from the ticket itself', () => {
    expect(attentionReasons(t('1', { blockedReason: 'x' }))).toEqual(['blocked']);
    expect(attentionReasons(t('2'))).toEqual([]);
  });
});

describe('buildLanes', () => {
  const tickets = [
    t('1', { roleTitle: 'Nurse', jobId: 'j1' }),
    t('2', { roleTitle: 'Doctor', jobId: 'j2', signals: signals({ isBlocked: true }) }),
    t('3', { roleTitle: 'Doctor', jobId: 'j2' }),
  ];

  it('gives no lanes for None', () => {
    expect(buildLanes(tickets, 'none')).toEqual([]);
  });

  it('puts the attention lane first and each ticket in exactly one lane', () => {
    const lanes = buildLanes(tickets, 'job');
    expect(lanes.map((l) => l.key)).toEqual(['attention', 'job:j2', 'job:j1']);
    expect(lanes.flatMap((l) => l.tickets.map((x) => x.id)).sort()).toEqual(['1', '2', '3']);
  });

  it('makes no attention lane when nothing needs attention, and no empty lanes', () => {
    const lanes = buildLanes([tickets[0], tickets[2]], 'attention');
    expect(lanes.map((l) => l.key)).toEqual(['rest']);
  });
});

describe('splitByStage', () => {
  it('splits by stage and collects unknown stages', () => {
    const r = splitByStage([t('1'), t('2', { currentStageId: 's2' }), t('3', { currentStageId: 'gone' })], ['s1', 's2', 's3']);
    expect(r.byStage.get('s1')?.map((x) => x.id)).toEqual(['1']);
    expect(r.byStage.get('s3')).toEqual([]);
    expect(r.unmapped.map((x) => x.id)).toEqual(['3']);
  });
});

describe('collapsed lanes storage', () => {
  it('round-trips, and ignores garbage', () => {
    writeCollapsedLanes(new Set(['a', 'b']));
    expect([...readCollapsedLanes()].sort()).toEqual(['a', 'b']);
    localStorage.setItem('hirehub.board.collapsed-lanes', '{not json');
    expect(readCollapsedLanes().size).toBe(0);
    localStorage.setItem('hirehub.board.collapsed-lanes', '[1,"x"]');
    expect([...readCollapsedLanes()]).toEqual(['x']);
    localStorage.removeItem('hirehub.board.collapsed-lanes');
  });
});
