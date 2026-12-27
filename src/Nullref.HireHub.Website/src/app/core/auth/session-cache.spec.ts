import { TestBed } from '@angular/core/testing';
import { SessionCache } from './session-cache';

describe('SessionCache', () => {
  it('clearAll runs every registered clearer', () => {
    const cache = TestBed.inject(SessionCache);
    const a = vi.fn();
    const b = vi.fn();
    cache.register(a);
    cache.register(b);

    cache.clearAll();
    cache.clearAll();

    expect(a).toHaveBeenCalledTimes(2);
    expect(b).toHaveBeenCalledTimes(2);
  });
});
