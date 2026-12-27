import { TestBed } from '@angular/core/testing';
import { NavigationEnd, Router } from '@angular/router';
import { Observable, Subject, of, throwError } from 'rxjs';
import { UnreadCountModel } from '../../api/models/unread-count-model';
import { MessageService } from '../../api/services/message.service';
import { SessionCache } from '../../core/auth/session-cache';
import { MessageUnreadService } from './message-unread.service';

describe('MessageUnreadService', () => {
  const getCount = vi.fn<() => Observable<UnreadCountModel>>();
  const routerEvents = new Subject<unknown>();

  function create() {
    TestBed.configureTestingModule({
      providers: [
        { provide: Router, useValue: { events: routerEvents } },
        { provide: MessageService, useValue: { apiV1MessagesUnreadCountGet: getCount } },
      ],
    });
    return TestBed.inject(MessageUnreadService);
  }

  beforeEach(() => {
    vi.useFakeTimers();
    vi.spyOn(document, 'visibilityState', 'get').mockReturnValue('visible');
    getCount.mockReset().mockReturnValue(of({ count: 3 }));
  });
  afterEach(() => {
    vi.useRealTimers();
    vi.restoreAllMocks();
  });

  it('fetches immediately on start, then every 60s, and exposes the count', () => {
    const svc = create();
    expect(svc.count()).toBe(0);
    svc.start();
    expect(getCount).toHaveBeenCalledTimes(1);
    expect(svc.count()).toBe(3);
    getCount.mockReturnValue(of({ count: 5 }));
    vi.advanceTimersByTime(60_000);
    expect(getCount).toHaveBeenCalledTimes(2);
    expect(svc.count()).toBe(5);
    svc.stop();
  });

  it('start() is idempotent', () => {
    const svc = create();
    svc.start();
    svc.start();
    expect(getCount).toHaveBeenCalledTimes(1);
    vi.advanceTimersByTime(60_000);
    expect(getCount).toHaveBeenCalledTimes(2);
    svc.stop();
  });

  it('refreshes on navigation while running, and not after stop()', () => {
    const svc = create();
    svc.start();
    getCount.mockClear();
    routerEvents.next(new NavigationEnd(1, '/board', '/board'));
    expect(getCount).toHaveBeenCalledTimes(1);
    svc.stop();
    routerEvents.next(new NavigationEnd(2, '/messages', '/messages'));
    expect(getCount).toHaveBeenCalledTimes(1);
  });

  it('does not poll while the document is hidden', () => {
    vi.spyOn(document, 'visibilityState', 'get').mockReturnValue('hidden');
    const svc = create();
    svc.start();
    vi.advanceTimersByTime(120_000);
    expect(getCount).not.toHaveBeenCalled();
    svc.stop();
  });

  it('keeps the last count when the request fails', () => {
    const svc = create();
    svc.start();
    getCount.mockReturnValue(throwError(() => new Error('down')));
    vi.advanceTimersByTime(60_000);
    expect(svc.count()).toBe(3);
    svc.stop();
  });

  it('stop() ends the poll', () => {
    const svc = create();
    svc.start();
    svc.stop();
    getCount.mockClear();
    vi.advanceTimersByTime(180_000);
    expect(getCount).not.toHaveBeenCalled();
  });

  it('is reset by SessionCache: polling stops, the count is zeroed, and a late response is ignored', () => {
    const late = new Subject<UnreadCountModel>();
    const svc = create();
    svc.start();
    expect(svc.count()).toBe(3);
    getCount.mockReset().mockReturnValue(late);
    svc.refresh();
    TestBed.inject(SessionCache).clearAll();
    expect(svc.count()).toBe(0);
    late.next({ count: 9 });
    expect(svc.count()).toBe(0);
    getCount.mockClear();
    vi.advanceTimersByTime(180_000);
    expect(getCount).not.toHaveBeenCalled();
  });
});
