import { CdkDrag, CdkDragDrop, CdkDragHandle, CdkDragPlaceholder, CdkDropList, CdkDropListGroup } from '@angular/cdk/drag-drop';
import { Component, ElementRef, Injector, afterNextRender, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { CalendarEventKindConstants } from '../../api/models/calendar-event-kind-constants';
import { CalendarEventModel } from '../../api/models/calendar-event-model';
import { CalendarModel } from '../../api/models/calendar-model';
import { UnscheduledInterviewModel } from '../../api/models/unscheduled-interview-model';
import { UnscheduledInterviewsModel } from '../../api/models/unscheduled-interviews-model';
import { ButtonComponent } from '../../shared/components/button/button';
import { HintComponent } from '../../shared/components/hint/hint';
import { IconComponent } from '../../shared/components/icon/icon';
import { ModalComponent } from '../../shared/components/modal/modal';
import { ScheduleMode, isDayKey, scheduleQueryParams } from '../../shared/utils/schedule-request';
import { CalendarDataService } from './calendar-data.service';
import {
  CalendarKindMeta,
  CalendarLayout,
  CalendarSpan,
  KIND_ORDER,
  WEEKDAY_LABELS,
  addDays,
  chunkWeeks,
  countsByKind,
  dayHeading,
  dayKey,
  daysFor,
  eventLabel,
  eventDayKey,
  eventLink,
  groupByDay,
  isPastDay,
  kindMeta,
  moveAnchor,
  moveFocusedDay,
  parseDayKey,
  periodLabel,
  rangeFor,
  readCalendarParams,
  readPrefs,
  summaryText,
  timeText,
  writePrefs,
} from './calendar-view';

/** One event ready to draw: the kind's icon and words, the time, and where its title links. */
export interface CalendarEventView {
  event: CalendarEventModel;
  meta: CalendarKindMeta;
  time: string;
  link: { route: string[]; label: string } | null;
  label: string;
}

export interface CalendarCell {
  key: string;
  date: Date;
  /** False for the days of the neighbouring months that a month grid shows to fill its first and last weeks. */
  inPeriod: boolean;
  isToday: boolean;
  label: string;
  events: CalendarEventView[];
}

/** Most events a month cell lists before "+N more" (which opens that week). */
export const MONTH_CELL_LIMIT = 3;

const toView = (event: CalendarEventModel): CalendarEventView => ({ event, meta: kindMeta(event.kind), time: timeText(event), link: eventLink(event), label: eventLabel(event) });

/**
 * The Calendar (Chunk 61), at `/calendar`: "what is happening this week?". Hand-rolled month and week grids (no calendar library) with a type toggle per event kind (each with its own icon and words, never colour alone),
 * Everyone's / Mine, and a list layout as the screen-reader alternative. Beside it the Unscheduled panel lists candidates in an interview stage with nothing booked (the Queues rule); dragging one onto a day, or pressing its
 * Schedule button, asks how (self-scheduling offer or a direct booking) and opens the application with that form open and the day filled in. The server decides what the viewer may see.
 *
 * Keyboard: the grid is one tab stop; arrow keys move between days, Home and End go to the ends of the week, Page Up and Page Down change the month or week. Events are links reached with Tab inside a day.
 */
@Component({
  selector: 'app-calendar-page',
  standalone: true,
  imports: [CdkDropListGroup, CdkDropList, CdkDrag, CdkDragHandle, CdkDragPlaceholder, FormsModule, RouterLink, ButtonComponent, HintComponent, IconComponent, ModalComponent],
  templateUrl: './calendar-page.html',
  styleUrl: './calendar-page.scss',
})
export class CalendarPageComponent {
  private readonly service = inject(CalendarDataService);
  private readonly route = inject(ActivatedRoute, { optional: true });
  private readonly router = inject(Router, { optional: true });
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly injector = inject(Injector);

  private readonly get = (name: string) => this.route?.snapshot?.queryParamMap?.get(name) ?? null;
  private readonly storage = (() => {
    try {
      return globalThis.localStorage ?? null;
    } catch {
      return null;
    }
  })();
  private readonly prefs = readPrefs(this.storage);
  private readonly params = readCalendarParams(this.get, this.prefs.span);

  readonly weekdays = WEEKDAY_LABELS;
  readonly span = signal<CalendarSpan>(this.params.span);
  readonly layout = signal<CalendarLayout>(this.prefs.layout);
  readonly mine = signal(this.params.mine);
  readonly hidden = signal<ReadonlySet<CalendarEventKindConstants>>(new Set(this.prefs.hidden));
  /** "Today" for the highlight and the past-day check; read again with every load so a page left open over midnight catches up. */
  readonly today = signal(new Date());
  readonly anchor = signal(this.params.anchor ?? new Date());
  readonly focusedDay = signal(dayKey(this.params.anchor ?? new Date()));

  readonly model = signal<CalendarModel | null>(null);
  readonly loading = signal(true);
  readonly loadError = signal(false);
  readonly unscheduled = signal<UnscheduledInterviewsModel | null>(null);
  readonly unscheduledLoading = signal(true);
  readonly unscheduledError = signal(false);

  /** The candidate being scheduled (dropped on a day or pressed Schedule) and the day chosen for them. */
  readonly schedulePick = signal<UnscheduledInterviewModel | null>(null);
  readonly scheduleDate = signal('');
  /** Bumped after every drop: the dropped card is drawn again from scratch, because the drag library leaves its element where it was dropped. */
  readonly dragEpoch = signal(0);

  /** The day the user clicked (or pressed Enter on): its events are listed in full under the grid. */
  readonly selectedDay = signal<string | null>(null);
  /** The event whose details dialog is open. */
  readonly openedEvent = signal<CalendarEventView | null>(null);

  private request = 0;
  private unscheduledRequest = 0;

  readonly todayKey = computed(() => dayKey(this.today()));
  readonly period = computed(() => periodLabel(this.span(), this.anchor()));
  readonly days = computed(() => daysFor(this.span(), this.anchor()));
  private readonly byDay = computed(() => groupByDay(this.model()?.events ?? [], this.hidden()));

  readonly cells = computed<CalendarCell[]>(() => {
    const month = this.anchor().getMonth();
    const span = this.span();
    const byDay = this.byDay();
    const today = this.todayKey();
    return this.days().map((date) => {
      const key = dayKey(date);
      const events = (byDay.get(key) ?? []).map(toView);
      const count = events.length;
      const words = count === 0 ? 'no events' : count === 1 ? '1 event' : `${count} events`;
      return {
        key,
        date,
        inPeriod: span === 'week' || date.getMonth() === month,
        isToday: key === today,
        label: `${dayHeading(date)}${key === today ? ', today' : ''}, ${words}`,
        events,
      };
    });
  });
  readonly weeks = computed(() => chunkWeeks(this.cells()));
  /** The clicked day while it is one of the days on screen, else null (the panel closes itself after the period changes). */
  readonly selectedCell = computed(() => this.cells().find((c) => c.key === this.selectedDay()) ?? null);
  /** "Thursday 15 October 2026 · 9:00 AM to 10:00 AM" or "... · All day" for the event dialog. */
  readonly openedWhen = computed(() => {
    const view = this.openedEvent();
    return view ? `${dayHeading(parseDayKey(eventDayKey(view.event)))} · ${view.time || 'All day'}` : '';
  });
  /** The list layout: only the days that have events. */
  readonly listDays = computed(() => this.cells().filter((c) => c.events.length > 0).map((c) => ({ key: c.key, heading: dayHeading(c.date), events: c.events })));

  /** The kinds the viewer has (the server omits the ones they may not see); every kind until the first answer. */
  readonly kinds = computed<CalendarKindMeta[]>(() => {
    const allowed = this.model()?.kinds;
    return KIND_ORDER.filter((k) => !allowed || allowed.includes(k)).map(kindMeta);
  });
  readonly kindCounts = computed(() => countsByKind(this.model()?.events ?? []));
  readonly summary = computed(() => (this.loading() && !this.model() ? '' : summaryText(this.model()?.events ?? [], this.hidden(), this.period(), this.mine())));
  readonly total = computed(() => this.cells().reduce((n, c) => n + c.events.length, 0));

  readonly unscheduledItems = computed(() => this.unscheduled()?.items ?? []);
  readonly unscheduledTotal = computed(() => this.unscheduled()?.total ?? 0);
  readonly schedulePast = computed(() => !!this.scheduleDate() && isPastDay(this.scheduleDate(), this.todayKey()));
  readonly canChooseSchedule = computed(() => isDayKey(this.scheduleDate()) && !this.schedulePast());

  readonly monthCellLimit = MONTH_CELL_LIMIT;

  constructor() {
    this.load();
    this.loadUnscheduled();
  }

  // ---------- loading ----------

  load(): void {
    const request = ++this.request;
    this.today.set(new Date());
    this.loading.set(true);
    this.loadError.set(false);
    const { from, to } = rangeFor(this.span(), this.anchor());
    // Every kind is asked for and the toggles hide kinds in the page, so switching one on or off needs no new request.
    this.service.events({ from, to, mine: this.mine() }).subscribe({
      next: (model) => {
        if (request !== this.request) return;
        this.model.set(model);
        this.loading.set(false);
      },
      error: () => {
        if (request !== this.request) return;
        this.loading.set(false);
        this.loadError.set(true);
      },
    });
  }

  loadUnscheduled(): void {
    const request = ++this.unscheduledRequest;
    this.unscheduledLoading.set(true);
    this.unscheduledError.set(false);
    this.service.unscheduled(this.mine()).subscribe({
      next: (model) => {
        if (request !== this.unscheduledRequest) return;
        this.unscheduled.set(model);
        this.unscheduledLoading.set(false);
      },
      error: () => {
        if (request !== this.unscheduledRequest) return;
        this.unscheduledLoading.set(false);
        this.unscheduledError.set(true);
      },
    });
  }

  refresh(): void {
    this.load();
    this.loadUnscheduled();
  }

  // ---------- choices ----------

  private remember(): void {
    writePrefs(this.storage, { span: this.span(), layout: this.layout(), hidden: [...this.hidden()] });
  }

  setSpan(span: CalendarSpan): void {
    if (span === this.span()) return;
    this.span.set(span);
    this.keepFocusInside();
    this.remember();
    this.load();
  }

  setLayout(layout: CalendarLayout): void {
    this.layout.set(layout);
    this.remember();
  }

  setMine(mine: boolean): void {
    if (mine === this.mine()) return;
    this.mine.set(mine);
    this.refresh();
  }

  isShown(kind: CalendarEventKindConstants): boolean {
    return !this.hidden().has(kind);
  }

  toggleKind(kind: CalendarEventKindConstants): void {
    const next = new Set(this.hidden());
    if (!next.delete(kind)) next.add(kind);
    this.hidden.set(next);
    this.remember();
  }

  // ---------- moving ----------

  previous(): void {
    this.go(moveAnchor(this.span(), this.anchor(), -1));
  }

  next(): void {
    this.go(moveAnchor(this.span(), this.anchor(), 1));
  }

  goToday(): void {
    const now = new Date();
    this.today.set(now);
    this.go(now);
    this.focusedDay.set(dayKey(now));
  }

  /** Selects a day (a click, or Enter / Space on it) and lists all its events under the grid. Clicking it again closes the list. */
  selectDay(key: string): void {
    this.focusedDay.set(key);
    this.selectedDay.set(this.selectedDay() === key ? null : key);
  }

  clearSelectedDay(): void {
    this.selectedDay.set(null);
  }

  /** Opens the details dialog of one event. */
  openEvent(view: CalendarEventView): void {
    this.openedEvent.set(view);
  }

  closeEvent(): void {
    this.openedEvent.set(null);
  }

  /** Opens the week of a day (the day panel's "Show this week"). */
  openWeek(key: string): void {
    this.anchor.set(parseDayKey(key));
    this.span.set('week');
    this.focusedDay.set(key);
    this.remember();
    this.load();
  }

  private go(anchor: Date): void {
    this.anchor.set(anchor);
    this.keepFocusInside();
    this.load();
  }

  /** After the shown days change, the one focusable day must still be one of them. */
  private keepFocusInside(): void {
    const keys = this.days().map(dayKey);
    if (!keys.includes(this.focusedDay())) {
      const today = this.todayKey();
      this.focusedDay.set(keys.includes(today) ? today : keys[0]);
    }
  }

  onCellKeydown(event: KeyboardEvent, key: string): void {
    // Only the cell itself handles keys; an event link inside keeps Enter, Tab and the arrows' normal behaviour.
    if (event.target !== event.currentTarget) return;
    if (event.key === 'PageUp' || event.key === 'PageDown') {
      event.preventDefault();
      const delta = event.key === 'PageUp' ? -1 : 1;
      const moved = this.span() === 'month' ? new Date(parseDayKey(key).getFullYear(), parseDayKey(key).getMonth() + delta, 1) : addDays(parseDayKey(key), 7 * delta);
      this.focusedDay.set(dayKey(moved));
      this.go(moved);
      this.focusCell(dayKey(moved));
      return;
    }

    if (event.key === 'Enter' || event.key === ' ') {
      event.preventDefault();
      this.selectDay(key);
      return;
    }

    const target = moveFocusedDay(key, event.key);
    if (!target) return;
    event.preventDefault();
    this.focusedDay.set(target);
    if (!this.days().some((d) => dayKey(d) === target)) this.go(parseDayKey(target));
    this.focusCell(target);
  }

  private focusCell(key: string): void {
    afterNextRender(() => this.host.nativeElement.querySelector<HTMLElement>(`[data-day="${key}"]`)?.focus(), { injector: this.injector });
  }

  // ---------- scheduling ----------

  /** A candidate dropped from the Unscheduled panel onto a day. */
  onDrop(event: CdkDragDrop<string, string, UnscheduledInterviewModel>, key: string): void {
    this.dragEpoch.update((n) => n + 1);
    const item = event.item.data;
    if (!item || event.previousContainer === event.container) return;
    this.openSchedule(item, key);
  }

  /** Asks how to schedule the candidate. The day is where they were dropped; the button on a card starts from today. */
  openSchedule(item: UnscheduledInterviewModel, key?: string): void {
    this.schedulePick.set(item);
    this.scheduleDate.set(key && isDayKey(key) ? key : this.todayKey());
  }

  closeSchedule(): void {
    this.schedulePick.set(null);
  }

  /** Opens the application with the chosen form open and the day filled in (the existing Interviews section of the ticket panel). */
  choose(mode: ScheduleMode): void {
    const pick = this.schedulePick();
    if (!pick || !this.canChooseSchedule()) return;
    this.schedulePick.set(null);
    void this.router?.navigate(['/tickets', pick.ticketId], { queryParams: scheduleQueryParams(mode, this.scheduleDate()) });
  }

}
