/**
 * The shared data grid's vocabulary (Chunk 59a) and the pure rules behind it: how a header click cycles the sort, how the column chooser
 * reorders and hides, and where an arrow key moves. No Angular here, so every rule is tested without a DOM.
 */

/** What an inline editor looks like. `none` = read-only. */
export type GridEditorKind = 'none' | 'text' | 'number' | 'date' | 'select';

export interface GridOption {
  value: string;
  label: string;
}

export interface GridColumn<T> {
  /** Stable key: what the saved view stores and what the cell templates match on. */
  key: string;
  label: string;
  /** The header is a sort button. */
  sortable?: boolean;
  /** Cannot be hidden in the column chooser (the row's identity column). */
  required?: boolean;
  /** The text shown (and read by assistive technology) for the cell, and the seed of its editor. */
  value: (row: T) => string;
  /** The text an inline editor opens with, when it differs from the shown `value` (a number editor cannot hold "$1,200"). Defaults to `value`. */
  editValue?: (row: T) => string;
  editor?: GridEditorKind;
  /** For `select`: the choices for this row. The first (empty-valued) option clears the field. */
  options?: (row: T) => GridOption[];
  /** For `text`: the longest input. */
  maxLength?: number;
  /** A row-by-row switch for the editor (the edit permission, or a field this row does not have). Absent = editable when `editor` is set. */
  editable?: (row: T) => boolean;
  /** CSS width hint (for example `12rem`). */
  width?: string;
}

export interface GridSort {
  key: string;
  direction: 'asc' | 'desc';
}

export interface GridCellEdit<T> {
  row: T;
  column: GridColumn<T>;
  /** The new value as text. Empty = clear. */
  value: string;
}

/** The colour accent of a row. The label is always shown as words next to it: colour is never the only cue. */
export interface GridAccent {
  css: string | null;
  label: string;
}

/** A header click: not sorted -> ascending -> descending -> back to the default order (null). Another column starts at ascending. */
export function nextSort(current: GridSort | null, key: string): GridSort | null {
  if (!current || current.key !== key) return { key, direction: 'asc' };
  return current.direction === 'asc' ? { key, direction: 'desc' } : null;
}

/** aria-sort for a header. */
export function ariaSortFor(sort: GridSort | null, key: string): 'ascending' | 'descending' | 'none' {
  if (!sort || sort.key !== key) return 'none';
  return sort.direction === 'asc' ? 'ascending' : 'descending';
}

/** The columns to show, in the order of `keys`: unknown keys are dropped, required columns are added up front when missing, and
 * `keys = null` means every column in its own order. Duplicates are dropped. */
export function resolveColumns<T>(all: readonly GridColumn<T>[], keys: readonly string[] | null | undefined): GridColumn<T>[] {
  if (!keys) return [...all];
  const byKey = new Map(all.map((c) => [c.key, c] as const));
  const seen = new Set<string>();
  const shown: GridColumn<T>[] = [];
  for (const key of keys) {
    const column = byKey.get(key);
    if (column && !seen.has(key)) {
      seen.add(key);
      shown.push(column);
    }
  }
  const missingRequired = all.filter((c) => c.required && !seen.has(c.key));
  return [...missingRequired, ...shown];
}

/** The keys after turning one column on or off. A required column cannot be turned off; turning one on appends it. */
export function toggleColumn<T>(all: readonly GridColumn<T>[], shownKeys: readonly string[], key: string): string[] {
  const column = all.find((c) => c.key === key);
  if (!column) return [...shownKeys];
  if (shownKeys.includes(key)) return column.required ? [...shownKeys] : shownKeys.filter((k) => k !== key);
  return [...shownKeys, key];
}

/** The keys after moving one shown column up (-1) or down (+1); at the end of the list nothing changes. */
export function moveColumn(shownKeys: readonly string[], key: string, delta: -1 | 1): string[] {
  const from = shownKeys.indexOf(key);
  const to = from + delta;
  if (from < 0 || to < 0 || to >= shownKeys.length) return [...shownKeys];
  const next = [...shownKeys];
  [next[from], next[to]] = [next[to], next[from]];
  return next;
}

export interface GridPosition {
  row: number;
  col: number;
}

/** Where an arrow, Home or End key moves the active cell: clamped to the grid, never wrapping. Ctrl+Home / Ctrl+End jump to the corners.
 * Returns the same position for any other key. */
export function moveActive(pos: GridPosition, key: string, ctrl: boolean, rows: number, cols: number): GridPosition {
  if (rows <= 0 || cols <= 0) return { row: 0, col: 0 };
  const clamp = (n: number, max: number) => Math.min(Math.max(n, 0), max - 1);
  switch (key) {
    case 'ArrowUp':
      return { row: clamp(pos.row - 1, rows), col: clamp(pos.col, cols) };
    case 'ArrowDown':
      return { row: clamp(pos.row + 1, rows), col: clamp(pos.col, cols) };
    case 'ArrowLeft':
      return { row: clamp(pos.row, rows), col: clamp(pos.col - 1, cols) };
    case 'ArrowRight':
      return { row: clamp(pos.row, rows), col: clamp(pos.col + 1, cols) };
    case 'Home':
      return ctrl ? { row: 0, col: 0 } : { row: clamp(pos.row, rows), col: 0 };
    case 'End':
      return ctrl ? { row: rows - 1, col: cols - 1 } : { row: clamp(pos.row, rows), col: cols - 1 };
    default:
      return { row: clamp(pos.row, rows), col: clamp(pos.col, cols) };
  }
}

export const NAVIGATION_KEYS: readonly string[] = ['ArrowUp', 'ArrowDown', 'ArrowLeft', 'ArrowRight', 'Home', 'End'];
