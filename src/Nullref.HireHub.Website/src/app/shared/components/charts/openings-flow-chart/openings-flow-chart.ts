import { Component, computed, input, signal } from '@angular/core';
import { AGE_HEIGHT, FLOW_HEIGHT, FLOW_WIDTH, FlowPointInput, layoutOpenAge, layoutOpeningsFlow, nearestWeekIndex, weekReadout } from '../openings-flow-chart-model';

let nextChartId = 0;

/**
 * Chunk 55d: a hand-rolled SVG line chart of openings opened vs filled per week, the gap between them shaded, and the open backlog as a third line on its own right-hand axis (no chart library; none added). Built to the 52f rules:
 * each series is told apart by line style, marker shape and a direct label at its end (never colour alone); the gap has two hatches (growing, shrinking) and a key that names them; the plot is one tab stop whose left and right arrow keys
 * (Home and End) move through the weeks with a written readout (`aria-live`), and the pointer does the same; a one-sentence summary is shown above the chart and is also the SVG's description. The parent owns the data table and the
 * chart/table switch, because only it knows what columns the table needs.
 */
@Component({
  selector: 'app-openings-flow-chart',
  standalone: true,
  templateUrl: './openings-flow-chart.html',
  styleUrl: './openings-flow-chart.scss',
})
export class OpeningsFlowChartComponent {
  readonly points = input.required<FlowPointInput[]>();
  /** Names the chart: the SVG title. */
  readonly chartTitle = input.required<string>();
  /** One sentence saying what the chart shows; displayed, and read out as the SVG description. */
  readonly summary = input.required<string>();
  /** Shown instead of the chart when there are no weeks. */
  readonly emptyText = input('Nothing to chart in this range.');

  readonly layout = computed(() => layoutOpeningsFlow(this.points()));
  readonly ageLayout = computed(() => layoutOpenAge(this.points()));
  readonly ageHeight = AGE_HEIGHT;
  readonly width = FLOW_WIDTH;
  readonly height = FLOW_HEIGHT;
  readonly uid = `ofc-${nextChartId++}`;

  /** The week the readout describes, or null until the keyboard or pointer picks one. */
  readonly activeIndex = signal<number | null>(null);

  readonly active = computed(() => {
    const index = this.activeIndex();
    const points = this.layout().points;
    return index !== null && index < points.length ? points[index] : null;
  });
  readonly readout = computed(() => {
    const point = this.active();
    return point ? weekReadout(point) : 'Use the left and right arrow keys, or point at the chart, to read a week.';
  });

  markerShown(index: number): boolean {
    const layout = this.layout();
    return index % layout.markerEvery === 0 || index === layout.points.length - 1;
  }

  /** A triangle centred on (x, y), for the mean-age series. */
  triangle(x: number, y: number): string {
    return `${x},${y - 5} ${x + 5},${y + 4} ${x - 5},${y + 4}`;
  }

  /** A diamond centred on (x, y), 5 units from the centre. */
  diamond(x: number, y: number): string {
    return `${x},${y - 5} ${x + 5},${y} ${x},${y + 5} ${x - 5},${y}`;
  }

  onPointer(event: PointerEvent): void {
    const svg = (event.currentTarget as Element).closest('svg');
    if (!svg) return;
    const box = svg.getBoundingClientRect();
    if (box.width <= 0) return;
    const x = ((event.clientX - box.left) / box.width) * FLOW_WIDTH;
    this.activeIndex.set(nearestWeekIndex(x, this.layout().points.length));
  }

  onKey(event: KeyboardEvent): void {
    const count = this.layout().points.length;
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
