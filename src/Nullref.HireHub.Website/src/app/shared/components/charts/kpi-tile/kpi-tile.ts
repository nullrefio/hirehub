import { Component, computed, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { KpiProgress, KpiTrendView, tileAriaLabel } from '../kpi-tile-model';
import { SparklineComponent } from '../sparkline/sparkline';
import { SparkGoal } from '../sparkline-model';

/**
 * Chunk 55a (target progress added in 62b): a KPI tile for a page of numbers (My Desk uses five). One label, one big number with a caption ("this week"), an optional trend line (arrow shape plus words), an optional 12-week
 * sparkline and an optional note. The whole tile is a link when `link` is given. It shows counts only: the parent never passes a percentage for a small group.
 * The tile has an accessible name that says everything the picture says, and the sparkline carries its own text alternative.
 */
@Component({
  selector: 'app-kpi-tile',
  standalone: true,
  imports: [RouterLink, SparklineComponent],
  templateUrl: './kpi-tile.html',
  styleUrl: './kpi-tile.scss',
})
export class KpiTileComponent {
  readonly label = input.required<string>();
  readonly value = input.required<number | string>();
  /** Finishes the number: "this week", "in 30 days". */
  readonly caption = input('');
  readonly trend = input<KpiTrendView | null>(null);
  /** Chunk 62b: progress against a weekly target (a bar plus words), or null when there is no target and the tile stays as it was. */
  readonly progress = input<KpiProgress | null>(null);
  /** One line of extra words under the number ("2 already expired"). */
  readonly note = input<string | null>(null);
  /** Weekly counts, oldest first; the sparkline is omitted when absent. */
  readonly series = input<readonly (number | null)[] | null>(null);
  readonly seriesLabels = input<readonly string[]>([]);
  /** Chunk 62c: the weekly target, drawn as a dashed line on the sparkline and named in words under it. */
  readonly seriesGoal = input<SparkGoal | null>(null);
  /** What a series value counts, in the plural. */
  readonly noun = input('items');
  /** A router link target; the tile is a plain block when null. */
  readonly link = input<string | null>(null);
  /** Query parameters for `link` (`{ clientId: '...' }`); a `?` inside `link` itself would be escaped by the router. */
  readonly linkParams = input<Record<string, string> | null>(null);
  /** Chunk 67a: the unit of one series value for the sparkline's sentence ("week", or "month"). */
  readonly seriesPeriod = input('week');
  /** Chunk 67a: replaces the sparkline's generated sentence when the series is not plain counts (a rate). */
  readonly seriesSummary = input<string | null>(null);
  /** Names the sparkline. */
  readonly seriesTitle = input('Last 12 weeks');

  readonly ariaLabel = computed(() => tileAriaLabel(this.label(), this.value(), this.caption(), this.trend(), this.note(), this.progress()));
}
