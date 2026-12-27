import { Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { catchError, of, timer } from 'rxjs';
import { QueueCountsModel } from '../../api/models/queue-counts-model';
import { QueueItemModel } from '../../api/models/queue-item-model';
import { AuthService } from '../../core/auth/auth.service';
import { DataGridComponent, GridCellDirective } from '../../shared/components/data-grid/data-grid';
import { GridColumn } from '../../shared/components/data-grid/data-grid.model';
import { HintComponent } from '../../shared/components/hint/hint';
import { IconComponent } from '../../shared/components/icon/icon';
import { PaginatorComponent } from '../../shared/components/paginator/paginator';
import { ScopeBannerComponent } from '../../shared/components/scope-banner/scope-banner';
import { SavedView } from '../../shared/models/saved-view';
import { SavedViewService } from '../../shared/services/saved-view.service';
import { ToastService } from '../../shared/notifications/toast.service';
import { NO_CLIENT_SCOPE, clientScopeParams, describeClientScope, isClientScopeActive, readClientScope } from '../../shared/utils/client-scope';
import { DEFAULT_PAGE_SIZE } from '../../shared/utils/paging';
import { QueueService } from './queue.service';
import {
  QUEUE_ORDER,
  QueueSelection,
  countOf,
  defaultSelection,
  dueClock,
  dueText,
  isAvailable,
  queueMeta,
  queueQueryParams,
  railLabel,
  readQueueParams,
  sameSelection,
  selectionKey,
  summaryText,
} from './queue-view';
import { PageHelpComponent } from '../../shared/components/page-help/page-help';

/** How often the rail's counts are read again while the page is open. */
export const COUNTS_REFRESH_MS = 60_000;

/**
 * The Queues page (Chunk 60b), at `/queues`: "what needs me, most urgent first?". A left rail lists seven fixed queues (not contacted, awaiting client, past target, interviews not scheduled,
 * feedback owed, credentials expiring, ending soon) and the saved views the viewer pinned, each with a live count; choosing one opens its tickets in a grid, earliest due time first. "Mine" narrows
 * the counts and the list to the viewer's own tickets (My Desk links here with it on). The address carries the queue, "mine" and any client narrowing (`?queue=PastTarget&mine=1&clientId=`), so a link
 * from another page lands on exactly the rows it counted. The server decides what the viewer may see; a queue it does not send is not in the rail. A count is words and a number, never colour alone.
 */
@Component({
  selector: 'app-queues-page',
  standalone: true,
  imports: [PageHelpComponent, FormsModule, RouterLink, DataGridComponent, GridCellDirective, HintComponent, IconComponent, PaginatorComponent, ScopeBannerComponent],
  templateUrl: './queues-page.html',
  styleUrl: './queues-page.scss',
})
export class QueuesPageComponent {
  private readonly service = inject(QueueService);
  private readonly savedViews = inject(SavedViewService);
  private readonly auth = inject(AuthService);
  private readonly toast = inject(ToastService, { optional: true });
  private readonly route = inject(ActivatedRoute, { optional: true });
  private readonly router = inject(Router, { optional: true });

  private readonly get = (name: string) => this.route?.snapshot?.queryParamMap?.get(name) ?? null;
  private readonly initial = readQueueParams(this.get);

  readonly mine = signal(this.initial.mine);
  readonly scope = signal(readClientScope(this.get));
  readonly scopeActive = computed(() => isClientScopeActive(this.scope()));
  readonly scopeLabel = computed(() => describeClientScope(this.scope()));
  readonly counts = signal<QueueCountsModel | null>(null);
  readonly countsError = signal(false);
  readonly selection = signal<QueueSelection | null>(this.initial.selection);
  readonly items = signal<QueueItemModel[]>([]);
  readonly loading = signal(true);
  readonly loadError = signal(false);
  readonly totalItems = signal(0);
  readonly totalPages = signal(0);
  readonly pageNumber = signal(1);
  readonly pageSize = signal(DEFAULT_PAGE_SIZE);
  readonly views = signal<SavedView[]>([]);
  readonly pinChoice = signal('');
  readonly pinning = signal(false);
  /** The clock the Due column reads; moved forward with every load so a page left open keeps counting. */
  readonly now = signal(new Date());

  private request = 0;

  /** The fixed queues the server sent, in display order. */
  readonly fixed = computed(() => QUEUE_ORDER.filter((k) => countOf(this.counts(), k) !== null).map((k) => ({ ...queueMeta(k), count: countOf(this.counts(), k) ?? 0 })));
  readonly pinned = computed(() => this.counts()?.pinned ?? []);
  /** The viewer's own board views that are not pinned yet: what the "Pin a saved view" box offers. */
  readonly pinnable = computed(() => {
    const me = this.auth.currentUser()?.userId;
    const pinnedIds = new Set(this.pinned().map((p) => p.savedViewId));
    return this.views().filter((v) => !!me && v.ownerUserId === me && !pinnedIds.has(v.id));
  });

  readonly title = computed(() => {
    const selection = this.selection();
    if (!selection) return 'Queues';
    if (selection.type === 'kind') return queueMeta(selection.kind).label;
    return this.pinned().find((p) => p.savedViewId === selection.id)?.name ?? 'Saved view';
  });
  readonly rule = computed(() => {
    const selection = this.selection();
    if (!selection) return '';
    return selection.type === 'kind' ? queueMeta(selection.kind).rule : 'Your saved board view, with its tickets in the order they come due.';
  });
  readonly emptyText = computed(() => {
    const selection = this.selection();
    return selection?.type === 'kind' ? queueMeta(selection.kind).empty : 'No ticket matches this view.';
  });
  readonly summary = computed(() => (this.loading() && this.items().length === 0 ? '' : summaryText(this.totalItems(), this.mine())));
  readonly isView = computed(() => this.selection()?.type === 'view');

  readonly columns: readonly GridColumn<QueueItemModel>[] = [
    { key: 'candidate', label: 'Candidate', required: true, value: (r) => r.row.candidateName, width: '12rem' },
    { key: 'job', label: 'Job', value: (r) => r.row.jobTitle },
    { key: 'facility', label: 'Facility', value: (r) => r.row.facilityName ?? '' },
    { key: 'stage', label: 'Stage', value: (r) => r.row.stageName },
    { key: 'due', label: 'Due', value: (r) => dueText(r, this.now()), width: '9rem' },
    { key: 'detail', label: 'Why it is here', value: (r) => r.detail },
    { key: 'assignee', label: 'Assignee', value: (r) => r.row.assignedToName ?? '' },
  ];

  readonly rowId = (row: QueueItemModel): string => row.row.ticketId;
  readonly railLabel = railLabel;
  readonly selectionKey = selectionKey;
  readonly dueClock = (row: QueueItemModel) => dueClock(row, this.now());

  constructor() {
    this.savedViews
      .listBoardViews()
      .pipe(catchError(() => of<SavedView[]>([])))
      .subscribe((v) => this.views.set(v));
    this.loadCounts(true);
    // "Live" counts: read again once a minute while the page is open (the list itself reloads on the Refresh button or a new choice).
    timer(COUNTS_REFRESH_MS, COUNTS_REFRESH_MS)
      .pipe(takeUntilDestroyed())
      .subscribe(() => this.loadCounts(false));
  }

  isSelected(selection: QueueSelection): boolean {
    return sameSelection(this.selection(), selection);
  }

  kindSelection(kind: (typeof QUEUE_ORDER)[number]): QueueSelection {
    return { type: 'kind', kind };
  }

  viewSelection(id: string): QueueSelection {
    return { type: 'view', id };
  }

  /** Reads the rail. On the first load it also picks the queue to open when the address named none (or named one the viewer cannot work). */
  loadCounts(first: boolean): void {
    this.service
      .counts({ mine: this.mine(), clientId: this.scope().clientId })
      .pipe(catchError(() => of(null)))
      .subscribe((counts) => {
        if (!counts) {
          this.countsError.set(true);
          if (first) this.loading.set(false);
          return;
        }
        this.countsError.set(false);
        this.counts.set(counts);
        const current = this.selection();
        if (!current || !isAvailable(counts, current)) {
          this.selection.set(defaultSelection(counts));
          if (!first) this.pageNumber.set(1);
          this.writeAddress();
          this.load();
        } else if (first) {
          this.load();
        }
      });
  }

  select(selection: QueueSelection): void {
    if (this.isSelected(selection)) return;
    this.selection.set(selection);
    this.pageNumber.set(1);
    this.writeAddress();
    this.load();
  }

  setMine(mine: boolean): void {
    if (this.mine() === mine) return;
    this.mine.set(mine);
    this.pageNumber.set(1);
    this.writeAddress();
    this.loadCounts(true);
  }

  clearScope(): void {
    this.scope.set(NO_CLIENT_SCOPE);
    this.pageNumber.set(1);
    this.writeAddress();
    this.loadCounts(true);
  }

  refresh(): void {
    this.loadCounts(false);
    this.load();
  }

  goToPage(page: number): void {
    this.pageNumber.set(page);
    this.load();
  }

  changePageSize(size: number): void {
    this.pageSize.set(size);
    this.pageNumber.set(1);
    this.load();
  }

  load(): void {
    const selection = this.selection();
    if (!selection) {
      this.items.set([]);
      this.totalItems.set(0);
      this.totalPages.set(0);
      this.loading.set(false);
      return;
    }

    const request = ++this.request;
    this.loading.set(true);
    const query = { mine: this.mine(), clientId: this.scope().clientId, pageNumber: this.pageNumber(), pageSize: this.pageSize() };
    const call = selection.type === 'kind' ? this.service.list(selection.kind, query) : this.service.listView(selection.id, query);
    call.subscribe({
      next: (page) => {
        if (request !== this.request) return;
        this.now.set(new Date());
        this.items.set(page.items);
        this.totalItems.set(page.totalItems);
        this.totalPages.set(page.totalPages);
        this.loadError.set(false);
        this.loading.set(false);
      },
      error: () => {
        if (request !== this.request) return;
        this.loadError.set(true);
        this.loading.set(false);
      },
    });
  }

  pin(): void {
    const id = this.pinChoice();
    if (!id || this.pinning()) return;
    this.setPinned(id, true, 'Pinned as a queue.');
  }

  unpinSelected(): void {
    const selection = this.selection();
    if (selection?.type === 'view') this.setPinned(selection.id, false, 'Removed from the queues.');
  }

  private setPinned(id: string, pinned: boolean, success: string): void {
    this.pinning.set(true);
    this.savedViews.saveQueuePin(id, pinned).subscribe({
      next: (view) => {
        this.pinning.set(false);
        this.pinChoice.set('');
        this.views.update((all) => all.map((v) => (v.id === view.id ? { ...v, queuePinned: view.queuePinned } : v)));
        this.toast?.success(success);
        this.loadCounts(false);
      },
      error: (error: { error?: { code?: string; detail?: string } }) => {
        this.pinning.set(false);
        this.toast?.error(error?.error?.code === 'queue_pin_limit' ? 'You can pin at most 10 views as queues. Unpin one first.' : "Couldn't change the pin. Try again.");
      },
    });
  }

  /** Puts the queue, "mine" and the client narrowing in the address without adding a history entry for every click. */
  private writeAddress(): void {
    void this.router?.navigate([], {
      relativeTo: this.route,
      queryParams: { ...queueQueryParams(this.selection(), this.mine()), ...clientScopeParams(this.scope()) },
      replaceUrl: true,
    });
  }
}
