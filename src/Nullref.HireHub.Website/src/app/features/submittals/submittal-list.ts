import { DatePipe } from '@angular/common';
import { Component, EventEmitter, Input, OnChanges, OnInit, Output, SimpleChanges, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Subject, debounceTime } from 'rxjs';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { SubmittalListItemModel } from '../../api/models/submittal-list-item-model';
import { SubmittalModel } from '../../api/models/submittal-model';
import { SubmittalStatusConstants } from '../../api/models/submittal-status-constants';
import { Permission } from '../../core/auth/auth.models';
import { AuthService } from '../../core/auth/auth.service';
import { ButtonComponent } from '../../shared/components/button/button';
import { IconComponent } from '../../shared/components/icon/icon';
import { ExportCsvButtonComponent } from '../../shared/components/export-csv-button/export-csv-button';
import { PaginatorComponent } from '../../shared/components/paginator/paginator';
import { SkeletonTableComponent } from '../../shared/components/skeleton/skeleton-table';
import { ExportParams } from '../../shared/utils/csv-export';
import { DEFAULT_PAGE_SIZE } from '../../shared/utils/paging';
import { SubmittalService } from './submittal.service';
import { SubmittalStatusDialogComponent } from './submittal-status-dialog';
import { ListFilters, NO_FILTERS, buildQuery, describeResult, noReplyText, placeText, waitedText } from './submittal-list-view';
import { STATUS_OPTIONS, statusView } from './submittal-view';

/**
 * The Submittals list (Chunk 58b): every candidate sent to a client, with the contact, when, how long it has waited and what the client said. Used by the Submittals page (all clients) and by the
 * Submittals tab of a client page (`clientId` fixed). A submittal the client has not answered within the company's window (Company.SubmittalFeedbackHours, 48 hours by default) carries the mark
 * "No reply 3d": words plus an icon, never colour alone. Quick filters Mine / Awaiting client / No reply / This week, a status filter and a search. Someone who may move cards can record the client's
 * answer (or withdraw a stale one) from the row; the server checks the permission and the job again.
 *
 * The list shows no rate (its CSV export adds the presented rates for someone who holds View rates; the server decides). The host reads the filters from the address (page) or starts with none (tab) and is told when they change (`filtersChange`).
 */
@Component({
  selector: 'app-submittal-list',
  standalone: true,
  imports: [DatePipe, FormsModule, RouterLink, ButtonComponent, ExportCsvButtonComponent, IconComponent, PaginatorComponent, SkeletonTableComponent, SubmittalStatusDialogComponent],
  templateUrl: './submittal-list.html',
  styleUrl: './submittal-list.scss',
})
export class SubmittalListComponent implements OnInit, OnChanges {
  private readonly service = inject(SubmittalService);
  private readonly auth = inject(AuthService);

  /** Narrows the list to one client's facilities (the client page's tab, or a link from its Summary). */
  @Input() clientId: string | null = null;
  /** The filters to start with (read from the address by the page). */
  @Input() initialFilters: ListFilters = NO_FILTERS;
  @Output() filtersChange = new EventEmitter<ListFilters>();

  readonly statuses = STATUS_OPTIONS;
  readonly statusView = statusView;

  readonly filters = signal<ListFilters>(NO_FILTERS);
  readonly loading = signal(true);
  readonly loadError = signal(false);
  readonly items = signal<SubmittalListItemModel[]>([]);
  readonly totalItems = signal(0);
  readonly totalPages = signal(0);
  readonly pageNumber = signal(1);
  readonly pageSize = signal(DEFAULT_PAGE_SIZE);
  /** The row whose client response is being recorded. */
  readonly answering = signal<SubmittalListItemModel | null>(null);

  readonly summary = computed(() => (this.loading() && this.items().length === 0 ? '' : describeResult(this.totalItems(), this.filters())));
  readonly canAnswer = computed(() => this.auth.hasPermission(Permission.MoveTicketStage));
  /** The row as the response dialog needs it: only the fields it reads. */
  readonly answeringSubmittal = computed<SubmittalModel | null>(() => {
    const row = this.answering();
    return row
      ? {
          id: row.id,
          ticketId: row.ticketId,
          contactName: row.contactName,
          submittedAt: row.submittedAt,
          submittedByUserId: row.submittedByUserId,
          status: row.status,
          canViewRates: false,
          clientResponseNote: row.clientResponseNote,
        }
      : null;
  });

  /** Chunk 59c: the export is every submittal matching the filters on screen (and the client the page is narrowed to), not just this page. Read when the button is pressed, so "This week" is the week of the click. */
  readonly exportParams = (): ExportParams => {
    const q = buildQuery(this.filters(), this.clientId, { pageNumber: 1, pageSize: 1 }, new Date());
    return { Mine: q.mine, Awaiting: q.awaiting, NoReply: q.noReply, Status: q.status, ClientId: q.clientId, From: q.from, To: q.to, Search: q.search };
  };

  private readonly searchTyped = new Subject<string>();

  constructor() {
    this.searchTyped.pipe(debounceTime(250), takeUntilDestroyed()).subscribe((text) => this.change({ search: text }));
  }

  ngOnInit(): void {
    this.filters.set({ ...NO_FILTERS, ...this.initialFilters });
    this.load();
  }

  /** The host dropped or changed the client narrowing: start again from the first page. */
  ngOnChanges(changes: SimpleChanges): void {
    if (changes['clientId'] && !changes['clientId'].firstChange) {
      this.pageNumber.set(1);
      this.load();
    }
  }

  load(): void {
    this.loading.set(true);
    this.service.list(buildQuery(this.filters(), this.clientId, { pageNumber: this.pageNumber(), pageSize: this.pageSize() }, new Date())).subscribe({
      next: (page) => {
        this.items.set(page.items);
        this.totalItems.set(page.totalItems);
        this.totalPages.set(page.totalPages);
        this.loadError.set(false);
        this.loading.set(false);
      },
      error: () => {
        this.loadError.set(true);
        this.loading.set(false);
      },
    });
  }

  /** Applies a change to the filters, goes back to the first page and reloads. */
  change(patch: Partial<ListFilters>): void {
    const next = { ...this.filters(), ...patch };
    this.filters.set(next);
    this.pageNumber.set(1);
    this.filtersChange.emit(next);
    this.load();
  }

  toggle(key: 'mine' | 'awaiting' | 'noReply' | 'thisWeek'): void {
    this.change({ [key]: !this.filters()[key] });
  }

  onSearch(text: string): void {
    this.searchTyped.next(text);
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

  noReply(item: SubmittalListItemModel): string | null {
    return noReplyText(item, new Date());
  }

  place(item: SubmittalListItemModel): string {
    return placeText(item);
  }

  waited(item: SubmittalListItemModel): string {
    return waitedText(item, new Date());
  }

  answered(): void {
    this.answering.set(null);
    this.load();
  }

  statusOf(value: string): SubmittalStatusConstants | '' {
    return value as SubmittalStatusConstants | '';
  }
}
