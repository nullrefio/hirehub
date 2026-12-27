import { Injectable, signal } from '@angular/core';

/**
 * Lets the sidebar Help menu ("About this page") open the popup of whichever `<app-page-help>` is
 * currently on screen. Each page-help component registers its key on init and unregisters on
 * destroy; `openRequest` is bumped to ask the registered one to open.
 */
@Injectable({ providedIn: 'root' })
export class PageHelpService {
  /** Key of the page-level help on screen now, or null when the page has none. */
  readonly current = signal<string | null>(null);
  readonly openRequest = signal(0);

  register(key: string): void {
    this.current.set(key);
  }

  unregister(key: string): void {
    if (this.current() === key) {
      this.current.set(null);
    }
  }

  openCurrent(): void {
    if (this.current()) {
      this.openRequest.update((n) => n + 1);
    }
  }
}
