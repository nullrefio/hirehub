import { CdkTableModule } from '@angular/cdk/table';
import { NgTemplateOutlet } from '@angular/common';
import {
  Component,
  Directive,
  ElementRef,
  TemplateRef,
  computed,
  contentChildren,
  effect,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import {
  GridAccent,
  GridCellEdit,
  GridColumn,
  GridPosition,
  GridSort,
  NAVIGATION_KEYS,
  ariaSortFor,
  moveActive,
  moveColumn,
  nextSort,
  resolveColumns,
  toggleColumn,
} from './data-grid.model';

/** Marks an `<ng-template>` as the display of one column's cells: `<ng-template appGridCell="stage" let-row let-column="column">`. */
@Directive({ selector: 'ng-template[appGridCell]', standalone: true })
export class GridCellDirective {
  readonly key = input.required<string>({ alias: 'appGridCell' });
  readonly template = inject<TemplateRef<unknown>>(TemplateRef);
}

/** The column the select checkboxes live in. Not a data column, so it never appears in the chooser. */
export const SELECT_COLUMN = '__select';

interface EditState {
  rowId: string;
  key: string;
  draft: string;
}

/**
 * The shared data grid (Chunk 59a), on `@angular/cdk/table`: a sticky header, sortable columns, a column chooser, keyboard navigation and inline editors.
 * It is presentational and generic: the host owns the rows, the sort and the visible columns, and reacts to the outputs.
 *
 * Keyboard (roving tabindex, one cell in the tab order): arrows, Home and End move; Ctrl+Home / Ctrl+End jump to the corners; Enter or F2 edits the cell
 * (or opens the row when the cell is read-only); Escape cancels an edit; Space ticks the row's checkbox. In an editor Enter saves and Escape cancels.
 */
@Component({
  selector: 'app-data-grid',
  standalone: true,
  imports: [CdkTableModule, NgTemplateOutlet],
  templateUrl: './data-grid.html',
  styleUrl: './data-grid.scss',
})
export class DataGridComponent<T> {
  readonly columns = input.required<readonly GridColumn<T>[]>();
  readonly rows = input.required<readonly T[]>();
  readonly rowId = input.required<(row: T) => string>();
  /** The shown columns in order (keys); null = all of them. */
  readonly visibleKeys = input<readonly string[] | null>(null);
  /** Columns the chooser's "Reset" restores. */
  readonly defaultKeys = input<readonly string[] | null>(null);
  readonly sort = input<GridSort | null>(null);
  readonly selectable = input(false);
  readonly selectedIds = input<ReadonlySet<string>>(new Set());
  readonly rowAccent = input<((row: T) => GridAccent | null) | null>(null);
  readonly loading = input(false);
  readonly caption = input('Data grid');
  readonly emptyText = input('Nothing to show.');

  readonly sortChange = output<GridSort | null>();
  readonly selectionChange = output<string>();
  /** The whole page was ticked or unticked with the header checkbox. */
  readonly selectAllChange = output<boolean>();
  readonly visibleKeysChange = output<string[]>();
  readonly cellEdit = output<GridCellEdit<T>>();
  readonly rowActivate = output<T>();

  protected readonly cellTemplates = contentChildren(GridCellDirective);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  readonly shown = computed(() => resolveColumns(this.columns(), this.visibleKeys()));
  protected readonly shownKeys = computed(() => this.shown().map((c) => c.key));
  /** Every column key the table renders, the checkbox column first. */
  protected readonly tableKeys = computed(() => (this.selectable() ? [SELECT_COLUMN, ...this.shownKeys()] : this.shownKeys()));
  protected readonly selectColumn = SELECT_COLUMN;

  protected readonly active = signal<GridPosition>({ row: 0, col: 0 });
  protected readonly editing = signal<EditState | null>(null);
  protected readonly chooserOpen = signal(false);
  /** What a screen reader hears after a chooser or sort change. */
  protected readonly announcement = signal('');

  /** The columns not shown, in their own order (the chooser lists them after the shown ones). */
  protected readonly hiddenColumns = computed(() => this.columns().filter((c) => !this.shownKeys().includes(c.key)));
  protected readonly allSelected = computed(() => {
    const rows = this.rows();
    return rows.length > 0 && rows.every((r) => this.selectedIds().has(this.rowId()(r)));
  });
  protected readonly someSelected = computed(() => !this.allSelected() && this.rows().some((r) => this.selectedIds().has(this.rowId()(r))));

  constructor() {
    // Rows or columns changed under the cursor: keep it on a cell that exists, and drop an edit whose row went away.
    effect(() => {
      const rows = this.rows().length;
      const cols = this.tableKeys().length;
      const edit = this.editing();
      const ids = new Set(this.rows().map((r) => this.rowId()(r)));
      if (edit && !ids.has(edit.rowId)) this.editing.set(null);
      this.active.update((p) => ({ row: Math.min(p.row, Math.max(rows - 1, 0)), col: Math.min(p.col, Math.max(cols - 1, 0)) }));
    });
  }

  protected readonly trackRow = (_index: number, row: T): string => this.rowId()(row);

  protected templateFor(key: string): TemplateRef<unknown> | null {
    return this.cellTemplates().find((c) => c.key() === key)?.template ?? null;
  }

  protected cellContext(row: T, column: GridColumn<T>) {
    return { $implicit: row, column };
  }

  protected accentFor(row: T): GridAccent | null {
    return this.rowAccent()?.(row) ?? null;
  }

  protected isSelected(row: T): boolean {
    return this.selectedIds().has(this.rowId()(row));
  }

  protected ariaSort(key: string): 'ascending' | 'descending' | 'none' {
    return ariaSortFor(this.sort(), key);
  }

  protected sortGlyph(key: string): string {
    const s = this.sort();
    return s && s.key === key ? (s.direction === 'asc' ? '▲' : '▼') : '';
  }

  protected onSort(column: GridColumn<T>): void {
    const next = nextSort(this.sort(), column.key);
    this.sortChange.emit(next);
    this.announcement.set(
      next ? `Sorted by ${column.label}, ${next.direction === 'asc' ? 'ascending' : 'descending'}.` : 'Back to the default order.',
    );
  }

  // --- Cursor ---

  protected tabIndexFor(rowIndex: number, colIndex: number): number {
    const a = this.active();
    return a.row === rowIndex && a.col === colIndex ? 0 : -1;
  }

  protected isEditing(row: T, column: GridColumn<T>): boolean {
    const e = this.editing();
    return !!e && e.rowId === this.rowId()(row) && e.key === column.key;
  }

  protected canEdit(row: T, column: GridColumn<T>): boolean {
    return !!column.editor && column.editor !== 'none' && (column.editable ? column.editable(row) : true);
  }

  protected onCellFocus(rowIndex: number, colIndex: number): void {
    const a = this.active();
    if (a.row !== rowIndex || a.col !== colIndex) this.active.set({ row: rowIndex, col: colIndex });
  }

  private focusCell(pos: GridPosition): void {
    this.active.set(pos);
    // Wait for the roving tabindex to render before moving real focus.
    queueMicrotask(() => {
      const cell = this.host.nativeElement.querySelector<HTMLElement>(`[data-r="${pos.row}"][data-c="${pos.col}"]`);
      cell?.focus();
    });
  }

  protected onCellKeydown(event: KeyboardEvent, row: T, rowIndex: number, colIndex: number): void {
    if (this.editing()) return; // the editor handles its own keys
    const target = event.target as HTMLElement;
    // A key meant for a control inside the cell (the candidate link, the checkbox, a button) keeps its own meaning, except for movement.
    const onCell = target.hasAttribute('data-r');
    if (NAVIGATION_KEYS.includes(event.key)) {
      event.preventDefault();
      this.focusCell(moveActive({ row: rowIndex, col: colIndex }, event.key, event.ctrlKey || event.metaKey, this.rows().length, this.tableKeys().length));
      return;
    }
    const key = this.tableKeys()[colIndex];
    if (event.key === ' ' && this.selectable() && (onCell || target.tagName === 'A')) {
      event.preventDefault();
      this.selectionChange.emit(this.rowId()(row));
      return;
    }
    if ((event.key === 'Enter' || event.key === 'F2') && onCell) {
      const column = this.shown().find((c) => c.key === key);
      event.preventDefault();
      if (column && this.canEdit(row, column)) this.startEdit(row, column);
      else this.rowActivate.emit(row);
    }
  }

  // --- Editing ---

  protected startEdit(row: T, column: GridColumn<T>): void {
    if (!this.canEdit(row, column)) return;
    this.editing.set({ rowId: this.rowId()(row), key: column.key, draft: (column.editValue ?? column.value)(row) });
    queueMicrotask(() => this.host.nativeElement.querySelector<HTMLElement>('.data-grid__editor')?.focus());
  }

  protected onDraft(value: string): void {
    this.editing.update((e) => (e ? { ...e, draft: value } : e));
  }

  protected draft(): string {
    return this.editing()?.draft ?? '';
  }

  protected commit(row: T, column: GridColumn<T>, rowIndex: number, colIndex: number, value?: string): void {
    const edit = this.editing();
    if (!edit) return;
    const next = (value ?? edit.draft).trim();
    this.editing.set(null);
    // A select's draft is the shown label, its value the option's: a change event means the choice changed.
    if (column.editor === 'select' || next !== (column.editValue ?? column.value)(row).trim()) this.cellEdit.emit({ row, column, value: next });
    this.focusCell({ row: rowIndex, col: colIndex });
  }

  protected cancel(rowIndex: number, colIndex: number): void {
    this.editing.set(null);
    this.focusCell({ row: rowIndex, col: colIndex });
  }

  protected onEditorKeydown(event: KeyboardEvent, row: T, column: GridColumn<T>, rowIndex: number, colIndex: number): void {
    event.stopPropagation();
    if (event.key === 'Escape') {
      event.preventDefault();
      this.cancel(rowIndex, colIndex);
    } else if (event.key === 'Enter' && column.editor !== 'select') {
      event.preventDefault();
      this.commit(row, column, rowIndex, colIndex, (event.target as HTMLInputElement).value);
    }
  }

  protected onEditorBlur(row: T, column: GridColumn<T>, rowIndex: number, colIndex: number, event: FocusEvent): void {
    if (!this.editing()) return; // already committed or cancelled by a key
    // Leaving a text editor keeps what was typed (a select commits on change, so a blur there is a plain leave).
    if (column.editor === 'select') this.editing.set(null);
    else this.commit(row, column, rowIndex, colIndex, (event.target as HTMLInputElement).value);
  }

  protected onSelectChange(row: T, column: GridColumn<T>, rowIndex: number, colIndex: number, event: Event): void {
    this.commit(row, column, rowIndex, colIndex, (event.target as HTMLSelectElement).value);
  }

  protected inputType(column: GridColumn<T>): string {
    return column.editor === 'number' ? 'number' : column.editor === 'date' ? 'date' : 'text';
  }

  // --- Column chooser ---

  protected toggleChooser(): void {
    this.chooserOpen.update((o) => !o);
  }

  protected isShown(key: string): boolean {
    return this.shownKeys().includes(key);
  }

  protected onToggleColumn(column: GridColumn<T>): void {
    const next = toggleColumn(this.columns(), this.shownKeys(), column.key);
    this.visibleKeysChange.emit(next);
    this.announcement.set(`${column.label} ${next.includes(column.key) ? 'shown' : 'hidden'}.`);
  }

  protected onMoveColumn(column: GridColumn<T>, delta: -1 | 1): void {
    const next = moveColumn(this.shownKeys(), column.key, delta);
    this.visibleKeysChange.emit(next);
    this.announcement.set(`${column.label} moved to position ${next.indexOf(column.key) + 1} of ${next.length}.`);
  }

  protected resetColumns(): void {
    const defaults = this.defaultKeys();
    if (defaults) this.visibleKeysChange.emit([...defaults]);
  }

  protected shownIndex(key: string): number {
    return this.shownKeys().indexOf(key);
  }
}
