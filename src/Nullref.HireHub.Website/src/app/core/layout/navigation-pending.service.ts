import { Injectable, inject, signal } from '@angular/core';
import {
  NavigationCancel,
  NavigationEnd,
  NavigationError,
  NavigationSkipped,
  NavigationStart,
  Router,
} from '@angular/router';

/**
 * Tracks the router's in-flight navigation so layouts can hide the outgoing screen and show a
 * page skeleton the moment a navigation starts, instead of leaving the old screen on display
 * while lazy chunks load. `isPending(prefix, depth)` is true only when the target URL differs
 * from the settled URL within the outlet a layout owns: `prefix` is the URL prefix that outlet
 * lives under (e.g. ['admin']) and `depth` how many segments after it identify a screen. That
 * keeps child-route dialogs (`/jobs` -> `/jobs/new`) from blanking the list behind them.
 */
@Injectable({ providedIn: 'root' })
export class NavigationPendingService {
  private readonly router = inject(Router);
  private current: string[] = this.segments(this.router.url);
  private readonly target = signal<string[] | null>(null);

  constructor() {
    this.router.events.subscribe((event) => {
      if (event instanceof NavigationStart) {
        this.target.set(this.segments(event.url));
      } else if (event instanceof NavigationEnd) {
        this.current = this.segments(event.urlAfterRedirects);
        this.target.set(null);
      } else if (
        event instanceof NavigationCancel ||
        event instanceof NavigationError ||
        event instanceof NavigationSkipped
      ) {
        this.target.set(null);
      }
    });
  }

  isPending(prefix: string[] = [], depth = 1): boolean {
    const target = this.target();
    if (!target) {
      return false;
    }
    const startsWithPrefix = (s: string[]): boolean => prefix.every((p, i) => s[i] === p);
    if (!startsWithPrefix(target) || !startsWithPrefix(this.current)) {
      return false;
    }
    const end = prefix.length + depth;
    return target.slice(prefix.length, end).join('/') !== this.current.slice(prefix.length, end).join('/');
  }

  private segments(url: string): string[] {
    const path = url.split(/[?#]/)[0];
    return path.split('/').filter((s) => s.length > 0);
  }
}
