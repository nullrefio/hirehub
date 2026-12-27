import { Injectable } from '@angular/core';

/**
 * Registry of every in-memory, tenant/user-scoped cache in the UI (lookup maps, cached HTTP
 * results). AuthService clears them all on logout and on a fresh login, so data from one session
 * (or from a database that has since been reseeded) can never leak into the next.
 *
 * Any new root-level service that caches API data must call register() with a function that
 * resets it. Purely per-device state (e.g. the theme) is deliberately not registered.
 */
@Injectable({ providedIn: 'root' })
export class SessionCache {
  private readonly clearers = new Set<() => void>();

  register(clear: () => void): void {
    this.clearers.add(clear);
  }

  clearAll(): void {
    for (const clear of this.clearers) clear();
  }
}
