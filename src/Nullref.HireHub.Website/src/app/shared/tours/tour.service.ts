import { DestroyRef, Injectable, computed, inject, signal } from '@angular/core';
import { DOCUMENT } from '@angular/common';
import { PageTour } from './tour.model';
import { HelpPreferencesService } from './help-preferences.service';

/** Delay before an autoStart tour opens, so the page's async data has time to render. */
export const TOUR_AUTOSTART_DELAY_MS = 600;
/** After the delay, the DOM must stay unchanged this long (data loaded, list/board rendered) before the tour opens. */
export const TOUR_AUTOSTART_SETTLE_MS = 500;
/** Upper bound on the total wait, so a page with a constantly animating DOM still gets its tour. */
export const TOUR_AUTOSTART_MAX_WAIT_MS = 5000;

/**
 * An autoStart tour is skipped while any of these is on screen: `app-modal` (`.modal__backdrop`),
 * the board's ticket slide-out, or any other modal dialog (the tour card itself is excluded).
 */
export const OPEN_DIALOG_SELECTOR =
  '.modal__backdrop, .ticket-detail__overlay, [role="dialog"][aria-modal="true"]:not(.tour-card)';

/**
 * Page tours. A page registers its tour (see `usePageTour`) so the Help menu can offer
 * "Tour this page"; `TourOverlayComponent` (mounted once in app.html) renders the active one.
 */
@Injectable({ providedIn: 'root' })
export class TourService {
  private readonly prefs = inject(HelpPreferencesService);
  private readonly document = inject(DOCUMENT);

  private readonly current = signal<PageTour | null>(null);
  private readonly active = signal<PageTour | null>(null);
  private readonly stepIndex = signal(0);
  private autoStartTimer: ReturnType<typeof setTimeout> | undefined;
  private cancelSettle: (() => void) | undefined;

  /** The tour registered by the page on screen (null when the page has none). */
  readonly currentTour = this.current.asReadonly();
  /** The tour being shown right now, if any. */
  readonly activeTour = this.active.asReadonly();
  readonly activeStepIndex = this.stepIndex.asReadonly();
  readonly activeStep = computed(() => this.active()?.steps[this.stepIndex()] ?? null);

  /** Makes `tour` the current page's tour. Returns a function that unregisters it. */
  register(tour: PageTour): () => void {
    this.current.set(tour);
    this.clearAutoStart();
    if (tour.autoStart && !this.prefs.hasSeenTour(tour.id)) {
      this.autoStartTimer = setTimeout(() => {
        this.autoStartTimer = undefined;
        // Wait until the page has stopped changing so the tour never pops in over content still loading.
        this.whenSettled(() => {
          if (
            this.current() === tour &&
            !this.active() &&
            !this.prefs.hasSeenTour(tour.id) &&
            !this.document.querySelector(OPEN_DIALOG_SELECTOR)
          ) {
            this.start(tour);
          }
        });
      }, TOUR_AUTOSTART_DELAY_MS);
    }
    return () => {
      if (this.current() !== tour) {
        return;
      }
      this.current.set(null);
      this.clearAutoStart();
      if (this.active() === tour) {
        this.end();
      }
    };
  }

  /** Starts `tour` (default: the current page's tour). Returns false when there is nothing to show. */
  start(tour: PageTour | null = this.current()): boolean {
    if (!tour || tour.steps.length === 0) {
      return false;
    }
    this.clearAutoStart();
    // Marked at start too, so an autoStart tour never shows twice even if the tab is closed mid-tour.
    this.prefs.markTourSeen(tour.id);
    this.stepIndex.set(0);
    this.active.set(tour);
    return true;
  }

  /** Next step; on the last step this ends the tour. */
  next(): void {
    const tour = this.active();
    if (!tour) {
      return;
    }
    if (this.stepIndex() < tour.steps.length - 1) {
      this.stepIndex.update((i) => i + 1);
    } else {
      this.end();
    }
  }

  back(): void {
    if (this.active() && this.stepIndex() > 0) {
      this.stepIndex.update((i) => i - 1);
    }
  }

  /** Closes the active tour and marks it seen. */
  end(): void {
    const tour = this.active();
    if (!tour) {
      return;
    }
    this.prefs.markTourSeen(tour.id);
    this.active.set(null);
    this.stepIndex.set(0);
  }

  /** Runs `done` once the document body has had no DOM mutations for the settle window (or the max wait passes). */
  private whenSettled(done: () => void): void {
    const body = this.document.body;
    if (typeof MutationObserver === 'undefined' || !body) {
      done();
      return;
    }
    let quietTimer: ReturnType<typeof setTimeout> | undefined;
    // Wrapped so it can be declared before `finish` without a temporal-dead-zone read of `finish`.
    const maxTimer = setTimeout(() => finish(), TOUR_AUTOSTART_MAX_WAIT_MS);
    const finish = () => {
      clearTimeout(quietTimer);
      clearTimeout(maxTimer);
      observer.disconnect();
      this.cancelSettle = undefined;
      done();
    };
    const arm = () => {
      clearTimeout(quietTimer);
      quietTimer = setTimeout(finish, TOUR_AUTOSTART_SETTLE_MS);
    };
    const observer = new MutationObserver(arm);
    observer.observe(body, { childList: true, subtree: true, attributes: true, characterData: true });
    arm();
    // Cancelling (clearAutoStart) must also stop the max timer.
    this.cancelSettle = () => {
      clearTimeout(quietTimer);
      clearTimeout(maxTimer);
      observer.disconnect();
    };
  }

  private clearAutoStart(): void {
    if (this.autoStartTimer !== undefined) {
      clearTimeout(this.autoStartTimer);
      this.autoStartTimer = undefined;
    }
    this.cancelSettle?.();
    this.cancelSettle = undefined;
  }
}

/**
 * Registers a page tour for as long as the calling component lives. Call it in an injection
 * context (a field initializer or the constructor): `constructor() { usePageTour(BOARD_TOUR); }`.
 */
export function usePageTour(tour: PageTour): void {
  const unregister = inject(TourService).register(tour);
  inject(DestroyRef).onDestroy(unregister);
}
