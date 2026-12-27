import { KanbanCardTicket } from '../../shared/components/kanban-card/kanban-card';
import { SavedView } from '../../shared/models/saved-view';
import { BUILT_IN_CHIPS, MAX_VIEW_CHIPS, matchesBuiltInChip, quickFilterBuiltIn, quickFilterViewId, splitViewChips } from './board-quick-filters';

const v = (id: string, name: string, ownerUserId = 'me'): SavedView => ({ id, name, ownerUserId, shareScope: 'Tenant', subject: 'TicketBoard' });

describe('splitViewChips', () => {
  it('caps the chips at six and puts the rest under More', () => {
    const views = Array.from({ length: 10 }, (_, i) => v('v' + i, 'V' + String(i).padStart(2, '0')));
    const r = splitViewChips(views, 'me');
    expect(MAX_VIEW_CHIPS).toBe(6);
    expect(r.chips.length).toBe(6);
    expect(r.more.length).toBe(4);
  });

  it('has no More at exactly six', () => {
    expect(splitViewChips(Array.from({ length: 6 }, (_, i) => v('v' + i, 'V' + i)), 'me').more).toEqual([]);
  });
});

describe('built-in chips', () => {
  it('has the four default chips', () => {
    expect(BUILT_IN_CHIPS.map((c) => c.label)).toEqual(['My tickets', 'Past target', 'Waiting on me', 'Feedback due']);
  });

  it('feedback due also counts outstanding feedback that is not yet overdue', () => {
    const ticket = { assignedToUserId: 'x', signals: { feedbackOverdue: false, feedbackExpected: 3, feedbackSubmitted: 1 } } as unknown as KanbanCardTicket;
    expect(matchesBuiltInChip('feedback-due', ticket, 'me')).toBe(true);
    const done = { signals: { feedbackOverdue: false, feedbackExpected: 3, feedbackSubmitted: 3 } } as unknown as KanbanCardTicket;
    expect(matchesBuiltInChip('feedback-due', done, 'me')).toBe(false);
    expect(matchesBuiltInChip('feedback-due', {} as KanbanCardTicket, 'me')).toBe(false);
    expect(matchesBuiltInChip('my-tickets', ticket, undefined)).toBe(false);
  });

  it('parses the quick-filter value', () => {
    expect(quickFilterViewId('view:abc')).toBe('abc');
    expect(quickFilterViewId('all')).toBeNull();
    expect(quickFilterBuiltIn('builtin:my-tickets')).toBe('my-tickets');
    expect(quickFilterBuiltIn('view:abc')).toBeNull();
  });
});
