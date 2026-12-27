import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { QueueKindConstants } from '../../api/models/queue-kind-constants';
import { AuthService } from '../../core/auth/auth.service';
import { SavedViewService } from '../../shared/services/saved-view.service';
import { makeCounts, makePage, makeQueueItem } from './queue-fixtures';
import { QueueService } from './queue.service';
import { QueuesPageComponent } from './queues-page';

describe('QueuesPageComponent', () => {
  const counts = vi.fn();
  const list = vi.fn();
  const listView = vi.fn();
  const listBoardViews = vi.fn();
  const saveQueuePin = vi.fn();

  function create(query: Record<string, string> = {}) {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        { provide: QueueService, useValue: { counts, list, listView } },
        { provide: SavedViewService, useValue: { listBoardViews, saveQueuePin } },
        { provide: AuthService, useValue: { currentUser: () => ({ userId: 'me' }), hasPermission: () => true } },
        { provide: ActivatedRoute, useValue: { snapshot: { queryParamMap: { get: (k: string) => query[k] ?? null } } } },
      ],
    });
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const fixture = TestBed.createComponent(QueuesPageComponent);
    fixture.detectChanges();
    return { fixture, navigate, el: fixture.nativeElement as HTMLElement };
  }

  const q = (el: HTMLElement, id: string) => el.querySelector(`[data-testid="${id}"]`) as HTMLElement | null;

  beforeEach(() => {
    for (const m of [counts, list, listView, listBoardViews, saveQueuePin]) m.mockReset();
    counts.mockReturnValue(of(makeCounts({ PastTarget: 2, NotContacted: 0, FeedbackOwed: 1 } as never)));
    list.mockReturnValue(of(makePage([makeQueueItem({ ticketId: 't1' }), makeQueueItem({ ticketId: 't2', candidateName: 'Grace Hopper' })])));
    listView.mockReturnValue(of(makePage([makeQueueItem()])));
    listBoardViews.mockReturnValue(of([]));
  });

  it('opens the first queue with work when the address names none, and shows live counts in the rail', () => {
    const { el, navigate } = create();

    expect(list).toHaveBeenCalledWith(QueueKindConstants.PastTarget, expect.objectContaining({ mine: false }));
    expect(q(el, 'queue-count-PastTarget')?.textContent?.trim()).toBe('2');
    expect(q(el, 'queue-PastTarget')?.getAttribute('aria-current')).toBe('true');
    expect(q(el, 'queue-FeedbackOwed')?.getAttribute('aria-current')).toBeNull();
    expect(navigate).toHaveBeenCalled();
    expect(el.querySelectorAll('tbody tr').length).toBe(2);
  });

  it('opens the queue, mine and client named in the address', () => {
    const { el } = create({ queue: 'FeedbackOwed', mine: '1', clientId: 'c1', clientName: 'Mercy Health' });

    expect(counts).toHaveBeenCalledWith({ mine: true, clientId: 'c1' });
    expect(list).toHaveBeenCalledWith(QueueKindConstants.FeedbackOwed, expect.objectContaining({ mine: true, clientId: 'c1' }));
    expect(q(el, 'queues-mine')?.getAttribute('aria-pressed')).toBe('true');
    expect(q(el, 'queue-FeedbackOwed')?.getAttribute('aria-current')).toBe('true');
  });

  it('switches queue on a click and goes back to page one', () => {
    const { el, navigate } = create();

    q(el, 'queue-FeedbackOwed')!.click();

    expect(list).toHaveBeenLastCalledWith(QueueKindConstants.FeedbackOwed, expect.objectContaining({ pageNumber: 1 }));
    expect(navigate).toHaveBeenLastCalledWith([], expect.objectContaining({ queryParams: { queue: 'FeedbackOwed' } }));
  });

  it('reloads the counts and the list when Mine is pressed', () => {
    const { el } = create();
    counts.mockClear();

    q(el, 'queues-mine')!.click();

    expect(counts).toHaveBeenCalledWith({ mine: true, clientId: null });
    expect(list).toHaveBeenLastCalledWith(expect.anything(), expect.objectContaining({ mine: true }));
  });

  it('opens a pinned saved view from the rail', () => {
    counts.mockReturnValue(of(makeCounts({}, [{ savedViewId: 'v1', name: 'Interviewing now', count: 3 }])));
    const { el, fixture } = create();

    q(el, 'queue-view-v1')!.click();
    fixture.detectChanges();

    expect(listView).toHaveBeenCalledWith('v1', expect.objectContaining({ pageNumber: 1 }));
    expect(q(el, 'queue-title')?.textContent).toContain('Interviewing now');
    expect(q(el, 'queue-unpin')).not.toBeNull();
  });

  it('unpins the open view and refreshes the rail', () => {
    counts.mockReturnValue(of(makeCounts({}, [{ savedViewId: 'v1', name: 'Interviewing now', count: 3 }])));
    saveQueuePin.mockReturnValue(of({ id: 'v1', queuePinned: false }));
    const { el } = create({ queue: 'view:v1' });
    counts.mockClear();

    q(el, 'queue-unpin')!.click();

    expect(saveQueuePin).toHaveBeenCalledWith('v1', false);
    expect(counts).toHaveBeenCalled();
  });

  it('offers only my own unpinned views and pins the chosen one', () => {
    listBoardViews.mockReturnValue(of([{ id: 'a', name: 'Mine', ownerUserId: 'me' }, { id: 'b', name: 'Theirs', ownerUserId: 'other' }]));
    saveQueuePin.mockReturnValue(of({ id: 'a', queuePinned: true }));
    const { fixture, el } = create();

    expect(fixture.componentInstance.pinnable().map((v) => v.id)).toEqual(['a']);
    fixture.componentInstance.pinChoice.set('a');
    fixture.detectChanges();
    q(el, 'queue-pin')!.click();

    expect(saveQueuePin).toHaveBeenCalledWith('a', true);
  });

  it('says so in words when the list fails to load', () => {
    list.mockReturnValue(throwError(() => new Error('boom')));
    const { el } = create();

    expect(q(el, 'queue-error')?.textContent).toBeTruthy();
  });

  it('does not list a queue the server did not send', () => {
    const c = makeCounts({ PastTarget: 1 } as never);
    c.items = c.items.filter((i) => i.kind !== QueueKindConstants.CredentialsExpiring);
    counts.mockReturnValue(of(c));
    const { el } = create();

    expect(q(el, 'queue-CredentialsExpiring')).toBeNull();
    expect(q(el, 'queue-PastTarget')).not.toBeNull();
  });

  it('shows the empty text when a queue has nothing', () => {
    counts.mockReturnValue(of(makeCounts()));
    list.mockReturnValue(of(makePage([])));
    const { el } = create();

    expect(el.querySelectorAll('tbody tr').length).toBe(0);
    expect(q(el, 'queue-summary')?.textContent).toBeDefined();
  });
});
