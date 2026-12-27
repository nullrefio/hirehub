import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { AssignmentTimelineModel } from '../../../api/models/assignment-timeline-model';
import { Permission } from '../../../core/auth/auth.models';
import { AuthService } from '../../../core/auth/auth.service';
import { CardComponent } from '../../../shared/components/card/card';
import { HintComponent } from '../../../shared/components/hint/hint';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton';
import { extractServerErrorMessage } from '../../../shared/utils/http-error';
import { AssignmentService } from '../assignment.service';
import { ExtendAssignmentDialogComponent, ExtendTarget } from '../extend-assignment-dialog';
import {
  BarLayout,
  DRAG_HANDLE_WIDTH,
  MarkerLayout,
  NavigationKey,
  TimelineColour,
  TimelineGroup,
  TimelineZoom,
  buildTableRows,
  buildTimelineLayout,
  buildWindow,
  describeTimeline,
  draggedEndDate,
  filterCancelled,
  navigateBars,
} from './timeline-layout';
import { ScopeBannerComponent } from '../../../shared/components/scope-banner/scope-banner';
import { NO_CLIENT_SCOPE, describeClientScope, isClientScopeActive, readClientScope } from '../../../shared/utils/client-scope';

let nextTimelineId = 0;

export const WINDOWS = [
  { months: 6, label: '6 months' },
  { months: 9, label: '9 months' },
  { months: 12, label: '12 months' },
  { months: 18, label: '18 months' },
];

const NAVIGATION_KEYS = new Set(['ArrowLeft', 'ArrowRight', 'ArrowUp', 'ArrowDown', 'Home', 'End']);

interface DragState {
  key: string;
  startX: number;
  deltaPx: number;
}

/**
 * Chunk 54b "Assignment timeline" (next to Credential expiries in the sidebar): a hand-rolled SVG Gantt, one row per clinician and a bar per assignment, with a sticky name
 * column, a today line, the extension as a lighter tail, the plan of an assignment that ended early as a dashed outline, red diamonds where a credential expires inside a
 * bar and a triangle for a Scheduled bar's job start. Month and quarter zoom, swimlanes by facility or recruiter, colour by facility or status (a fill pattern always says the
 * status too, and every bar has words in its label), a data table (accessibility and print) and a one-sentence summary.
 *
 * Keyboard: one tab stop; Left / Right move along a row, Up / Down between rows, Home / End to the ends of a row, Enter opens the ticket, E opens the extend dialog.
 * The only drag: the right end of a bar. Dropping it opens the extend dialog pre-filled with the new end date and saves NOTHING; the person confirms there. All layout is the
 * pure `timeline-layout.ts`; this component draws it. Reading needs ViewCandidates (the route); the extend handle needs EditCandidates, and the server checks both.
 */
