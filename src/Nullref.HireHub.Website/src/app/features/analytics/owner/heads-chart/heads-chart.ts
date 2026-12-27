import { Component, computed, input, signal } from '@angular/core';
import { GoalLineComponent } from '../../../../shared/components/charts/goal-line/goal-line';
import { HeadsChart, OWNER_WIDTH, nearestWeekIndex } from '../owner-model';

let nextChartId = 0;

/**
 * Chunk 64a: the "Heads on billing" chart, a hand-rolled SVG line (no chart library): the distinct people on a live assignment each week. Weeks up to this one are a solid line with filled markers, weeks ahead
 * (assignments already booked) a dashed line with hollow markers, and a dashed vertical "Today" line (the goal-line piece) marks this week. Never colour alone, and the legend says so in words.
 * The plot is one tab stop; the arrow keys, Home, End and Escape move a week cursor with an `aria-live` readout. The parent owns the summary, the data table and the CSV.
 */
@Component({
  selector: 'app-heads-chart',
  standalone: true,
  imports: [GoalLineComponent],
  templateUrl: './heads-chart.html',
  styleUrl: './heads-chart.scss',
})
export class HeadsChartComponent {
  readonly chart = input.required<HeadsChart>();
  readonly chartTitle = input('People on billing, by week');
  readonly summary = input.required<string>();

  readonly uid = `hc-${nextChartId++}`;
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
