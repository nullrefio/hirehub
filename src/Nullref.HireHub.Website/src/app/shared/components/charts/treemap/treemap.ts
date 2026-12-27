import { Component, computed, input, output, signal } from '@angular/core';
import { TreemapCell, TreemapLayout } from '../treemap-model';

let nextChartId = 0;

/**
 * Chunk 65b: a two-level treemap, hand-rolled SVG. Client blocks are framed and headed with their name, the cells inside are their facilities; folded "Other" nodes are hatched, so a node is never told by colour alone
 * and every cell that has room carries its name in words. The picture is one tab stop: the arrow keys, Home, End and Escape move a cursor over the cells (a client, then its facilities, in reading order) and an
 * `aria-live` readout says what is under it; Enter fires `opened` with the cell's page. The parent owns the summary, the callout, the data table and the CSV.
 */
@Component({
  selector: 'app-treemap',
  standalone: true,
  templateUrl: './treemap.html',
  styleUrl: './treemap.scss',
})
export class TreemapComponent {
  readonly layout = input.required<TreemapLayout>();
  readonly chartTitle = input('Treemap');
  readonly summary = input.required<string>();
  readonly emptyText = input('Nothing to show.');
  readonly opened = output<string>();

  readonly uid = `tm-${nextChartId++}`;
  readonly activeIndex = signal<number | null>(null);

  readonly active = computed<TreemapCell | null>(() => {
    const i = this.activeIndex();
    const cells = this.layout().cells;
    return i !== null && i < cells.length ? cells[i] : null;
  });
  readonly readout = computed(() => this.active()?.readout ?? 'Use the arrow keys, or point at the picture, to read a block.');

  /** The innermost cell under the pointer (a facility before its client's frame). */
  onPointer(event: PointerEvent): void {
    const svg = (event.currentTarget as Element).closest('svg');
    if (!svg) return;
    const box = svg.getBoundingClientRect();
    if (box.width <= 0 || box.height <= 0) return;
    const layout = this.layout();
    const x = ((event.clientX - box.left) / box.width) * layout.width;
    const y = ((event.clientY - box.top) / box.height) * layout.height;
    const hit = [...layout.cells].reverse().find((c) => x >= c.x && x <= c.x + c.w && y >= c.y && y <= c.y + c.h);
    if (hit) this.activeIndex.set(hit.index);
  }

  onKey(event: KeyboardEvent): void {
    const count = this.layout().cells.length;
    if (count === 0) return;
    const current = this.activeIndex();
    if (event.key === 'Enter') {
      const href = this.active()?.href;
      if (href) {
        event.preventDefault();
        this.opened.emit(href);
      }
      return;
    }
    const next =
      event.key === 'ArrowRight' || event.key === 'ArrowDown'
        ? Math.min(count - 1, (current ?? -1) + 1)
        : event.key === 'ArrowLeft' || event.key === 'ArrowUp'
          ? Math.max(0, (current ?? count) - 1)
          : event.key === 'Home'
            ? 0
            : event.key === 'End'
              ? count - 1
              : event.key === 'Escape'
                ? null
                : undefined;
    if (next === undefined) return;
    event.preventDefault();
    this.activeIndex.set(next);
  }
}
