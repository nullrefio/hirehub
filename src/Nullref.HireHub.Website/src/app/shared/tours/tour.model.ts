/** Where a popover sits relative to its anchor. It flips to the opposite side when it would not fit. */
export type TourPlacement = 'top' | 'bottom' | 'left' | 'right';

/**
 * One step of a page tour. `target` is a CSS selector, normally `[data-tour="some-name"]`.
 * When it is missing, matches nothing, or matches something invisible at the time the step
 * shows, the step is rendered centered on screen with no spotlight (never throws, never blocks).
 * `body` is rendered as sanitized HTML, so simple markup (`<strong>`, `<em>`, `<br>`) works.
 */
export interface TourStep {
  target?: string;
  title: string;
  body: string;
  placement?: TourPlacement;
}

/** A guided tour for one page. `id` is stored in the per-user "seen tours" list, so keep it stable. */
export interface PageTour {
  id: string;
  title: string;
  steps: TourStep[];
  /** Start automatically the first time this user opens the page (once, then marked seen). */
  autoStart?: boolean;
}
