import { SaveSourceSpendModel } from '../../../api/models/save-source-spend-model';
import { SourceSpendCellModel } from '../../../api/models/source-spend-cell-model';
import { SourceSpendGridModel } from '../../../api/models/source-spend-grid-model';
import { GridColumn } from '../../../shared/components/data-grid/data-grid.model';

/**
 * Chunk 69: the pure part of Admin > Source Spend: the month window, the grid rows and columns, and the parsing of a typed amount. No Angular, no DOM.
 * The server owns every rule (source key matching, Manual refused, 0 to 10,000,000 with two decimals); this only stops obvious typos before a round trip.
 */

export const WINDOW_MONTHS = 6;
export const MAX_AMOUNT = 10_000_000;
export const MAX_SOURCE_LENGTH = 100;
/** The one name that cannot hold spend: applications a recruiter added themselves. */
export const MANUAL_SOURCE = 'manual';
export const MONTH_COLUMN_PREFIX = 'm:';

export interface SpendRow {
  /** The server's source key, or `source:{lower-cased name}` for a source added on this page. */
  key: string;
  name: string;
  isIntegrationClient: boolean;
  integrationClientId: string | null;
  /** The cells by month (first-of-month day). */
  cells: Record<string, SourceSpendCellModel>;
  total: number | null;
  /** Added on this page and not yet saved with any spend. */
  added: boolean;
}

const pad = (n: number) => String(n).padStart(2, '0');

/** The first day of the month of `iso`. */
export function firstOfMonth(iso: string): string {
  return `${iso.slice(0, 7)}-01`;
}

/** `count` consecutive first-of-month days from `start`. */
export function monthsFrom(start: string, count = WINDOW_MONTHS): string[] {
  const [y, m] = start.split('-').map(Number);
  return Array.from({ length: count }, (_, i) => {
    const d = new Date(Date.UTC(y, m - 1 + i, 1));
    return `${d.getUTCFullYear()}-${pad(d.getUTCMonth() + 1)}-01`;
  });
}

function addMonths(month: string, delta: number): string {
  const [y, m] = month.split('-').map(Number);
  const d = new Date(Date.UTC(y, m - 1 + delta, 1));
  return `${d.getUTCFullYear()}-${pad(d.getUTCMonth() + 1)}-01`;
}

/** The first month of the window of six months that ends with the month of `today`. */
export function defaultWindowStart(today: string): string {
  return addMonths(firstOfMonth(today), -(WINDOW_MONTHS - 1));
}

/** The start of the previous (-1) or next (+1) window. */
export function shiftWindow(start: string, direction: -1 | 1): string {
  return addMonths(start, direction * WINDOW_MONTHS);
}

/** "Oct 2026" for a first-of-month day. */
export function monthLabel(month: string): string {
  const [y, m] = month.split('-').map(Number);
  return new Date(Date.UTC(y, m - 1, 1)).toLocaleDateString('en-US', { month: 'short', year: 'numeric', timeZone: 'UTC' });
}

/** "$1,200" or "$12.50"; a dash for nothing. */
export function spendText(value: number | null | undefined, currency?: string | null): string {
  if (value === null || value === undefined) return '—';
  const whole = Math.abs(value - Math.round(value)) < 0.005;
  const code = currency && /^[A-Za-z]{3}$/.test(currency) ? currency.toUpperCase() : 'USD';
  try {
    return new Intl.NumberFormat('en-US', { style: 'currency', currency: code, minimumFractionDigits: whole ? 0 : 2, maximumFractionDigits: 2 }).format(value);
  } catch {
    return `$${value.toFixed(whole ? 0 : 2)}`;
  }
}

/** The sum of the cells' amounts; null when there are none or they are in more than one currency (the server does the same). */
export function totalOf(cells: Record<string, SourceSpendCellModel>): number | null {
  const filled = Object.values(cells).filter((c) => c.amount !== null && c.amount !== undefined);
  if (filled.length === 0) return null;
  const currencies = new Set(filled.map((c) => (c.currency ?? '').toUpperCase()));
  if (currencies.size > 1) return null;
  return Math.round(filled.reduce((sum, c) => sum + (c.amount as number), 0) * 100) / 100;
}

