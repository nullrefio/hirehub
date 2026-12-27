import { Component, ElementRef, computed, inject, input, output, signal } from '@angular/core';
import { GridPosition, HeatCell, HeatGridInput, layoutHeatGrid, moveGridFocus } from '../heat-grid-model';

export interface HeatGridSelection {
  rowKey: string;
  columnKey: string;
  value: number;
}

/**
 * Chunk 55d: a hand-rolled heat grid (an HTML table, no chart library) of counts: rows by columns, each cell shaded by its size AND printing its number (shade is never the only cue), a legend naming the number range of each
 * shade, row and column totals. A real grid for the keyboard: one tab stop for the whole grid (roving tabindex), the arrow keys move between cells, Home/End/Ctrl+Home/Ctrl+End/PageUp/PageDown jump, Enter or Space activates.
 * Activating a non-empty cell emits {@link cellSelected}; an empty cell is focusable and announced as zero but does nothing (`aria-disabled`). The parent owns the one-sentence summary, the table alternative and what a click does.
 * Reusable: it knows nothing about jobs.
 */
@Component({
  selector: 'app-heat-grid',
  standalone: true,
  templateUrl: './heat-grid.html',
  styleUrl: './heat-grid.scss',
})
export class HeatGridComponent {
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  readonly grid = input.required<HeatGridInput>();
  /** The top-left header cell: what the rows are ("Specialty"). */
  readonly rowHeading = input('Row');
  /** Names the grid for assistive technology. */
  readonly gridLabel = input.required<string>();
  /** The total column's heading. */
  readonly totalHeading = input('Total');

  /** Chunk 63a: false for a grid that only shows counts. Its cells are then not buttons (nothing opens), but keep the arrow-key stops. */
  readonly interactive = input(true);

  readonly cellSelected = output<HeatGridSelection>();

  readonly layout = computed(() => layoutHeatGrid(this.grid()));

  /** The cell that holds the grid's single tab stop; follows focus. */
  private readonly active = signal<GridPosition>({ row: 0, col: 0 });

  readonly tabStop = computed<GridPosition>(() => {
    const { rows, columns } = this.layout();
    const at = this.active();
    return { row: Math.min(at.row, Math.max(0, rows.length - 1)), col: Math.min(at.col, Math.max(0, columns.length - 1)) };
  });

  isTabStop(cell: HeatCell): boolean {
    const stop = this.tabStop();
    return stop.row === cell.row && stop.col === cell.col;
  }

  onFocus(cell: HeatCell): void {
    this.active.set({ row: cell.row, col: cell.col });
  }

  onClick(cell: HeatCell): void {
    if (!cell.selectable || !this.interactive()) return;
    this.cellSelected.emit({ rowKey: cell.rowKey, columnKey: cell.columnKey, value: cell.value });
  }

  onKey(event: KeyboardEvent, cell: HeatCell): void {
    const { rows, columns } = this.layout();
    const next = moveGridFocus({ row: cell.row, col: cell.col }, event.key, event.ctrlKey || event.metaKey, rows.length, columns.length);
    if (!next) return;
    event.preventDefault();
    this.active.set(next);
    (this.host.nativeElement.querySelector(`[data-row="${next.row}"][data-col="${next.col}"]`) as HTMLElement | null)?.focus();
  }
}
