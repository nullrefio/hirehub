import { Component, computed, input, signal } from '@angular/core';
import { SankeyInput, SankeyPattern, SankeyRibbonLayout, formatShare, layoutSankey, ribbonAriaLabel, truncateLabel } from '../sankey-model';

let nextChartId = 0;

/** Longest label drawn beside a bar (the full text is in the bar's tooltip title and in the ribbon labels). */
const LEFT_LABEL_MAX = 25;
const RIGHT_LABEL_MAX = 18;

/**
 * Chunk 55c: a hand-rolled, two-column SVG Sankey diagram of counts (no chart library; none added), reusable by later chunks. Built to the 52f rules: a flow is never told apart by colour alone (the right-hand bars and the
 * ribbons that end at them carry a fill pattern, and every bar prints its name and count); each ribbon has a full `aria-label` and is a stop for the keyboard (one tab stop for the whole diagram; the arrow keys move between
 * ribbons, Home and End jump, Escape hides the tooltip); hovering or focusing a ribbon shows a tooltip with the number and the percentage and dims the rest; a one-sentence summary is shown above the diagram and is also
 * the SVG's description. The parent owns the data table and the table/diagram switch, because only it knows what columns the table needs.
 */
@Component({
  selector: 'app-sankey-chart',
  standalone: true,
  templateUrl: './sankey-chart.html',
  styleUrl: './sankey-chart.scss',
})
export class SankeyChartComponent {
  readonly data = input.required<SankeyInput>();
  /** Names the chart: the SVG title. */
  readonly chartTitle = input.required<string>();
  /** One sentence saying what the chart shows; displayed, and read out as the SVG description. */
  readonly summary = input.required<string>();
  /** What a flow counts, in the plural ("tickets"). */
  readonly noun = input('tickets');
  /** Shown instead of the diagram when nothing flows. */
  readonly emptyText = input('Nothing to chart in this range.');

  readonly layout = computed(() => layoutSankey(this.data()));
  readonly uid = `sankey-${nextChartId++}`;

  /** The ribbon being hovered or focused (its tooltip is showing and the others are dimmed). */
  readonly activeKey = signal<string | null>(null);
  /** The ribbon that holds the diagram's single tab stop; follows focus. */
  private readonly lastFocusedKey = signal<string | null>(null);

  readonly tabStopKey = computed(() => {
    const ribbons = this.layout().ribbons;
    const last = this.lastFocusedKey();
    return ribbons.some((r) => r.key === last) ? last : (ribbons[0]?.key ?? null);
  });

  readonly active = computed(() => {
    const key = this.activeKey();
    const layout = this.layout();
    const ribbon = layout.ribbons.find((r) => r.key === key);
    if (!ribbon) return null;
    return {
      ribbon,
      leftPercent: (ribbon.midX / layout.width) * 100,
      topPercent: (ribbon.midY / layout.height) * 100,
      share: formatShare(ribbon.shareOfSource),
      targetShare: formatShare(ribbon.shareOfTarget),
    };
  });

  patternUrl(pattern: SankeyPattern): string | null {
    return pattern === 'solid' ? null : `url(#${this.uid}-${pattern})`;
  }

  label(ribbon: SankeyRibbonLayout): string {
    return ribbonAriaLabel(ribbon, this.noun());
  }

  short(text: string, side: 'left' | 'right'): string {
    return truncateLabel(text, side === 'left' ? LEFT_LABEL_MAX : RIGHT_LABEL_MAX);
  }

  show(key: string): void {
    this.activeKey.set(key);
  }

  hide(): void {
    this.activeKey.set(null);
  }

  onFocus(key: string): void {
    this.lastFocusedKey.set(key);
    this.activeKey.set(key);
  }

  onKey(event: KeyboardEvent, index: number): void {
    if (event.key === 'Escape') {
      this.hide();
      return;
    }
    const last = this.layout().ribbons.length - 1;
    const next =
      event.key === 'Home'
        ? 0
        : event.key === 'End'
          ? last
          : event.key === 'ArrowRight' || event.key === 'ArrowDown'
            ? Math.min(last, index + 1)
            : event.key === 'ArrowLeft' || event.key === 'ArrowUp'
              ? Math.max(0, index - 1)
              : null;
    if (next === null) return;
    event.preventDefault();
    const root = (event.currentTarget as Element).closest('svg');
    (root?.querySelector(`[data-ribbon-index="${next}"]`) as SVGElement | null)?.focus();
  }
}
