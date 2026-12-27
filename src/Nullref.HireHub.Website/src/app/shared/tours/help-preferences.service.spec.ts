import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { AuthService } from '../../core/auth/auth.service';
import { SessionCache } from '../../core/auth/session-cache';
import { HelpPreferencesService } from './help-preferences.service';

describe('HelpPreferencesService', () => {
  const user = signal<{ userId: string } | null>({ userId: 'u1' });

  function create() {
    TestBed.configureTestingModule({
      providers: [{ provide: AuthService, useValue: { currentUser: user } }],
    });
    return TestBed.inject(HelpPreferencesService);
  }

  beforeEach(() => {
    localStorage.clear();
    user.set({ userId: 'u1' });
  });

  afterEach(() => vi.restoreAllMocks());

  it('defaults to hints on and no tours seen', () => {
    const prefs = create();
    expect(prefs.hintsEnabled()).toBe(true);
    expect(prefs.hasSeenTour('board')).toBe(false);
  });

  it('persists hints and seen tours under a per-user key', () => {
    const prefs = create();
    prefs.setHintsEnabled(false);
    prefs.markTourSeen('board');
    prefs.markTourSeen('board');
    expect(prefs.hintsEnabled()).toBe(false);
    expect(prefs.hasSeenTour('board')).toBe(true);
    expect(JSON.parse(localStorage.getItem('hh.help.v1.u1')!)).toEqual({ hintsOff: true, seenTours: ['board'], setupCardDismissed: false });
  });

  it('switches to the next user\'s own settings when the user changes', () => {
    const prefs = create();
    prefs.setHintsEnabled(false);
    user.set({ userId: 'u2' });
    expect(prefs.hintsEnabled()).toBe(true);
    user.set(null);
    expect(prefs.hintsEnabled()).toBe(true);
    prefs.markTourSeen('x');
    expect(localStorage.getItem('hh.help.v1.anon')).toContain('"x"');
    user.set({ userId: 'u1' });
    expect(prefs.hintsEnabled()).toBe(false);
  });

  it('re-reads storage when the session caches are cleared', () => {
    const prefs = create();
    expect(prefs.hintsEnabled()).toBe(true);
    localStorage.setItem('hh.help.v1.u1', JSON.stringify({ hintsOff: true, seenTours: [] }));
    TestBed.inject(SessionCache).clearAll();
    expect(prefs.hintsEnabled()).toBe(false);
  });

  it('resetTips clears seen tours and turns hints back on', () => {
    const prefs = create();
    prefs.setHintsEnabled(false);
    prefs.markTourSeen('board');
    prefs.resetTips();
    expect(prefs.hintsEnabled()).toBe(true);
    expect(prefs.hasSeenTour('board')).toBe(false);
  });

  it('remembers a dismissed setup card per user, in the same record, and resetTips does not bring it back', () => {
    const prefs = create();
    expect(prefs.setupCardDismissed()).toBe(false);
    prefs.markTourSeen('board');
    prefs.dismissSetupCard();
    expect(prefs.setupCardDismissed()).toBe(true);
    expect(prefs.hasSeenTour('board')).toBe(true);
    expect(JSON.parse(localStorage.getItem('hh.help.v1.u1')!)).toEqual({ hintsOff: false, seenTours: ['board'], setupCardDismissed: true });
    prefs.resetTips();
    expect(prefs.setupCardDismissed()).toBe(true);
    expect(prefs.hasSeenTour('board')).toBe(false);
    user.set({ userId: 'u2' });
    expect(prefs.setupCardDismissed()).toBe(false);
  });

  it('reads a record saved before the setup card flag existed as not dismissed', () => {
    localStorage.setItem('hh.help.v1.u1', JSON.stringify({ hintsOff: true, seenTours: ['board'] }));
    const prefs = create();
    expect(prefs.setupCardDismissed()).toBe(false);
    expect(prefs.hintsEnabled()).toBe(false);
  });

  it('ignores corrupt stored JSON', () => {
    localStorage.setItem('hh.help.v1.u1', '{not json');
    expect(create().hintsEnabled()).toBe(true);
  });

  it('works in memory when storage throws', () => {
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
      throw new Error('blocked');
    });
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new Error('blocked');
    });
    const prefs = create();
    expect(prefs.hintsEnabled()).toBe(true);
    prefs.setHintsEnabled(false);
    prefs.markTourSeen('board');
    expect(prefs.hintsEnabled()).toBe(false);
    expect(prefs.hasSeenTour('board')).toBe(true);
  });
});
