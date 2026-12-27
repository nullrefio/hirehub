import { ChangeDetectionStrategy, Component, ElementRef, computed, inject, input, output, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { SkeletonComponent } from '../skeleton/skeleton';
import { UsMapDetailsComponent } from '../us-state-map/us-map-details';
import { usMapFill } from '../us-state-map/us-map-fill';
import { UsMapLayout, UsMapTile, moveMapFocus } from '../us-state-map/us-state-map-model';
import { UsStateMapComponent } from '../us-state-map/us-state-map';
import { UsAtlasService, UsAtlasShapes, UsAtlasState } from './us-atlas.service';
import {
  ALBERS_VIEWPORT,
  DOT_RADIUS_PX,
  MIN_LABEL_AREA_PX,
  UsMapArc,
  UsMapDot,
  UsMapRing,
  arcPath,
  arcWidth,
  orderDotsForKeyboard,
  projectPoint,
  ringRadiusPx,
  ringViewBox,
  trianglePath,
} from './us-map-model';

let nextMapId = 0;

/** localStorage key that remembers whether this viewer wants the outline map or the tile grid. */
export const US_MAP_VIEW_KEY = 'hh.usmap.view';

type MapView = 'map' | 'grid';

function readView(): MapView {
  try {
    return localStorage.getItem(US_MAP_VIEW_KEY) === 'grid' ? 'grid' : 'map';
  } catch {
    return 'map';
  }
}

function writeView(view: MapView): void {
  try {
    localStorage.setItem(US_MAP_VIEW_KEY, view);
  } catch {
    // a private window or blocked storage: the choice just is not remembered
  }
}

interface DrawnShape {
  state: UsAtlasState;
  tile: UsMapTile;
  /** The code and mark are written on the shape only when it is big enough. */
  labelled: boolean;
}

interface DrawnDot {
  dot: UsMapDot;
  x: number;
  y: number;
  r: number;
  path: string | null;
}

/**
 * Chunk 68b: the outline US map. Same inputs and output as the tile grid (`app-us-state-map`), so a caller switches by changing the tag: it draws a {@link UsMapLayout} on the real state outlines
 * (`us-atlas`, fetched lazily as a static asset) and can add dots, "within N miles" rings and state-to-state arcs. "Grid view" (a toggle, remembered per viewer) and a failed outline download both show the tile grid.
 *
 * Never colour alone: fills are patterns and shades with a printed mark, every state has an aria-label, dot size and shape carry meaning, the legend names each pattern and the text table is always in the DOM.
 * Keyboard: one tab stop for the states (arrow keys follow the tile-grid neighbours, so the order is the same in both views, Home / End, Enter or Space on an actionable state) and one for the dots.
 */
@Component({
  selector: 'app-us-map',
  standalone: true,
  imports: [SkeletonComponent, UsMapDetailsComponent, UsStateMapComponent],
  templateUrl: './us-map.html',
  styleUrl: './us-map.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class UsMapComponent {
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly atlas = inject(UsAtlasService);
  /** Unique per instance so two maps on one page never share a pattern id. */
  readonly uid = `usmap${nextMapId++}`;

  readonly map = input.required<UsMapLayout>();
  readonly mapLabel = input.required<string>();
  readonly emptyText = input('Nothing to show on the map.');
  readonly detailsLabel = input('Details by state');
  readonly dots = input<UsMapDot[]>([]);
  readonly rings = input<UsMapRing[]>([]);
  readonly arcs = input<UsMapArc[]>([]);
  /** Zooms the view to a circle of this many miles around a point (the job dialog). */
  readonly focus = input<{ lat: number; lon: number; miles: number } | null>(null);
  readonly showGridToggle = input(true);

  readonly stateSelected = output<string>();
  readonly dotSelected = output<string>();

  protected readonly shapes = signal<UsAtlasShapes | null>(null);
  protected readonly loadFailed = signal(false);
  private readonly preferred = signal<MapView>(readView());
  /** The grid when the viewer picked it or the outline could not load. */
  protected readonly view = computed<MapView>(() => (this.loadFailed() || this.preferred() === 'grid' ? 'grid' : 'map'));

  private readonly activeState = signal<string | null>(null);
  private readonly activeDot = signal<string | null>(null);
  protected readonly focusedState = signal<string | null>(null);
  protected readonly focusedDot = signal<string | null>(null);

  constructor() {
    this.atlas
      .states()
      .pipe(takeUntilDestroyed())
      .subscribe({
        next: (s) => this.shapes.set(s),
        error: () => this.loadFailed.set(true),
      });
  }

  protected readonly viewBox = computed(() => {
    const f = this.focus();
    return f ? ringViewBox(f.lat, f.lon, f.miles) : `0 0 ${ALBERS_VIEWPORT.width} ${ALBERS_VIEWPORT.height}`;
  });

  protected readonly tiles = computed(() => this.map().tiles);

  protected readonly drawn = computed<DrawnShape[]>(() => {
    const shapes = this.shapes();
    if (!shapes) return [];
    const byCode = new Map(this.tiles().map((t) => [t.code, t]));
    const out: DrawnShape[] = [];
    for (const state of shapes.states) {
      const tile = byCode.get(state.code);
      if (tile) out.push({ state, tile, labelled: state.area >= MIN_LABEL_AREA_PX });
    }
    return out;
  });

  /** The state holding the single tab stop: the last focused one, else the first actionable one, else the first. */
  protected readonly tabStop = computed(() => {
    const tiles = this.tiles();
    const current = this.activeState();
    if (current && tiles.some((t) => t.code === current)) return current;
    return (tiles.find((t) => t.actionable) ?? tiles[0])?.code ?? '';
  });

  protected readonly focusText = computed(() => {
    const code = this.focusedState();
    const dot = this.focusedDot();
    if (dot) return this.dots().find((d) => d.id === dot)?.ariaLabel ?? '';
    return this.tiles().find((t) => t.code === code)?.ariaLabel ?? '';
  });

  protected readonly focusRing = computed(() => {
    const code = this.focusedState();
    return code ? (this.shapes()?.states.find((s) => s.code === code)?.path ?? null) : null;
  });

  private readonly orderedDots = computed(() => orderDotsForKeyboard(this.dots()));

  protected readonly drawnDots = computed<DrawnDot[]>(() =>
    this.orderedDots().flatMap((dot) => {
      const p = projectPoint(dot.lat, dot.lon);
      if (!p) return [];
      const r = DOT_RADIUS_PX[dot.radius];
      return [{ dot, x: p[0], y: p[1], r, path: dot.shape === 'triangle' ? trianglePath(p[0], p[1], r) : null }];
    }),
  );

  protected readonly dotTabStop = computed(() => {
    const current = this.activeDot();
    const ordered = this.drawnDots();
    if (current && ordered.some((d) => d.dot.id === current)) return current;
    return (ordered.find((d) => d.dot.actionable) ?? ordered[0])?.dot.id ?? '';
  });

  protected readonly drawnRings = computed(() =>
    this.rings().flatMap((ring) => {
      const p = projectPoint(ring.lat, ring.lon);
      const r = ringRadiusPx(ring.lat, ring.lon, ring.miles);
      return p && r > 0 ? [{ ring, x: p[0], y: p[1], r }] : [];
    }),
  );

  protected readonly drawnArcs = computed(() => {
    const shapes = this.shapes();
    if (!shapes) return [];
    const centre = new Map(shapes.states.map((s) => [s.code, s.centroid]));
    const max = Math.max(0, ...this.arcs().map((a) => a.count));
    return this.arcs().flatMap((arc) => {
      const from = centre.get(arc.from);
      const to = centre.get(arc.to);
      return from && to && arc.from !== arc.to ? [{ arc, d: arcPath(from, to), width: arcWidth(arc.count, max) }] : [];
    });
  });

  /** What cannot be drawn: dots outside the projection (Puerto Rico) and listed states that are not on the map. Written out, never dropped. */
  protected readonly notOnMap = computed(() => {
    const names: string[] = [];
    for (const d of this.dots()) if (!projectPoint(d.lat, d.lon)) names.push(d.ariaLabel);
    const known = new Set(this.tiles().map((t) => t.code));
    for (const row of this.map().table) if (!known.has(row.code)) names.push(`${row.name} (${row.code})`);
    return names;
  });

  protected fill(style: string): string | null {
    return usMapFill(this.uid, style);
  }

  protected setView(view: MapView): void {
    this.preferred.set(view);
    writeView(view);
  }

  protected isTabStop(tile: UsMapTile): boolean {
    return tile.code === this.tabStop();
  }

  protected onStateFocus(tile: UsMapTile): void {
    this.activeState.set(tile.code);
    this.focusedDot.set(null);
    this.focusedState.set(tile.code);
  }

  protected onStateBlur(): void {
    this.focusedState.set(null);
  }

  protected onStateHover(tile: UsMapTile | null): void {
    this.focusedState.set(tile?.code ?? null);
  }

  protected onStateActivate(tile: UsMapTile): void {
    if (tile.actionable) this.stateSelected.emit(tile.code);
  }

  protected onStateKey(event: KeyboardEvent, tile: UsMapTile): void {
    if (event.key === 'Enter' || event.key === ' ') {
      if (tile.actionable) {
        event.preventDefault();
        this.stateSelected.emit(tile.code);
      }
      return;
    }
    const next = moveMapFocus(tile.code, event.key, this.tiles());
    if (!next) return;
    event.preventDefault();
    this.activeState.set(next);
    (this.host.nativeElement.querySelector(`[data-state="${next}"]`) as SVGElement | null)?.focus();
  }

  protected onDotFocus(dot: UsMapDot): void {
    this.activeDot.set(dot.id);
    this.focusedState.set(null);
    this.focusedDot.set(dot.id);
  }

  protected onDotBlur(): void {
    this.focusedDot.set(null);
  }

  protected onDotActivate(dot: UsMapDot): void {
    if (dot.actionable) this.dotSelected.emit(dot.id);
  }

  protected onDotKey(event: KeyboardEvent, dot: UsMapDot): void {
    if (event.key === 'Enter' || event.key === ' ') {
      if (dot.actionable) {
        event.preventDefault();
        this.dotSelected.emit(dot.id);
      }
      return;
    }
    const ids = this.drawnDots().map((d) => d.dot.id);
    const at = ids.indexOf(dot.id);
    let next: string | undefined;
    if (event.key === 'ArrowRight' || event.key === 'ArrowDown') next = ids[Math.min(ids.length - 1, at + 1)];
    else if (event.key === 'ArrowLeft' || event.key === 'ArrowUp') next = ids[Math.max(0, at - 1)];
    else if (event.key === 'Home') next = ids[0];
    else if (event.key === 'End') next = ids[ids.length - 1];
    if (!next) return;
    event.preventDefault();
    this.activeDot.set(next);
    const target = Array.from(this.host.nativeElement.querySelectorAll<SVGElement>('[data-dot]')).find((n) => n.getAttribute('data-dot') === next);
    target?.focus();
  }
}