@Component({
  selector: 'app-assignment-timeline',
  standalone: true,
  imports: [FormsModule, RouterLink, CardComponent, HintComponent, SkeletonComponent, ScopeBannerComponent, ExtendAssignmentDialogComponent],
  templateUrl: './assignment-timeline.html',
  styleUrl: './assignment-timeline.scss',
})
export class AssignmentTimelineComponent {
  private readonly api = inject(AssignmentService);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute, { optional: true });
  readonly scope = signal(readClientScope((name) => this.route?.snapshot?.queryParamMap?.get(name) ?? null));
  readonly scopeActive = computed(() => isClientScopeActive(this.scope()));
  readonly scopeLabel = computed(() => describeClientScope(this.scope()));

  readonly uid = `tl-${nextTimelineId++}`;
  readonly windows = WINDOWS;
  readonly handleWidth = DRAG_HANDLE_WIDTH;

  readonly months = signal(9);
  readonly zoom = signal<TimelineZoom>('month');
  readonly group = signal<TimelineGroup>('none');
  readonly colour = signal<TimelineColour>('facility');
  readonly facility = signal('');
  readonly recruiter = signal('');
  readonly view = signal<'chart' | 'table'>('chart');
  /** Chunk 67a: Cancelled placements are drawn as hollow bars; this switch (on by default) hides them client-side. */
  readonly showCancelled = signal(true);

  readonly model = signal<AssignmentTimelineModel | null>(null);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);

  /** The bar that has the roving tab stop (and was last focused). */
  readonly focusedKey = signal<string | null>(null);
  readonly hoveredKey = signal<string | null>(null);
  readonly hoveredMarker = signal<MarkerLayout | null>(null);
  readonly drag = signal<DragState | null>(null);
  readonly extendTarget = signal<{ target: ExtendTarget; proposed: string | null } | null>(null);

  readonly canEdit = computed(() => this.auth.hasPermission(Permission.EditCandidates));
  /** The model without the cancelled bars when "Show cancelled" is off, so the sentence, the chart and the table agree. */
  private readonly shown = computed(() => {
    const model = this.model();
    return model ? filterCancelled(model, this.showCancelled()) : null;
  });
  readonly layout = computed(() => {
    const model = this.shown();
    return model ? buildTimelineLayout(model, { zoom: this.zoom(), group: this.group(), colour: this.colour() }) : null;
  });
  /** Chunk 62a: the margin colouring and the Margin column are offered only when the server sent bands (ViewRates). */
  readonly hasMargin = computed(() => !!this.model()?.rows.some((row) => row.bars.some((bar) => bar.marginBand)));
  readonly summary = computed(() => {
    const model = this.shown();
    return model ? describeTimeline(model) : '';
  });
  readonly tableRows = computed(() => {
    const model = this.shown();
    const layout = this.layout();
    return model && layout ? buildTableRows(layout, model) : [];
  });
  /** The bar that has the roving tab stop: the focused one if it is still drawn, else the first. */
  readonly tabbableKey = computed(() => {
    const layout = this.layout();
    if (!layout || layout.bars.length === 0) return null;
    const key = this.focusedKey();
    return key && layout.bars.some((b) => b.key === key) ? key : layout.bars[0].key;
  });
  /** The bar whose details are shown: hovered, else focused. */
  readonly activeBar = computed(() => {
    const layout = this.layout();
    const key = this.hoveredKey() ?? this.focusedKey();
    return layout && key ? (layout.bars.find((b) => b.key === key) ?? null) : null;
  });
  readonly tooltipLines = computed(() => {
    const bar = this.activeBar();
    if (!bar) return [];
    const marker = this.hoveredMarker();
    return marker && bar.markers.some((m) => m.key === marker.key) ? [marker.text, ...bar.tooltip.slice(0, 1)] : bar.tooltip;
  });
  /** Where the tip sits: under the active bar, kept inside the scroll area. */
  readonly tooltipStyle = computed(() => {
    const bar = this.activeBar();
    const layout = this.layout();
    if (!bar || !layout) return null;
    return { left: `${Math.max(0, Math.min(bar.x, layout.width - 240))}px`, top: `${bar.y + bar.height + 12}px` };
  });
  /** The dashed ghost shown while the end of a bar is dragged. */
  readonly dragGhost = computed(() => {
    const drag = this.drag();
    const layout = this.layout();
    if (!drag || !layout) return null;
    const bar = layout.bars.find((b) => b.key === drag.key);
    if (!bar) return null;
    const proposed = draggedEndDate(bar.endDate, drag.deltaPx, layout.pxPerDay, layout.to);
    const days = proposed ? Math.round(Math.max(0, drag.deltaPx) / layout.pxPerDay) : 0;
    return { x: bar.x + bar.width, y: bar.y, width: Math.max(0, Math.min(days * layout.pxPerDay, layout.width - (bar.x + bar.width))), height: bar.height, proposed };
  });

  constructor() {
    this.load();
  }

  clearScope(): void {
    this.scope.set(NO_CLIENT_SCOPE);
    void this.router.navigate([], { relativeTo: this.route, queryParams: {}, replaceUrl: true });
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.error.set(null);
    const window = buildWindow(new Date().toISOString().slice(0, 10), this.months());
    this.api
      .timeline({ from: window.from, to: window.to, facility: this.facility() || null, recruiterUserId: this.recruiter() || null, clientId: this.scope().clientId })
      .subscribe({
        next: (model) => {
          this.model.set(model);
          this.loading.set(false);
        },
        error: (err) => {
          this.model.set(null);
          this.error.set(extractServerErrorMessage(err, 'The assignment timeline could not be loaded. Try again.'));
          this.loading.set(false);
        },
      });
  }

  onMonthsChange(value: number): void {
    this.months.set(Number(value));
    this.load();
  }

  onFacilityChange(value: string): void {
    this.facility.set(value);
    this.load();
  }

  onRecruiterChange(value: string): void {
    this.recruiter.set(value);
    this.load();
  }

  // ---- drawing helpers

  slotFill(slot: number): string {
    return slot > 0 ? `var(--chart-series-${slot})` : 'var(--color-text-muted)';
  }

  patternUrl(pattern: string): string | null {
    return pattern === 'solid' || pattern === 'hollow' ? null : `url(#${this.uid}-${pattern})`;
  }

  diamond(marker: MarkerLayout): string {
    const { x, y } = marker;
    return `${x},${y - 7} ${x + 7},${y} ${x},${y + 7} ${x - 7},${y}`;
  }

  triangle(marker: MarkerLayout): string {
    const { x, y } = marker;
    return `${x - 6},${y - 8} ${x + 6},${y - 8} ${x},${y + 2}`;
  }

  showHandle(bar: BarLayout): boolean {
    return this.canEdit() && bar.canExtend && bar.handleX !== null;
  }

  // ---- focus, hover, keyboard

  onFocus(bar: BarLayout): void {
    this.focusedKey.set(bar.key);
  }

  onBlur(bar: BarLayout): void {
    if (this.focusedKey() === bar.key) this.focusedKey.set(null);
  }

  hover(bar: BarLayout | null): void {
    this.hoveredKey.set(bar ? bar.key : null);
    if (!bar) this.hoveredMarker.set(null);
  }

  hoverMarker(marker: MarkerLayout | null): void {
    this.hoveredMarker.set(marker);
  }

  openTicket(bar: BarLayout): void {
    void this.router.navigate(['/tickets', bar.ticketId]);
  }

  onBarKey(event: KeyboardEvent, bar: BarLayout): void {
    if (event.key === 'Enter' || event.key === ' ') {
      event.preventDefault();
      this.openTicket(bar);
      return;
    }
    if ((event.key === 'e' || event.key === 'E') && !event.ctrlKey && !event.metaKey && !event.altKey) {
      if (this.canEdit() && bar.canExtend) {
        event.preventDefault();
        this.openExtend(bar, null);
      }
      return;
    }
    if (event.key === 'Escape') {
      this.drag.set(null);
      return;
    }
    const layout = this.layout();
    if (!layout || !NAVIGATION_KEYS.has(event.key)) return;
    event.preventDefault();
    const next = navigateBars(layout, bar.key, event.key as NavigationKey);
    if (!next) return;
    this.focusedKey.set(next);
    const root = (event.currentTarget as Element).closest('svg');
    (root?.querySelector(`[data-bar-key="${next}"]`) as SVGElement | null)?.focus();
  }

  // ---- the one drag: the end of a bar

  startDrag(event: PointerEvent, bar: BarLayout): void {
    if (!this.showHandle(bar)) return;
    event.preventDefault();
    event.stopPropagation();
    (event.currentTarget as Element).setPointerCapture?.(event.pointerId);
    this.drag.set({ key: bar.key, startX: event.clientX, deltaPx: 0 });
    this.hover(null);
  }

  moveDrag(event: PointerEvent): void {
    const drag = this.drag();
    if (!drag) return;
    this.drag.set({ ...drag, deltaPx: event.clientX - drag.startX });
  }

  /** Dropping opens the extend dialog with the proposed end date; it never saves. A drop that proposes nothing (a click, a drag back) does nothing. */
  endDrag(event: PointerEvent, bar: BarLayout): void {
    const drag = this.drag();
    const layout = this.layout();
    if (!drag || drag.key !== bar.key || !layout) return;
    (event.currentTarget as Element).releasePointerCapture?.(event.pointerId);
    this.drag.set(null);
    const proposed = draggedEndDate(bar.endDate, event.clientX - drag.startX, layout.pxPerDay, layout.to);
    if (proposed) this.openExtend(bar, proposed);
  }

  cancelDrag(): void {
    this.drag.set(null);
  }

  openExtend(bar: BarLayout, proposed: string | null): void {
    this.extendTarget.set({ target: { ticketId: bar.ticketId, candidateName: bar.candidateName, jobTitle: bar.jobTitle, endDate: bar.endDate }, proposed });
  }

  closeExtend(): void {
    this.extendTarget.set(null);
  }

  onExtended(): void {
    this.extendTarget.set(null);
    this.load();
  }
}
