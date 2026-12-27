/**
 * Chunk 55d: the pure layout behind the heat grid (a table of counts shaded by size; no Angular, no DOM), so it is unit tested on its own. The component only lays out what these functions return.
 * Shade is never the only cue: every cell prints its number, and the legend names the number range of each shade.
 */

/** Shade steps above zero (zero is its own, unshaded step). */
export const HEAT_LEVELS = 5;

export interface HeatRowInput {
  key: string;
  label: string;
  /** The row's total, printed at its end. */
  total: number;
  /** A catch-all row ("No specialty"): drawn like the others but marked with a dashed rule. */
  catchAll?: boolean;
  /** Chunk 63a: the total is under the small-N minimum and withheld; it prints "<5" (see {@link HeatGridInput.withheldBelow}) instead of the number. */
  totalWithheld?: boolean;
  /** Chunk 66a: what the total prints instead of `total` (the diverging grid prints "7 / 0", bench over openings). */
  totalText?: string;
}

export interface HeatColumnInput {
  key: string;
  label: string;
  total: number;
  /** A catch-all column ("Unknown state"): marked with a dashed rule. */
  catchAll?: boolean;
  /** Chunk 63a: see {@link HeatRowInput.totalWithheld}. */
  totalWithheld?: boolean;
  /** Chunk 66a: see {@link HeatRowInput.totalText}. */
  totalText?: string;
}

/** Chunk 66a: the look of a cell in a diverging grid. Each tone has its own colour AND its own pattern (surplus: diagonal lines, unmet: dots, strong = denser), so colour is never the only cue. */
export type HeatTone = 'surplus' | 'surplus-strong' | 'unmet' | 'unmet-strong' | 'balanced' | 'neutral';

/** Chunk 66a: a sequential grid shades by size (the default); a diverging grid colours by tone and prints `text`. */
export type HeatScale = 'sequential' | 'diverging';

/** Chunk 66a: one line of a diverging grid's key. */
export interface HeatLegendItem {
  tone: HeatTone;
  /** The sample printed in the swatch ("+7"). */
  mark: string;
  text: string;
  /** A withheld sample (dashed, no tone). */
  withheld?: boolean;
}

export interface HeatCellInput {
  rowKey: string;
  columnKey: string;
  value: number;
  /** A second figure for the label only (jobs behind the openings). */
  secondary?: number;
  /** Chunk 63a: the count is under the small-N minimum and withheld. The cell prints "<5" and has no shade; `value` is ignored. */
  withheld?: boolean;
  /** Chunk 66a (diverging): the tone of the cell. Missing means neutral. */
  tone?: HeatTone;
  /** Chunk 66a: what the cell prints instead of `value` ("+7", "−3", "0", "<5"). A withheld cell still prints `withheldText` unless this is set. */
  text?: string;
  /** Chunk 66a: the label read out for the cell, instead of the generated "{row}, {column}: {n} {unit}". */
  ariaLabel?: string;
  /** Chunk 66a: whether the cell can be activated. Missing means `value > 0` (a withheld cell is then not selectable). */
  selectable?: boolean;
}

export interface HeatGridInput {
  rows: HeatRowInput[];
  columns: HeatColumnInput[];
  cells: HeatCellInput[];
  /** Words for a cell's label, singular then plural: ['open opening', 'open openings']. */
  unit: readonly [string, string];
  /** Words for the secondary figure, singular then plural: ['job', 'jobs']. */
  secondaryUnit?: readonly [string, string];
  /** Chunk 63a: the small-N minimum, for the words of a withheld cell and total ("<5"). Needed when anything is withheld. */
  withheldBelow?: number;
  /** Chunk 63a: the grand total to print, when it is not the sum of the row totals (withheld row totals do not carry a number). */
  grandTotal?: number;
  /** Chunk 66a: the grand total as text, when it is not one number ("12 / 9"). */
  grandTotalText?: string;
  /** Chunk 66a: 'diverging' colours by tone (see {@link HeatTone}) and ignores shade levels. Missing means sequential, so existing callers are unchanged. */
  scale?: HeatScale;
  /** Chunk 66a: the key of a diverging grid (the shade steps do not apply to it). */
  legendOverride?: HeatLegendItem[];
  /** Chunk 67c: a cell that is not in `cells` stays blank (it prints nothing and is not selectable) instead of drawing 0, and a cell with value 0 that IS in `cells` prints its 0. For a triangle such as retention cohorts. */
  blankMissing?: boolean;
  /** Chunk 67c: leave out the total column and the totals row (a grid whose cells are rates has no meaningful sum). */
  noTotals?: boolean;
}

