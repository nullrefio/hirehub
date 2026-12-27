import { BoardDueStateConstants } from '../../api/models/board-due-state-constants';
import { DeskTodoKindConstants } from '../../api/models/desk-todo-kind-constants';
import { QueueKindConstants } from '../../api/models/queue-kind-constants';
import { makeCounts, makeQueueItem } from './queue-fixtures';
import {
  QUEUE_ORDER,
  countOf,
  defaultSelection,
  deskQueueLink,
  dueClock,
  dueText,
  isAvailable,
  parseSelection,
  queueMeta,
  queueQueryParams,
  railLabel,
  readQueueParams,
  sameSelection,
  selectionKey,
  summaryText,
  ticketCount,
} from './queue-view';

describe('queue-view', () => {
  const now = new Date('2026-10-09T12:00:00Z');

  it('names every queue, in the rail order, with the rule in words and an empty state', () => {
    expect(QUEUE_ORDER).toHaveLength(8);
    expect(QUEUE_ORDER[7]).toBe(QueueKindConstants.ClearToStart);
    for (const kind of QUEUE_ORDER) {
      const meta = queueMeta(kind);
      expect(meta.kind).toBe(kind);
      expect(meta.label.length).toBeGreaterThan(3);
      expect(meta.rule.endsWith('.')).toBe(true);
      expect(meta.empty.endsWith('.')).toBe(true);
    }
    expect(queueMeta(QueueKindConstants.NotContacted).label).toBe('Not contacted (24h)');
    expect(queueMeta(QueueKindConstants.CredentialsExpiring).label).toBe('Credentials expiring (30d)');
  });

  it('names the Not clear to start queue (Chunk 64b), with the id-card icon, and reads it from the address', () => {
    const meta = queueMeta(QueueKindConstants.ClearToStart);
    expect(meta).toMatchObject({ kind: QueueKindConstants.ClearToStart, label: 'Not clear to start', icon: 'id-card' });
    expect(meta.rule).toContain('14 days');
    expect(parseSelection('ClearToStart')).toEqual({ type: 'kind', kind: QueueKindConstants.ClearToStart });
    expect(queueQueryParams({ type: 'kind', kind: QueueKindConstants.ClearToStart }, true)).toEqual({ queue: 'ClearToStart', mine: '1' });
  });

  it('reads and writes the selection in the address', () => {
    expect(parseSelection('PastTarget')).toEqual({ type: 'kind', kind: QueueKindConstants.PastTarget });
    expect(parseSelection(' view:abc ')).toEqual({ type: 'view', id: 'abc' });
    expect(parseSelection('view:')).toBeNull();
    expect(parseSelection('Nonsense')).toBeNull();
    expect(parseSelection('')).toBeNull();
    expect(parseSelection(null)).toBeNull();
    expect(selectionKey({ type: 'kind', kind: QueueKindConstants.FeedbackOwed })).toBe('FeedbackOwed');
    expect(selectionKey({ type: 'view', id: 'v1' })).toBe('view:v1');
    expect(sameSelection({ type: 'view', id: 'v1' }, { type: 'view', id: 'v1' })).toBe(true);
    expect(sameSelection({ type: 'view', id: 'v1' }, { type: 'kind', kind: QueueKindConstants.EndingSoon })).toBe(false);
    expect(sameSelection(null, null)).toBe(true);
    expect(sameSelection(null, { type: 'view', id: 'v1' })).toBe(false);
  });

  it('keeps only what is set in the address', () => {
    const params = readQueueParams((k) => ({ queue: 'EndingSoon', mine: '1' })[k] ?? null);
    expect(params).toEqual({ selection: { type: 'kind', kind: QueueKindConstants.EndingSoon }, mine: true });
    expect(readQueueParams(undefined)).toEqual({ selection: null, mine: false });
    expect(queueQueryParams({ type: 'kind', kind: QueueKindConstants.PastTarget }, true)).toEqual({ queue: 'PastTarget', mine: '1' });
    expect(queueQueryParams(null, false)).toEqual({});
  });

  it('counts a queue only when the server sent it', () => {
    const counts = makeCounts({ [QueueKindConstants.PastTarget]: 4 });
    expect(countOf(counts, QueueKindConstants.PastTarget)).toBe(4);
    expect(countOf({ ...counts, items: counts.items.filter((x) => x.kind !== QueueKindConstants.EndingSoon) }, QueueKindConstants.EndingSoon)).toBeNull();
    expect(countOf(null, QueueKindConstants.PastTarget)).toBeNull();
  });

  it('opens the first queue with work, else the first one, else a pinned view', () => {
    expect(defaultSelection(makeCounts({ [QueueKindConstants.AwaitingClient]: 2, [QueueKindConstants.PastTarget]: 9 }))).toEqual({ type: 'kind', kind: QueueKindConstants.AwaitingClient });
    expect(defaultSelection(makeCounts())).toEqual({ type: 'kind', kind: QueueKindConstants.NotContacted });
    expect(defaultSelection({ ...makeCounts(), items: [], pinned: [{ savedViewId: 'v1', name: 'Mine', count: 1 }] })).toEqual({ type: 'view', id: 'v1' });
    expect(defaultSelection({ ...makeCounts(), items: [] })).toBeNull();
  });

  it('knows whether a selection still exists', () => {
    const counts = makeCounts({}, [{ savedViewId: 'v1', name: 'Hot', count: 1 }]);
    counts.items = counts.items.filter((x) => x.kind !== QueueKindConstants.EndingSoon);
    expect(isAvailable(counts, { type: 'kind', kind: QueueKindConstants.PastTarget })).toBe(true);
    expect(isAvailable(counts, { type: 'kind', kind: QueueKindConstants.EndingSoon })).toBe(false);
    expect(isAvailable(counts, { type: 'view', id: 'v1' })).toBe(true);
    expect(isAvailable(counts, { type: 'view', id: 'gone' })).toBe(false);
  });

  it('words a count and the rail label', () => {
    expect(ticketCount(1)).toBe('1 ticket');
    expect(ticketCount(0)).toBe('0 tickets');
    expect(railLabel('Past target', 23)).toBe('Past target, 23 tickets');
    expect(railLabel('Past target', null)).toBe('Past target');
    expect(summaryText(0, false)).toBe('Nothing here.');
    expect(summaryText(0, true)).toBe('Nothing here for your tickets.');
    expect(summaryText(3, true)).toBe('3 tickets of yours, most urgent first.');
    expect(summaryText(1, false)).toBe('1 ticket, most urgent first.');
  });

  it('links each My Desk group into the matching queue, narrowed to my tickets', () => {
    expect(deskQueueLink(DeskTodoKindConstants.Stalled)).toEqual({ route: ['/queues'], queryParams: { queue: 'PastTarget', mine: '1' } });
    expect(deskQueueLink(DeskTodoKindConstants.ScorecardOwed)?.queryParams['queue']).toBe('FeedbackOwed');
    expect(deskQueueLink(DeskTodoKindConstants.EndingSoon)?.queryParams['queue']).toBe('EndingSoon');
    expect(deskQueueLink(DeskTodoKindConstants.AwaitingClient)?.queryParams['queue']).toBe('AwaitingClient');
    expect(deskQueueLink(DeskTodoKindConstants.UnreadMessage)).toBeNull();
  });

  it('says a late row is late and a row with no due time has none (icon and words, never colour alone)', () => {
    const late = makeQueueItem({ dueAt: '2026-10-07T12:00:00Z' });
    expect(dueClock(late, now)?.state).toBe(BoardDueStateConstants.Late);
    expect(dueClock(late, now)?.text).toBe('Late 2d');
    expect(dueClock(late, now)?.icon).toBe('alert-triangle');
    expect(dueText(late, now)).toBe('Late 2d');
    const soon = makeQueueItem({ dueAt: '2026-10-09T18:00:00Z' });
    expect(dueText(soon, now)).toBe('Due in 6h');
    const none = makeQueueItem({ dueAt: null, dueState: null });
    expect(dueClock(none, now)).toBeNull();
    expect(dueText(none, now)).toBe('No due time');
  });
});
