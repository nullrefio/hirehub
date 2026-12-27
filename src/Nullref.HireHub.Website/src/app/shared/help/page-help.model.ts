/**
 * Plain-text help for one screen, shown by `<app-page-help key="...">` in a popup. Everything is
 * plain text (rendered with interpolation, never as HTML), so no markup in any string.
 */
export interface PageHelp {
  /** Popup heading, usually the screen's name. */
  title: string;
  /** One or two sentences: what this screen is and who uses it. */
  what: string;
  /** What you can do here, one short sentence each. */
  does: string[];
  /** Optional numbered walk-through of the main task on this screen. */
  steps?: { title: string; body: string }[];
  /** Optional "good to know" notes: permissions, side effects, things that can't be undone. */
  tips?: string[];
  /** Optional walkthrough section id (see public/help/hirehub-walkthrough.html), e.g. `a15`. */
  guide?: string;
}
