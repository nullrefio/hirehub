import { TestBed } from '@angular/core/testing';
import { SessionCache } from '../auth/session-cache';
import { CandidateSessionService } from './candidate-session.service';

const KEY = 'hirehub-candidate-session';
const future = () => new Date(Date.now() + 60 * 60 * 1000).toISOString();
const past = () => new Date(Date.now() - 1000).toISOString();

describe('CandidateSessionService', () => {
  beforeEach(() => sessionStorage.clear());
  afterEach(() => sessionStorage.clear());

  const create = () => TestBed.inject(CandidateSessionService);

  it('is signed out by default', () => {
    const s = create();
    expect(s.token()).toBeNull();
    expect(s.isSignedIn('acme')).toBe(false);
  });

  it('start() exposes the session and persists it to sessionStorage (never localStorage)', () => {
    const s = create();
    const expiresAtUtc = future();
    s.start({ accessToken: 'tok', expiresAtUtc, tenantSlug: 'acme' });
    expect(s.token()).toBe('tok');
    expect(s.tenantSlug()).toBe('acme');
    expect(s.isSignedIn('acme')).toBe(true);
    expect(JSON.parse(sessionStorage.getItem(KEY)!)).toEqual({
      token: 'tok',
      expiresAtUtc,
      tenantSlug: 'acme',
    });
    expect(localStorage.getItem(KEY)).toBeNull();
  });

  it('is not signed in for a different tenant slug', () => {
    const s = create();
    s.start({ accessToken: 'tok', expiresAtUtc: future(), tenantSlug: 'acme' });
    expect(s.isSignedIn('other')).toBe(false);
  });

  it('is not signed in once expired, and validToken() is null', () => {
    const s = create();
    s.start({ accessToken: 'tok', expiresAtUtc: past(), tenantSlug: 'acme' });
    expect(s.isSignedIn('acme')).toBe(false);
    expect(s.validToken()).toBeNull();
  });

  it('restores an unexpired stored session on construction', () => {
    sessionStorage.setItem(
      KEY,
      JSON.stringify({ token: 'tok', expiresAtUtc: future(), tenantSlug: 'acme' }),
    );
    const s = create();
    expect(s.isSignedIn('acme')).toBe(true);
    expect(s.validToken()).toBe('tok');
  });

  it('discards an expired or malformed stored session', () => {
    sessionStorage.setItem(
      KEY,
      JSON.stringify({ token: 'tok', expiresAtUtc: past(), tenantSlug: 'acme' }),
    );
    expect(create().token()).toBeNull();
    expect(sessionStorage.getItem(KEY)).toBeNull();

    TestBed.resetTestingModule();
    sessionStorage.setItem(KEY, '{not json');
    expect(create().token()).toBeNull();
  });

  it('signOut() clears memory and storage', () => {
    const s = create();
    s.start({ accessToken: 'tok', expiresAtUtc: future(), tenantSlug: 'acme' });
    s.signOut();
    expect(s.token()).toBeNull();
    expect(s.isSignedIn('acme')).toBe(false);
    expect(sessionStorage.getItem(KEY)).toBeNull();
  });

  it('is cleared by SessionCache.clearAll() (staff login/logout)', () => {
    const s = create();
    s.start({ accessToken: 'tok', expiresAtUtc: future(), tenantSlug: 'acme' });
    TestBed.inject(SessionCache).clearAll();
    expect(s.token()).toBeNull();
    expect(sessionStorage.getItem(KEY)).toBeNull();
  });

  it('keeps working in memory when sessionStorage throws', () => {
    const s = create();
    const spy = vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new Error('blocked');
    });
    expect(() =>
      s.start({ accessToken: 'tok', expiresAtUtc: future(), tenantSlug: 'acme' }),
    ).not.toThrow();
    expect(s.isSignedIn('acme')).toBe(true);
    spy.mockRestore();
  });
});
