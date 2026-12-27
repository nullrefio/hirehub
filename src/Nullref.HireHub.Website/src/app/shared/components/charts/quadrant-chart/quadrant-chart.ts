import { Component, ElementRef, computed, inject, input, output, signal } from '@angular/core';
import { QuadrantBubble, QuadrantKey, QuadrantLayout, QuadrantShape, shapePath } from '../quadrant-model';

let nextChartId = 0;

/**
 * Chunk 65b: a quadrant (bubble) chart, hand-rolled SVG: x is effort, y is reward, the bubble area is a size, dashed dividers cut the plot into four named corners. A quadrant is told by its name written in the
 * corner and by a shape (circle, square, diamond, triangle) as well as by colour. The bubbles are one roving tab stop: the arrow keys, Home and End move between them in x order, Enter opens the one in focus
 * (the parent navigates on `opened`), and an `aria-live` readout says what is in focus. The parent owns the summary, the left-out list, the data table and the CSV.
 */
@Component({
  selector: 'app-quadrant-chart',
  standalone: true,
  templateUrl: './quadrant-chart.html',
  styleUrl: './quadrant-chart.scss',
})
export class QuadrantChartComponent {
  readonly layout = input.required<QuadrantLayout>();
  readonly chartTitle = input('Quadrant chart');
  readonly summary = input.required<string>();
  /** The rule for a value on a divider, in words; goes into the chart description. */
  readonly ruleText = input('A value at or above the divider counts as high.');
  readonly sizeText = input('Bubble area shows size.');
  readonly emptyText = input('Nothing to plot.');
  /** Fires with the href of the bubble the user opens. */
  readonly opened = output<string>();

  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  readonly uid = `qc-${nextChartId++}`;
  readonly focusIndex = signal(0);
  readonly shownIndex = signal<number | null>(null);

  readonly shown = computed<QuadrantBubble | null>(() => {
    const i = this.shownIndex();
    const bubbles = this.layout().bubbles;
    return i !== null && i < bubbles.length ? bubbles[i] : null;
  });
  readonly readout = computed(() => this.shown()?.readout ?? 'Use the arrow keys on a bubble, or point at one, to read it.');
  readonly keyItems = computed(() => (['topLeft', 'topRight', 'bottomLeft', 'bottomRight'] as QuadrantKey[]).map((k) => this.layout().corners.find((c) => c.key === k)!).filter(Boolean));

  keyPath(shape: QuadrantShape): string {
    return shapePath(shape, 0, 0, 6);
  }

  tab(i: number): number {
    return Math.min(this.focusIndex(), Math.max(0, this.layout().bubbles.length - 1)) === i ? 0 : -1;
  }

  show(i: number | null): void {
    this.shownIndex.set(i);
  }

  onFocus(i: number): void {
    this.focusIndex.set(i);
    this.shownIndex.set(i);
  }

  onKey(event: KeyboardEvent, i: number): void {
    const bubbles = this.layout().bubbles;
    const last = bubbles.length - 1;
    let next: number;
    switch (event.key) {
      case 'ArrowRight':
      case 'ArrowDown':
        next = Math.min(last, i + 1);
        break;
      case 'ArrowLeft':
      case 'ArrowUp':
        next = Math.max(0, i - 1);
        break;
      case 'Home':
        next = 0;
        break;
      case 'End':
        next = last;
        break;
      case 'Escape':
        event.preventDefault();
        this.shownIndex.set(null);
        return;
      case 'Enter':
      case ' ':
        event.preventDefault();
        this.open(bubbles[i]);
        return;
      default:
        return;
    }
    event.preventDefault();
    this.focusIndex.set(next);
    this.shownIndex.set(next);
    (this.host.nativeElement.querySelector(`[data-bubble="${next}"]`) as SVGElement | null)?.focus();
  }

  open(bubble: QuadrantBubble | undefined): void {
    if (bubble?.href) this.opened.emit(bubble.href);
  }
}