export interface HeatCell {
  row: number;
  col: number;
  rowKey: string;
  columnKey: string;
  value: number;
  secondary: number;
  /** True when the count is withheld (small N). */
  withheld: boolean;
  /** What the cell prints: the number, or "<5" when withheld. */
  text: string;
  /** 0 for an empty or withheld cell, else 1..{@link HEAT_LEVELS}. */
  level: number;
  /** "Med/Surg, OR: 5 open openings in 2 jobs." */
  ariaLabel: string;
  /** Chunk 66a: the CSS modifier of the cell: `hg__cell--l3` for a shade, `hg__cell--surplus` for a tone. */
  cssClass: string;
  /** Chunk 66a: the tone of a diverging cell; 'neutral' otherwise. */
  tone: HeatTone;
  /** Chunk 67c: the cell is not in the input of a `blankMissing` grid; it prints nothing. */
  absent: boolean;
  /** Chunk 66a: whether the cell opens something when activated. */
  selectable: boolean;
}

export interface HeatLegendStep {
  level: number;
  from: number;
  to: number;
  /** "1", "2 to 4" */
  text: string;
}

export interface HeatGridLayout {
  rows: HeatRowInput[];
  columns: HeatColumnInput[];
  /** rows x columns, row-major. */
  cells: HeatCell[][];
  max: number;
  total: number;
  isEmpty: boolean;
  legend: HeatLegendStep[];
  /** What each row's and each column's total prints (a number, or "<5" when withheld). */
  rowTotals: string[];
  columnTotals: string[];
  /** True when at least one cell is withheld (the legend then explains "<5"). */
  hasWithheld: boolean;
  /** The text of "<5". */
  withheldText: string;
  /** Chunk 66a: the grand total as printed. */
  grandTotalText: string;
  scale: HeatScale;
  /** Chunk 66a: the key of a diverging grid. */
  legendItems: HeatLegendItem[];
  /** Chunk 67c: false for a `noTotals` grid. */
  showTotals: boolean;
}

/** 0 for an empty cell, else 1..HEAT_LEVELS in equal steps of the largest value. */
export function shadeLevel(value: number, max: number): number {
  if (!(value > 0) || !(max > 0)) return 0;
  return Math.min(HEAT_LEVELS, Math.max(1, Math.ceil((value * HEAT_LEVELS) / max)));
}

/** The numbers each shade stands for. A shade no whole number falls into (a small maximum) is left out. */
export function legendSteps(max: number): HeatLegendStep[] {
  if (!(max > 0)) return [];
  const steps: HeatLegendStep[] = [];
  for (let level = 1; level <= HEAT_LEVELS; level++) {
    const from = Math.floor(((level - 1) * max) / HEAT_LEVELS) + 1;
    const to = Math.floor((level * max) / HEAT_LEVELS);
    if (from > to) continue;
    steps.push({ level, from, to, text: from === to ? String(from) : `${from} to ${to}` });
  }
  return steps;
}

function countText(count: number, unit: readonly [string, string]): string {
  return `${count} ${count === 1 ? unit[0] : unit[1]}`;
}

