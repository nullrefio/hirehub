import { Component, computed, input, signal } from '@angular/core';
import { RoiPattern, RoiRow, layoutRoiBars } from './source-roi-model';

let nextBarsId = 0;

/**
 * Chunk 69: hand-rolled SVG horizontal bars of cost per start, one bar per source that has spend and a start (no chart library). Built to the 52f rules: the value is printed in words beside every bar, the cheapest
 * and the dearest bar differ by fill pattern as well as colour and are named "(lowest)" / "(highest)", each bar is `role="img"` with a full `aria-label`, and the chart is ONE tab stop: Up/Down (and Left/Right) move
 * between bars, Home and End jump, and the bar the cursor lands on is read out through a polite live region. The parent owns the data table, the summary sentence and the list of sources without a bar.
 */
@Component({
  selector: 'app-source-roi-bars',
  standalone: true,
  templateUrl: './source-roi-bars.html',
  styleUrl: './source-roi-bars.scss',
})
export class SourceRoiBarsComponent {
  /** The sources to draw (already filtered and ordered cheapest first). */
  readonly rows = input.required<RoiRow[]>();
  readonly currency = input<string | null>('USD');
  readonly chartTitle = input('Cost per start by source');
  readonly summary = input('');

  readonly layout = computed(() => layoutRoiBars(this.rows(), this.currency()));
  readonly uid = `roi-bars-${nextBarsId++}`;

  private readonly lastFocusedKey = signal<string | null>(null);
  /** What the polite live region says: the label of the bar the cursor is on. */
  readonly announcement = signal('');

  /** The bar that holds the chart's single tab stop; follows focus. */
  readonly tabStopKey = computed(() => {
    const bars = this.layout().bars;
    const last = this.lastFocusedKey();
    return bars.some((b) => b.key === last) ? last : (bars[0]?.key ?? null);
  });

  patternUrl(pattern: RoiPattern): string | null {
    return pattern === 'solid' ? null : `url(#${this.uid}-${pattern})`;
  }

  onFocus(key: string, label: string): void {
    this.lastFocusedKey.set(key);
    this.announcement.set(label);
  }

  onKey(event: KeyboardEvent, index: number): void {
    const last = this.layout().bars.length - 1;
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
    (root?.querySelector(`[data-bar-index="${next}"]`) as SVGElement | null)?.focus();
  }
}
