import { ClientScorecardFigureConstants as F } from '../../../api/models/client-scorecard-figure-constants';
import { ClientScorecardListModel } from '../../../api/models/client-scorecard-list-model';
import { ClientScorecardModel } from '../../../api/models/client-scorecard-model';
import { figureOf, figureValueText } from '../client-scorecard/client-scorecard-model';

/**
 * Chunk 65a: the pure part of the "Scorecards" view of the client list: the columns, the sort and the cell words. The list is loaded once per range and sorted in the browser. A withheld or empty value sorts
 * last whichever way the column is sorted, and the "No client" row (work on jobs without a client) stays last. No Angular, no DOM.
 */

export type ScorecardSortColumn = 'name' | 'submittalCount' | 'startCount' | F;
export type SortDirection = 'asc' | 'desc';

export interface ScorecardColumn {
  key: ScorecardSortColumn;
  label: string;
  /** The rule behind the figure, shown as the header tooltip. */
  description: string;
  numeric: boolean;
  /** A figure column (has N and can be withheld) as opposed to a count. */
  figure: F | null;
}

/** Name, the two counts, then the server's figures in its order (money figures only with ViewRates). */
export function buildColumns(list: ClientScorecardListModel): ScorecardColumn[] {
  const figures = list.agency.figures.filter((f) => list.canViewRates || !f.isMoney);
  return [
    { key: 'name', label: 'Client', description: 'The client. Click the name to open its page.', numeric: false, figure: null },
    { key: 'submittalCount', label: 'Submittals', description: 'Submittals to this client in the range.', numeric: true, figure: null },
    { key: 'startCount', label: 'Starts', description: 'Placements that started in the range.', numeric: true, figure: null },
    ...figures.map((f) => ({ key: f.figure, label: f.name, description: f.description, numeric: true, figure: f.figure })),
  ];
}

/** The number a column sorts on; null for a value that is withheld, missing or not applicable. */
export function sortValue(row: ClientScorecardModel, column: ScorecardSortColumn): number | string | null {
  switch (column) {
    case 'name':
      return row.name;
    case 'submittalCount':
      return row.submittalCount;
    case 'startCount':
      return row.startCount;
    default: {
      const f = figureOf(row, column);
      return !f || f.isSuppressed || f.value === null || f.value === undefined ? null : f.value;
    }
  }
}

/**
 * A new array sorted by `column`. Rows with no value for a figure column go after the others in both directions (ties by name); the No-client row is always last.
 * `null` column keeps the server's order.
 */
export function sortRows(rows: readonly ClientScorecardModel[], column: ScorecardSortColumn | null, direction: SortDirection): ClientScorecardModel[] {
  const named = rows.filter((r) => !r.isUnassigned);
  const unassigned = rows.filter((r) => r.isUnassigned);
  if (column === null) return [...named, ...unassigned];
  const sign = direction === 'asc' ? 1 : -1;
  const byName = (a: ClientScorecardModel, b: ClientScorecardModel) => a.name.localeCompare(b.name);
  const sorted = [...named].sort((a, b) => {
    const x = sortValue(a, column);
    const y = sortValue(b, column);
    if (x === null && y === null) return byName(a, b);
    if (x === null) return 1;
    if (y === null) return -1;
    const cmp = typeof x === 'string' || typeof y === 'string' ? String(x).localeCompare(String(y)) : x - y;
    return cmp === 0 ? byName(a, b) : cmp * sign;
  });
  return [...sorted, ...unassigned];
}

/** What a header click does: a new column starts at its natural direction (name A to Z, numbers largest first); the same column flips. */
export function nextSort(current: { column: ScorecardSortColumn; direction: SortDirection } | null, column: ScorecardSortColumn): { column: ScorecardSortColumn; direction: SortDirection } {
  if (current && current.column === column) return { column, direction: current.direction === 'asc' ? 'desc' : 'asc' };
  return { column, direction: column === 'name' ? 'asc' : 'desc' };
}

/** The value for `aria-sort` on a header. */
export function ariaSort(current: { column: ScorecardSortColumn; direction: SortDirection } | null, column: ScorecardSortColumn): 'ascending' | 'descending' | 'none' {
  if (!current || current.column !== column) return 'none';
  return current.direction === 'asc' ? 'ascending' : 'descending';
}

export interface ScorecardCell {
  text: string;
  /** N behind a figure; null for a count column. */
  n: number | null;
  suppressed: boolean;
}

export function cellOf(row: ClientScorecardModel, column: ScorecardColumn, minimum: number): ScorecardCell {
  if (column.key === 'name') return { text: row.name, n: null, suppressed: false };
  if (column.key === 'submittalCount') return { text: String(row.submittalCount), n: null, suppressed: false };
  if (column.key === 'startCount') return { text: String(row.startCount), n: null, suppressed: false };
  const f = figureOf(row, column.key);
  if (!f) return { text: '—', n: null, suppressed: false };
  return { text: figureValueText(f, minimum), n: f.sampleSize, suppressed: f.isSuppressed };
}

/** One sentence under the table (the 52f pattern): how many clients, the sort, and what the agency row is. */
export function describeScorecards(list: ClientScorecardListModel, sort: { column: ScorecardSortColumn; direction: SortDirection } | null, columns: readonly ScorecardColumn[]): string {
  const clients = list.clients.filter((c) => !c.isUnassigned).length;
  const head = `${clients} ${clients === 1 ? 'client' : 'clients'}, each against the agency row at the end`;
  if (!sort) return `${head}.`;
  const label = columns.find((c) => c.key === sort.column)?.label ?? 'name';
  return `${head}; sorted by ${label.toLowerCase()}, ${sort.direction === 'asc' ? 'lowest first' : 'highest first'}, with withheld values last.`;
}
