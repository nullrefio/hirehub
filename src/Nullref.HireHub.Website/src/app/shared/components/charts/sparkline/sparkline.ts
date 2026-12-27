import { Component, computed, input } from '@angular/core';
import { GoalLineComponent } from '../goal-line/goal-line';
import { SPARK_HEIGHT, SPARK_WIDTH, SparkGoal, buildSparkline } from '../sparkline-model';

let nextSparklineId = 0;

/**
 * Chunk 55a: a hand-rolled SVG sparkline (no chart library). It draws one point per value, oldest first, on a scale that starts at zero. It is always shown next to a printed number and carries its own
 * text alternative, so nothing depends on colour: the current (last) point is a ring, the busiest earlier week a small square, and `summary` is both the accessible name and the SVG description.
 * The parent supplies week labels; the sparkline never reads a date or the clock.
 */
@Component({
  selector: 'app-sparkline',
  standalone: true,
  imports: [GoalLineComponent],
  templateUrl: './sparkline.html',
  styleUrl: './sparkline.scss',
})
export class SparklineComponent {
  readonly values = input.required<readonly (number | null)[]>();
  /** A label for each value (for example the week's first day); may be shorter than `values`. */
  readonly labels = input<readonly string[]>([]);
  /** What a value counts, in the plural ("submittals"). */
  readonly noun = input('items');
  /** Names the chart (the SVG title). */
  readonly chartTitle = input('Last 12 weeks');
  /** Chunk 62c: a weekly target drawn as a dashed line and named in words under the chart; absent without a target and the sparkline is as it was. */
  readonly goal = input<SparkGoal | null>(null);
  /** Chunk 67a: the unit of one value for the generated sentence ("week" by default, "month" for a monthly series). */
  readonly period = input('week');
  /** Chunk 67a: replaces the generated sentence when the values are not plain counts (a rate in percent). */
  readonly summary = input<string | null>(null);

  readonly width = SPARK_WIDTH;
  readonly height = SPARK_HEIGHT;
  readonly uid = `spark-${nextSparklineId++}`;

  readonly model = computed(() => buildSparkline(this.values(), this.labels(), this.noun(), this.goal(), this.period()));
  readonly description = computed(() => this.summary() ?? this.model().summary);
  /** The busiest week gets a square only when it is not the current week (which has the ring). */
  readonly showPeak = computed(() => {
    const m = this.model();
    return m.peak !== null && m.last !== null && m.peak.index !== m.last.index;
  });
}
