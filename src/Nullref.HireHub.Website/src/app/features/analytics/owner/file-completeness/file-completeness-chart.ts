import { Component, computed, input, signal } from '@angular/core';
import { FILE_CHART, FileChart, nearestMonthIndex } from './file-completeness-model';

let nextChartId = 0;

/**
 * Chunk 70: the 12-month trend of the personnel-file completeness rate, a hand-rolled SVG line chart (no chart library). Travel is a solid line with round markers and per diem a dashed line with square markers, and a key says
 * so in words, so nothing depends on colour. A month with no figure (fewer than 5 placements, or none) breaks the line; it is never drawn as zero. The plot is one tab stop: the arrow keys, Home, End and Escape move a month cursor
 * with an `aria-live` readout that names both strata. The parent owns the sentence, the always-present data table and the CSV.
 */
@Component({
  selector: 'app-file-completeness-chart',
  standalone: true,
  templateUrl: './file-completeness-chart.html',
  styleUrl: './file-completeness-chart.scss',
})
export class FileCompletenessChartComponent {
  readonly chart = input.required<FileChart>();
  readonly chartTitle = input('Complete personnel files, by month');
  readonly summary = input.required<string>();

  readonly uid = `fcc-${nextChartId++}`;
  readonly activeIndex = signal<number | null>(null);

  readonly active = computed(() => {
    const index = this.activeIndex();
    const points = this.chart().points;
    return index !== null && index < points.length ? points[index] : null;
  });
  readonly readout = computed(() => this.active()?.readout ?? 'Use the left and right arrow keys, or point at the chart, to read a month.');

  onPointer(event: PointerEvent): void {
    const svg = (event.currentTarget as Element).closest('svg');
    if (!svg) return;
    const box = svg.getBoundingClientRect();
    if (box.width <= 0) return;
    this.activeIndex.set(nearestMonthIndex(((event.clientX - box.left) / box.width) * FILE_CHART.width, this.chart().points.length));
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
