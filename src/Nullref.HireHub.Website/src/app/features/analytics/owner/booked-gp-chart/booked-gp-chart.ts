import { Component, computed, input, signal } from '@angular/core';
import { BookedGpChart, OWNER_WIDTH, nearestWeekIndex } from '../owner-model';

let nextChartId = 0;

/**
 * Chunk 64a: the "Revenue on the books" chart, a hand-rolled SVG (no chart library): weekly gross profit as stacked areas, Contracted (solid fill) with Upside (hatched fill) on top, and the Expected line
 * (dashed). Never colour alone: the two areas differ in fill texture, the line is dashed, and the legend names all three in words. The plot is one tab stop; the left and right arrow keys (Home, End, Escape)
 * move a week cursor and an `aria-live` readout says what that week holds (the openings-flow chart pattern); the pointer does the same. The parent owns the data table, the CSV and the summary sentence.
 */
@Component({
  selector: 'app-booked-gp-chart',
  standalone: true,
  templateUrl: './booked-gp-chart.html',
  styleUrl: './booked-gp-chart.scss',
})
export class BookedGpChartComponent {
  readonly chart = input.required<BookedGpChart>();
  readonly chartTitle = input('Gross profit on the books, by week');
  readonly summary = input.required<string>();

  readonly uid = `bgc-${nextChartId++}`;
  readonly activeIndex = signal<number | null>(null);

  readonly active = computed(() => {
    const index = this.activeIndex();
    const points = this.chart().points;
    return index !== null && index < points.length ? points[index] : null;
  });
  readonly readout = computed(() => this.active()?.readout ?? 'Use the left and right arrow keys, or point at the chart, to read a week.');

  onPointer(event: PointerEvent): void {
    const svg = (event.currentTarget as Element).closest('svg');
    if (!svg) return;
    const box = svg.getBoundingClientRect();
    if (box.width <= 0) return;
    this.activeIndex.set(nearestWeekIndex(((event.clientX - box.left) / box.width) * OWNER_WIDTH, this.chart().points.length));
  }

  onKey(event: KeyboardEvent): void {
    const count = this.chart().points.length;
    if (count === 0) return;
    const current = this.activeIndex();
    const next =
      event.key === 'ArrowRight'
        ? Math.min(count - 1, (current ?? -1) + 1)
        : event.key === 'ArrowLeft'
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
