import { Injectable, inject, signal } from '@angular/core';
import { NavigationEnd, Router } from '@angular/router';
import { Subscription, filter } from 'rxjs';
import { MessageService } from '../../api/services/message.service';
import { SessionCache } from '../../core/auth/session-cache';

const POLL_INTERVAL_MS = 60_000;

/**
 * The recruiter's unread-message count for the sidebar badge. The app shell calls `start()` while
 * the caller may read messages: the count is fetched immediately, on every navigation, and every
 * 60s while the document is visible. Registered with SessionCache, so logout/login stops the poll
 * and zeroes the count.
 */
@Injectable({ providedIn: 'root' })
export class MessageUnreadService {
  private readonly api = inject(MessageService);
  private readonly router = inject(Router);

  private readonly countSignal = signal(0);
  readonly count = this.countSignal.asReadonly();

  private timer: ReturnType<typeof setInterval> | null = null;
  private navSub: Subscription | null = null;
  private generation = 0;

  constructor() {
    inject(SessionCache).register(() => {
      this.stop();
      this.countSignal.set(0);
    });
  }

  start(): void {
    if (this.timer !== null) {
      return;
    }
    this.refresh();
    this.timer = setInterval(() => this.refresh(), POLL_INTERVAL_MS);
    this.navSub = this.router.events.pipe(filter((e) => e instanceof NavigationEnd)).subscribe(() => this.refresh());
  }

  stop(): void {
    if (this.timer !== null) {
      clearInterval(this.timer);
      this.timer = null;
    }
    this.navSub?.unsubscribe();
    this.navSub = null;
    this.generation++;
  }

  refresh(): void {
    if (document.visibilityState === 'hidden') {
      return;
    }
    const generation = this.generation;
    this.api.apiV1MessagesUnreadCountGet().subscribe({
      // A response that lands after stop()/logout must not repopulate the badge.
      next: (r) => {
        if (generation === this.generation) {
          this.countSignal.set(r.count ?? 0);
        }
      },
      error: () => undefined,
    });
  }
}