export function toRows(grid: SourceSpendGridModel): SpendRow[] {
  return grid.sources.map((s) => ({
    key: s.sourceKey,
    name: s.name,
    isIntegrationClient: s.isIntegrationClient,
    integrationClientId: s.integrationClientId ?? null,
    cells: Object.fromEntries(s.cells.map((c) => [c.month, c])),
    total: s.total ?? null,
    added: false,
  }));
}

/** The key a source typed on the page gets until the server gives it one: the same lower-cased, trimmed text the server matches on. */
export function localKey(name: string): string {
  return `source:${name.trim().toLowerCase()}`;
}

/** null when `name` may be added as a row, otherwise the sentence to show. */
export function validateSourceName(name: string, existing: readonly SpendRow[]): string | null {
  const trimmed = name.trim();
  if (!trimmed) return 'Type the name of a source.';
  if (trimmed.length > MAX_SOURCE_LENGTH) return `A source name is at most ${MAX_SOURCE_LENGTH} characters.`;
  if (trimmed.toLowerCase() === MANUAL_SOURCE) return 'Manual is for applications a recruiter added by hand, and cannot have spend.';
  if (existing.some((r) => r.key === localKey(trimmed) || r.name.toLowerCase() === trimmed.toLowerCase())) return `${trimmed} is already in the grid.`;
  return null;
}

export type ParsedAmount = { ok: true; amount: number | null } | { ok: false; error: string };

/** "1,200" / "$1200.50" -> 1200.5; blank -> null (delete the cell); anything else is an error sentence. */
export function parseAmount(text: string): ParsedAmount {
  const cleaned = text.trim().replace(/[$,\s]/g, '');
  if (cleaned === '') return { ok: true, amount: null };
  if (!/^-?\d+(\.\d+)?$/.test(cleaned)) return { ok: false, error: 'Enter an amount in dollars, such as 1200 or 1200.50.' };
  const value = Number(cleaned);
  if (value < 0) return { ok: false, error: 'Spend cannot be negative. Clear the cell to remove it.' };
  if (value > MAX_AMOUNT) return { ok: false, error: `Spend is at most ${MAX_AMOUNT.toLocaleString('en-US')} a month.` };
  if (Math.abs(value * 100 - Math.round(value * 100)) > 1e-6) return { ok: false, error: 'Use at most two decimal places.' };
  return { ok: true, amount: Math.round(value * 100) / 100 };
}

/** The editor seed for a cell: the plain number ("1200"), because a number input cannot hold "$1,200". */
export function cellEditorText(cell: SourceSpendCellModel | undefined): string {
  return cell && cell.amount !== null && cell.amount !== undefined ? String(cell.amount) : '';
}

/**
 * The grid's columns: the source name (required, read-only), one number column per month, and a read-only total. Cells are editable only when `canEdit` (ManageSourceSpend and ViewRates).
 * `value` is the formatted money shown (and read out); `editValue` is the plain number the editor opens with.
 */
export function columnsFor(months: readonly string[], canEdit: boolean): GridColumn<SpendRow>[] {
  return [
    { key: 'source', label: 'Source', required: true, width: '12rem', value: (r) => r.name },
    ...months.map<GridColumn<SpendRow>>((month) => ({
      key: MONTH_COLUMN_PREFIX + month,
      label: monthLabel(month),
      editor: 'number',
      editable: () => canEdit,
      width: '6.5rem',
      value: (r) => spendText(r.cells[month]?.amount, r.cells[month]?.currency),
      editValue: (r) => cellEditorText(r.cells[month]),
    })),
    { key: 'total', label: 'Total', width: '7rem', value: (r) => spendText(r.total) },
  ];
}

/** The month a column key stands for, or null for the Source and Total columns. */
export function monthOfColumn(key: string): string | null {
  return key.startsWith(MONTH_COLUMN_PREFIX) ? key.slice(MONTH_COLUMN_PREFIX.length) : null;
}

/** The PUT body for one cell of a row. */
export function saveBody(row: SpendRow, month: string, amount: number | null, currency: string, note: string | null): SaveSourceSpendModel {
  return {
    ...(row.integrationClientId ? { integrationClientId: row.integrationClientId } : { source: row.name }),
    month,
    amount,
    currency,
    note: note || null,
  };
}
