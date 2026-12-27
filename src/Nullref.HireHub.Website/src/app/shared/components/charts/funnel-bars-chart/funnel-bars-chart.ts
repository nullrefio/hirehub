import { Component, computed, input, signal } from '@angular/core';
import { GoalLineComponent } from '../goal-line/goal-line';
import { truncateLabel } from '../sankey-model';
import { FUNNEL_MARGIN, FunnelPattern, FunnelRowInput, FunnelStep, layoutFunnelBars } from '../funnel-bars-model';

let nextChartId = 0;

/** Longest row name drawn beside its bars (the full name is in the row's label and tooltip). */
const NAME_MAX = 22;

/**
 * Chunk 55b: a hand-rolled SVG stepped-funnel bar chart of counts (no chart library; none added), reusable by later chunks. Built to the 52f rules: a step is told apart by colour, a fill pattern and its
 * legend label (never colour alone); every bar prints its count; each row is a stop for the keyboard with a full `aria-label` (one tab stop for the whole chart: the arrow keys move between rows, Home and End jump)
 * and a native tooltip; a row too small to judge draws no bars, only its note; a one-sentence summary is shown above the chart and is also the SVG's description. The parent owns the data table and the
 * table/diagram switch, because only it knows what columns the table needs.
 */
@Component({
  selector: 'app-funnel-bars-chart',
  standalone: true,
  imports: [GoalLineComponent],
  templateUrl: './funnel-bars-chart.html',
  styleUrl: './funnel-bars-chart.scss',
})
export class FunnelBarsChartComponent {
  readonly steps = input.required<FunnelStep[]>();
  readonly rows = input.required<FunnelRowInput[]>();
  /** Names the chart: the SVG title. */
  readonly chartTitle = input.required<string>();
  /** One sentence saying what the chart shows; displayed, and read out as the SVG description. */
  readonly summary = input.required<string>();
  /** Shown instead of the chart when there are no rows. */
  readonly emptyText = input('Nothing to chart in this range.');
  /** Chunk 62c: what a dashed tick on a bar is, in words, for the legend (shown only when a bar has a target). */
  readonly goalKey = input('Dashed tick on a bar: the target for that step');

  readonly layout = computed(() => layoutFunnelBars(this.steps(), this.rows()));
  readonly margin = FUNNEL_MARGIN;
  readonly uid = `funnel-${nextChartId++}`;

  /** The row that holds the chart's single tab stop; follows focus. */
  private readonly lastFocusedKey = signal<string | null>(null);

  readonly tabStopKey = computed(() => {
    const rows = this.layout().rows;
    const last = this.lastFocusedKey();
    return rows.some((r) => r.key === last) ? last : (rows[0]?.key ?? null);
  });

  patternUrl(pattern: FunnelPattern): string | null {
    return pattern === 'solid' ? null : `url(#${this.uid}-${pattern})`;
  }

  short(text: string): string {
    return truncateLabel(text, NAME_MAX);
  }

  onFocus(key: string): void {
    this.lastFocusedKey.set(key);
  }

  onKey(event: KeyboardEvent, index: number): void {
    const last = this.layout().rows.length - 1;
    const next =
      event.key === 'Home'
        ? 0
        : event.key === 'End'
          ? last
          : event.key === 'ArrowDown' || event.key === 'ArrowRight'
            ? Math.min(last, index + 1)
            : event.key === 'ArrowUp' || event.key === 'ArrowLeft'
              ? Math.max(0, index - 1)
              : null;
    if (next === null) return;
    event.preventDefault();
    const root = (event.currentTarget as Element).closest('svg');
    (root?.querySelector(`[data-row-index="${next}"]`) as SVGElement | null)?.focus();
  }
}
