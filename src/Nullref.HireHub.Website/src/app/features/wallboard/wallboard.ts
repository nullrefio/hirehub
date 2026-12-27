import { ChangeDetectionStrategy, Component, DestroyRef, HostListener, computed, inject, signal } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { WallboardModel } from '../../api/models/wallboard-model';
import { UsMapComponent } from '../../shared/components/us-map/us-map';
import { PlacementLegendComponent } from '../analytics/owner/placement-map/placement-legend';
import { REFRESH_SECONDS, ROTATE_SECONDS, SCREENS, SCREEN_TITLE, emptyText, eventLine, freshness, leaderViews, mapDots, mapHeadlines, mapLayout, mapLines, mapSpoken, mapUnmappedText, queueViews, screenCaption, stepScreen, timeText, totalViews, dayTimeText } from './wallboard-view';
import { readKioskToken } from './kiosk-link';
import { WallboardService } from './wallboard.service';

/** The screen's IANA time zone, or null when it cannot be read; the server then uses UTC for the week and "today". */
export function browserTimeZone(): string | null {
  try {
    return Intl.DateTimeFormat().resolvedOptions().timeZone || null;
  } catch {
    return null;
  }
}

/**
 * Chunk 63e "Wallboard": a full-window page for a TV on the office wall. The week's four numbers and today's submittals stay on top; underneath, five screens rotate every 15 seconds (Leaderboard, Starts this week,
 * Submittals today, Work queues, and from Chunk 68d the Placement map) and the numbers are fetched again every minute. Pause, Previous and Next (and the arrow keys and space) are real buttons; the screen showing is named in words and the rotation state is written out,
 * never shown by colour or motion alone. Staff only (authGuard): the server sends counts and staff names, and a candidate's name only when the company turned that on.
 *
 * Kiosk mode: the same page also serves `/wallboard/:tenantSlug#k=TOKEN` with no sign-in, for a TV. The token is read from the URL fragment (kept in the address bar so a reload of the TV browser still works; a fragment never reaches
 * a server) and sent as the `X-Kiosk-Token` header. A 404 (revoked, regenerated or wrong token) clears the numbers and stops the polling: a revoked link must not keep showing the last data. There is no way out to the staff app from it.
 */
@Component({
  selector: 'app-wallboard',
  standalone: true,
  imports: [RouterLink, UsMapComponent, PlacementLegendComponent],
  templateUrl: './wallboard.html',
  styleUrl: './wallboard.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class WallboardComponent {
  private readonly api = inject(WallboardService);
  private readonly route = inject(ActivatedRoute);
  private readonly zone = browserTimeZone();

  /** Set only on the kiosk route (`/wallboard/:tenantSlug`). */
  readonly tenantSlug = this.route.snapshot.paramMap.get('tenantSlug');
  readonly kiosk = this.tenantSlug !== null;
  private readonly kioskToken = this.kiosk ? readKioskToken(this.route.snapshot.fragment) : null;
  /** Kiosk only: the link has no token, or the server refused it (revoked or replaced). */
  readonly revoked = signal(false);

  readonly screens = SCREENS;
  readonly model = signal<WallboardModel | null>(null);
  readonly failed = signal(false);
  readonly paused = signal(false);
  readonly index = signal(0);
  readonly nowMs = signal(Date.now());

  readonly screen = computed(() => SCREENS[this.index()]);
  readonly title = computed(() => SCREEN_TITLE[this.screen()]);
  readonly caption = computed(() => screenCaption(this.index()));
  readonly totals = computed(() => (this.model() ? totalViews(this.model()!) : []));
  readonly leaders = computed(() => leaderViews(this.model()?.leaderboard ?? []));
  readonly queues = computed(() => queueViews(this.model()?.queues ?? []));
  readonly starts = computed(() => (this.model()?.starts ?? []).map((e) => ({ line: eventLine(e), when: dayTimeText(e.at, this.zone) })));
  readonly submittals = computed(() => (this.model()?.submittals ?? []).map((e) => ({ line: eventLine(e), when: timeText(e.at, this.zone) })));
  readonly mapDots = computed(() => (this.model() ? mapDots(this.model()!.placementMap) : []));
  readonly mapLayout = computed(() => (this.model() ? mapLayout(this.model()!.placementMap) : null));
  readonly mapLines = computed(() => (this.model() ? mapLines(this.model()!.placementMap) : []));
  readonly mapHeadlines = computed(() => (this.model() ? mapHeadlines(this.model()!.placementMap) : []));
  readonly mapUnmapped = computed(() => (this.model() ? mapUnmappedText(this.model()!.placementMap) : ''));
  readonly mapSpoken = computed(() => (this.model() ? mapSpoken(this.model()!.placementMap) : ''));
  readonly status = computed(() => (this.revoked() ? 'This link is not valid.' : freshness(this.model()?.generatedAt ?? null, this.nowMs(), this.failed())));
  readonly empty = computed(() => emptyText(this.screen()));
  readonly rotationText = computed(() => (this.paused() ? 'Paused' : `Changes every ${ROTATE_SECONDS} seconds`));

  constructor() {
    this.load();
    const refresh = setInterval(() => this.load(), REFRESH_SECONDS * 1000);
    const rotate = setInterval(() => {
      if (!this.paused()) this.next();
    }, ROTATE_SECONDS * 1000);
    const clock = setInterval(() => this.nowMs.set(Date.now()), 30_000);
    inject(DestroyRef).onDestroy(() => {
      clearInterval(refresh);
      clearInterval(rotate);
      clearInterval(clock);
    });
  }

  load(): void {
    if (this.kiosk && !this.kioskToken) {
      this.revoked.set(true);
      return;
    }
    if (this.revoked()) return;

    const call = this.kiosk ? this.api.getKiosk(this.tenantSlug!, this.kioskToken!, this.zone) : this.api.get(this.zone);
    call.subscribe({
      next: (model) => {
        this.model.set(model);
        this.failed.set(false);
        this.nowMs.set(Date.now());
      },
      error: (error: unknown) => {
        // A refused kiosk link is final: show nothing but the notice, and stop asking.
        if (this.kiosk && error instanceof HttpErrorResponse && error.status === 404) {
          this.model.set(null);
          this.revoked.set(true);
          return;
        }
        // Keep showing the last numbers, and say so: a wall screen should not go blank on one failed call.
        this.failed.set(true);
      },
    });
  }

  next(): void {
    this.index.update((i) => stepScreen(i, 1));
  }

  previous(): void {
    this.index.update((i) => stepScreen(i, -1));
  }

  togglePause(): void {
    this.paused.update((p) => !p);
  }

  show(i: number): void {
    this.index.set(i);
  }

  fullScreen(): void {
    try {
      void document.documentElement.requestFullscreen?.();
    } catch {
      // A browser that refuses full screen simply stays windowed.
    }
  }

  @HostListener('document:keydown', ['$event'])
  onKey(event: KeyboardEvent): void {
    if (event.key === 'ArrowRight') this.next();
    else if (event.key === 'ArrowLeft') this.previous();
  }

  titleOf(i: number): string {
    return SCREEN_TITLE[SCREENS[i]];
  }
}
