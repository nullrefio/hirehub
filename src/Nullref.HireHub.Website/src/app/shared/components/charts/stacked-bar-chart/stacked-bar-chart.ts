import { Component, computed, input, output, signal } from '@angular/core';
import {
  BAR_BASELINE,
  BAR_HEIGHT,
  BAR_MARGIN,
  BAR_WIDTH,
  BarLayout,
  BarPattern,
  StackedBarModel,
  barAriaLabel,
  layoutBars,
  yForCount,
} from '../stacked-bar-model';

let nextChartId = 0;

/**
 * Chunk 53b: a hand-rolled SVG stacked bar chart of counts (no chart library; none added), reused by later chunks. Built to the 52f rules: a series is told apart by colour,
 * a fill pattern and its legend label (never colour alone); every segment prints its count when it is tall enough and every bar prints its total; each bar is a button
 * with a full `aria-label`; a one-sentence summary is shown above the chart and is also the SVG's description; a data table with the same numbers is one toggle away.
 * Clicking (or Enter / Space on) a bar emits its key, clicking the selected bar again emits null; Left / Right move between bars. The parent owns the selection.
 */
@Component({
  selector: 'app-stacked-bar-chart',
  standalone: true,
  templateUrl: './stacked-bar-chart.html',
  styleUrl: './stacked-bar-chart.scss',
})
export class StackedBarChartComponent {
  readonly model = input.required<StackedBarModel>();
  /** Names the chart: the SVG title and the table caption. */
  readonly chartTitle = input.required<string>();
  /** One sentence saying what the chart shows; displayed, and read out as the SVG description. */
  readonly summary = input.required<string>();
  /** What a count counts, in the plural ("credentials"). */
  readonly noun = input('items');
  /** Key of the selected bar, or null. */
  readonly selectedKey = input<string | null>(null);

  readonly barSelect = output<string | null>();

  readonly width = BAR_WIDTH;
  readonly height = BAR_HEIGHT;
  readonly margin = BAR_MARGIN;
  readonly baseline = BAR_BASELINE;
  readonly showTable = signal(false);
  readonly uid = `sbc-${nextChartId++}`;

  readonly bars = computed(() => layoutBars(this.model()));
  readonly yTicks = computed(() => this.model().yTicks.map((v) => ({ v, y: yForCount(v, this.model().yMax) })));
  readonly legend = computed(() => {
    const model = this.model();
    return model.series.map((s, i) => ({ ...s, total: model.categories.reduce((sum, c) => sum + (c.values[i] ?? 0), 0) }));
  });
  readonly dividers = computed(() => {
    const bars = this.bars();
    const model = this.model();
    return model.categories.flatMap((c, i) => (c.dividerAfter && bars[i] ? [bars[i].slotX + bars[i].slotWidth] : []));
  });

  patternUrl(pattern: BarPattern): string | null {
    return pattern === 'solid' ? null : `url(#${this.uid}-${pattern})`;
  }

  isSelected(bar: BarLayout): boolean {
    return this.selectedKey() === bar.key;
  }

  label(bar: BarLayout): string {
    return barAriaLabel(this.model(), bar.index, this.isSelected(bar), this.noun());
  }

  choose(bar: BarLayout): void {
    this.barSelect.emit(this.isSelected(bar) ? null : bar.key);
  }

  onKey(event: KeyboardEvent, bar: BarLayout): void {
    if (event.key === 'Enter' || event.key === ' ') {
      event.preventDefault();
      this.choose(bar);
      return;
    }
    if (event.key !== 'ArrowLeft' && event.key !== 'ArrowRight' && event.key !== 'Home' && event.key !== 'End') return;
    const last = this.bars().length - 1;
    const next =
      event.key === 'Home' ? 0 : event.key === 'End' ? last : Math.min(last, Math.max(0, bar.index + (event.key === 'ArrowRight' ? 1 : -1)));
    event.preventDefault();
    const root = (event.currentTarget as Element).closest('svg');
    (root?.querySelector(`[data-bar-index="${next}"]`) as SVGElement | null)?.focus();
  }
}