export function layoutHeatGrid(input: HeatGridInput): HeatGridLayout {
  const byKey = new Map<string, HeatCellInput>();
  for (const cell of input.cells) {
    if (input.blankMissing || cell.withheld || cell.value > 0) byKey.set(`${cell.rowKey}\u0000${cell.columnKey}`, cell);
  }

  const withheldText = `<${input.withheldBelow ?? 5}`;
  const diverging = input.scale === 'diverging';
  const max = Math.max(0, ...input.cells.filter((c) => !c.withheld).map((c) => c.value));
  const cells = input.rows.map((row, r) =>
    input.columns.map((column, c): HeatCell => {
      const found = byKey.get(`${row.key}\u0000${column.key}`);
      const absent = input.blankMissing === true && !found;
      const withheld = found?.withheld === true;
      const value = withheld ? 0 : (found?.value ?? 0);
      const secondary = found?.secondary ?? 0;
      const tail = input.secondaryUnit && value > 0 ? ` in ${countText(secondary, input.secondaryUnit)}` : '';
      const level = diverging ? 0 : shadeLevel(value, max);
      const tone: HeatTone = diverging ? (found?.tone ?? 'neutral') : 'neutral';
      return {
        row: r,
        col: c,
        rowKey: row.key,
        columnKey: column.key,
        value,
        secondary,
        withheld,
        absent,
        text: absent ? '' : (found?.text ?? (withheld ? withheldText : String(value))),
        level,
        ariaLabel:
          found?.ariaLabel ??
          (absent
            ? `${row.label}, ${column.label}: no figure.`
            : withheld
            ? `${row.label}, ${column.label}: fewer than ${input.withheldBelow ?? 5} ${input.unit[1]}, the count is withheld.`
            : `${row.label}, ${column.label}: ${countText(value, input.unit)}${tail}.`),
        cssClass: diverging ? `hg__cell--${tone}` : `hg__cell--l${level}`,
        tone,
        selectable: absent ? false : (found?.selectable ?? value > 0),
      };
    }),
  );

  return {
    rows: input.rows,
    columns: input.columns,
    cells,
    max,
    total: input.grandTotal ?? input.rows.reduce((sum, r) => sum + r.total, 0),
    grandTotalText: input.grandTotalText ?? String(input.grandTotal ?? input.rows.reduce((sum, r) => sum + r.total, 0)),
    scale: diverging ? 'diverging' : 'sequential',
    legendItems: diverging ? (input.legendOverride ?? []) : [],
    showTotals: input.noTotals !== true,
    isEmpty: input.rows.length === 0 || input.columns.length === 0 || (input.blankMissing ? input.cells.length === 0 : max === 0 && !input.cells.some((c) => c.withheld)),
    legend: diverging ? [] : legendSteps(max),
    rowTotals: input.rows.map((r) => r.totalText ?? (r.totalWithheld ? withheldText : String(r.total))),
    columnTotals: input.columns.map((c) => c.totalText ?? (c.totalWithheld ? withheldText : String(c.total))),
    hasWithheld: input.cells.some((c) => c.withheld),
    withheldText,
  };
}

export interface GridPosition {
  row: number;
  col: number;
}

/**
 * Where a key press moves the focus in a grid of rows x cols cells (the WAI-ARIA grid pattern): arrows move one cell and stop at the edges, Home and End go to the first and last cell of the row, Ctrl+Home and Ctrl+End to the first and
 * last cell of the grid, PageUp and PageDown to the first and last row of the column. Null for any other key.
 */
export function moveGridFocus(from: GridPosition, key: string, ctrl: boolean, rows: number, cols: number): GridPosition | null {
  if (rows <= 0 || cols <= 0) return null;
  const lastRow = rows - 1;
  const lastCol = cols - 1;
  const clamp = (position: GridPosition): GridPosition => ({ row: Math.min(lastRow, Math.max(0, position.row)), col: Math.min(lastCol, Math.max(0, position.col)) });

  switch (key) {
    case 'ArrowRight':
      return clamp({ row: from.row, col: from.col + 1 });
    case 'ArrowLeft':
      return clamp({ row: from.row, col: from.col - 1 });
    case 'ArrowDown':
      return clamp({ row: from.row + 1, col: from.col });
    case 'ArrowUp':
      return clamp({ row: from.row - 1, col: from.col });
    case 'Home':
      return ctrl ? { row: 0, col: 0 } : { row: from.row, col: 0 };
    case 'End':
      return ctrl ? { row: lastRow, col: lastCol } : { row: from.row, col: lastCol };
    case 'PageUp':
      return { row: 0, col: from.col };
    case 'PageDown':
      return { row: lastRow, col: from.col };
    default:
      return null;
  }
}
