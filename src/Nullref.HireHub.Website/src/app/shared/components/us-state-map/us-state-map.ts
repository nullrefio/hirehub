import { Component, ElementRef, computed, inject, input, output, signal } from '@angular/core';
import { UsMapDetailsComponent } from './us-map-details';
import { usMapFill } from './us-map-fill';
import { UsMapLayout, UsMapTile, moveMapFocus } from './us-state-map-model';

let nextMapId = 0;

/**
 * Chunk 53c: the US state map. A tile-grid map (one equal tile per state and DC, see us-state-map-model.ts for why it is not a geographic outline). It only draws a {@link UsMapLayout}; the parent builds
 * the layout (the licence map, the demand count map) and owns what a click does.
 *
 * Fill, hatch and outline are never the only cue: every tile prints its state code and a mark under it (L, C, E or a number), has an aria-label, the legend names each pattern in words, and a collapsible
 * "details" table lists the same facts as text. Keyboard: one tab stop for the whole map (roving tabindex), arrow keys / Home / End move between tiles, Enter or Space activates an actionable tile.
 */
@Component({
  selector: 'app-us-state-map',
  standalone: true,
  imports: [UsMapDetailsComponent],
  templateUrl: './us-state-map.html',
  styleUrl: './us-state-map.scss',
})
export class UsStateMapComponent {
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  /** Unique per instance so two maps on one page never share a pattern id. */
  readonly uid = `usm${nextMapId++}`;

  readonly map = input.required<UsMapLayout>();
  /** Names the map for assistive technology ("Licensed in", "Open openings by state"). */
  readonly mapLabel = input.required<string>();
  /** What to show when no state has anything. */
  readonly emptyText = input('Nothing to show on the map.');
  /** Text for the details toggle. */
  readonly detailsLabel = input('Details by state');

  /** Emits the state code of an actionable tile that was clicked or activated by keyboard. */
  readonly stateSelected = output<string>();

  private readonly active = signal<string | null>(null);

  /** The tile holding the single tab stop: the last focused one, else the first actionable one, else the first tile. */
  readonly tabStop = computed(() => {
    const tiles = this.map().tiles;
    const current = this.active();
    if (current && tiles.some((t) => t.code === current)) return current;
    return (tiles.find((t) => t.actionable) ?? tiles[0])?.code ?? '';
  });

  /** The tile under the pointer or keyboard focus, read out in a visible line under the map. */
  readonly focused = signal<string | null>(null);
  readonly focusText = computed(() => this.map().tiles.find((t) => t.code === this.focused())?.ariaLabel ?? '');

  /** The pattern fill of a style, or null when the style is filled by CSS. */
  fillFor(style: string): string | null {
    return usMapFill(this.uid, style);
  }

  isTabStop(tile: UsMapTile): boolean {
    return tile.code === this.tabStop();
  }

  onFocus(tile: UsMapTile): void {
    this.active.set(tile.code);
    this.focused.set(tile.code);
  }

  onBlur(): void {
    this.focused.set(null);
  }

  onHover(tile: UsMapTile | null): void {
    this.focused.set(tile?.code ?? null);
  }

  onActivate(tile: UsMapTile): void {
    if (tile.actionable) this.stateSelected.emit(tile.code);
  }

  onKey(event: KeyboardEvent, tile: UsMapTile): void {
    if (event.key === 'Enter' || event.key === ' ') {
      if (tile.actionable) {
        event.preventDefault();
        this.stateSelected.emit(tile.code);
      }
      return;
    }
    const next = moveMapFocus(tile.code, event.key, this.map().tiles);
    if (!next) return;
    event.preventDefault();
    this.active.set(next);
    (this.host.nativeElement.querySelector(`[data-state="${next}"]`) as SVGElement | null)?.focus();
  }
}
