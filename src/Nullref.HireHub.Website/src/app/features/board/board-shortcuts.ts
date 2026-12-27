import { OPEN_DIALOG_SELECTOR } from '../../shared/tours/tour.service';

/** Chunk 52e: keyboard triage on the board. The key map, the "is the user typing" test and the card-to-card navigation are pure so they can be
 * tested without a browser; BoardComponent wires them to the document. */
export type ShortcutAction =
  | 'next-card'
  | 'prev-card'
  | 'next-column'
  | 'prev-column'
  | 'open'
  | 'assign'
  | 'assign-me'
  | 'note'
  | 'block'
  | 'help';

export interface ShortcutInfo {
  keys: string;
  action: ShortcutAction;
  description: string;
  /** Needs EditCandidates (the server checks it too). */
  edits: boolean;
}

/** The list shown in the "?" dialog, in reading order. */
export const SHORTCUTS: readonly ShortcutInfo[] = [
  { keys: 'J', action: 'next-card', description: 'Next card in the column', edits: false },
  { keys: 'K', action: 'prev-card', description: 'Previous card in the column', edits: false },
  { keys: 'N', action: 'next-column', description: 'Next column', edits: false },
  { keys: 'P', action: 'prev-column', description: 'Previous column', edits: false },
  { keys: 'Enter', action: 'open', description: 'Open the card', edits: false },
  { keys: 'A', action: 'assign', description: 'Assign the card to someone', edits: true },
  { keys: 'I', action: 'assign-me', description: 'Assign the card to me', edits: true },
  { keys: 'M', action: 'note', description: 'Add a note about the candidate', edits: true },
  { keys: 'B', action: 'block', description: 'Mark the card blocked, or clear it', edits: true },
  { keys: '?', action: 'help', description: 'Show these shortcuts', edits: false },
];

const KEY_ACTIONS: Record<string, ShortcutAction> = {
  j: 'next-card',
  k: 'prev-card',
  n: 'next-column',
  p: 'prev-column',
  enter: 'open',
  a: 'assign',
  i: 'assign-me',
  m: 'note',
  b: 'block',
  '?': 'help',
};

/** The action a key press means, or null. Any Ctrl, Cmd or Alt press is left to the browser. */
export function shortcutFor(event: Pick<KeyboardEvent, 'key' | 'ctrlKey' | 'metaKey' | 'altKey'>): ShortcutAction | null {
  if (event.ctrlKey || event.metaKey || event.altKey) return null;
  return KEY_ACTIONS[event.key?.toLowerCase()] ?? null;
}

/** True when a key press would be typing (or driving a control): an input, textarea, select or editable element has focus. */
export function isTypingTarget(target: EventTarget | null): boolean {
  const el = target as HTMLElement | null;
  if (!el || typeof el.closest !== 'function') return false;
  if (el.isContentEditable) return true;
  return el.closest('input, textarea, select, [contenteditable=""], [contenteditable="true"], [role="textbox"], [role="combobox"]') !== null;
}

/** True when the press landed on something that has its own Enter behaviour (a button, link or the card itself). */
export function isInteractiveTarget(target: EventTarget | null): boolean {
  const el = target as HTMLElement | null;
  if (!el || typeof el.closest !== 'function') return false;
  return el.closest('button, a[href], summary, [role="button"], [role="menuitem"]') !== null;
}

/** True while any dialog is open anywhere on the page (the app's modal, the ticket slide-out, the card menu's popover, a native dialog). The
 * help hints keep a hidden `role="dialog"` in the DOM, so a bare role test would always be true: this reuses the tour's own "open dialog" test. */
export function isDialogOpen(doc: Document): boolean {
  return doc.querySelector(`${OPEN_DIALOG_SELECTOR}, dialog[open], [role="menu"]`) !== null;
}

/** One column of cards in visual order, for navigation. Lanes contribute one cell per stage column (collapsed lanes contribute none). */
export interface NavCell {
  laneKey: string;
  stageId: string;
  ticketIds: string[];
}

export interface NavPosition {
  ticketId: string;
  cellIndex: number;
  /** Position in the column, zero-based. */
  cardIndex: number;
  cardCount: number;
}

/** Where a ticket sits in the visual order, or null when it is not on the board (filtered out, collapsed, moved away). */
export function locate(cells: readonly NavCell[], ticketId: string | null): NavPosition | null {
  if (!ticketId) return null;
  for (let cellIndex = 0; cellIndex < cells.length; cellIndex++) {
    const cardIndex = cells[cellIndex].ticketIds.indexOf(ticketId);
    if (cardIndex >= 0) return { ticketId, cellIndex, cardIndex, cardCount: cells[cellIndex].ticketIds.length };
  }
  return null;
}

/** The card a navigation key lands on. J and K move within the column and stop at its ends; N and P jump to the next or previous column that
 * has cards (carrying on into the next lane) and keep the row where they can. With nothing focused, any of them lands on the first card.
 * Null means "stay where you are". */
export function navigate(
  cells: readonly NavCell[],
  currentId: string | null,
  action: 'next-card' | 'prev-card' | 'next-column' | 'prev-column',
): NavPosition | null {
  const filled = cells.map((cell, index) => ({ cell, index })).filter((x) => x.cell.ticketIds.length > 0);
  if (filled.length === 0) return null;
  const at = (cellIndex: number, cardIndex: number): NavPosition => {
    const ids = cells[cellIndex].ticketIds;
    const clamped = Math.min(cardIndex, ids.length - 1);
    return { ticketId: ids[clamped], cellIndex, cardIndex: clamped, cardCount: ids.length };
  };

  const current = locate(cells, currentId);
  if (!current) return at(filled[0].index, 0);

  switch (action) {
    case 'next-card':
    case 'prev-card': {
      const next = current.cardIndex + (action === 'next-card' ? 1 : -1);
      return next < 0 || next >= current.cardCount ? null : at(current.cellIndex, next);
    }
    case 'next-column':
    case 'prev-column': {
      const step = action === 'next-column' ? 1 : -1;
      const target = filled.filter((x) => (x.index - current.cellIndex) * step > 0).sort((a, b) => (a.index - b.index) * step)[0];
      return target ? at(target.index, current.cardIndex) : null;
    }
  }
}
