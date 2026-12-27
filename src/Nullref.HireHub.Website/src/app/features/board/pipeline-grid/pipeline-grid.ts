import { Component, computed, effect, inject, input, output, signal, untracked } from '@angular/core';
import { catchError, of } from 'rxjs';
import { TicketGridChipConstants } from '../../../api/models/ticket-grid-chip-constants';
import { TicketGridRowModel } from '../../../api/models/ticket-grid-row-model';
import { BoardCardColorModeConstants } from '../../../api/models/board-card-color-mode-constants';
import { DataGridComponent, GridCellDirective } from '../../../shared/components/data-grid/data-grid';
import { GridCellEdit, GridColumn, GridOption, GridSort } from '../../../shared/components/data-grid/data-grid.model';
import { IconComponent } from '../../../shared/components/icon/icon';
import { ColourContext } from '../../../shared/components/kanban-card/card-colour';
import { slaClock } from '../../../shared/components/kanban-card/sla-clock';
import { PaginatorComponent } from '../../../shared/components/paginator/paginator';
import { ExportCsvButtonComponent } from '../../../shared/components/export-csv-button/export-csv-button';
import { ExportParams } from '../../../shared/utils/csv-export';
import { CustomField } from '../../../shared/models/custom-field';
import { SavedView } from '../../../shared/models/saved-view';
import { Ticket } from '../../../shared/models/ticket';
import { PatchTicketFieldsPayload } from '../../../shared/models/ticket-grid';
import { ToastService } from '../../../shared/notifications/toast.service';
import { SavedViewService } from '../../../shared/services/saved-view.service';
import { LookupOption, TicketLookupService } from '../../../shared/services/ticket-lookup.service';
import { extractServerErrorMessage } from '../../../shared/utils/http-error';
import { assignAvatarColors } from '../../../shared/utils/user-avatar';
import { CustomFieldService } from '../../admin/custom-fields/custom-field.service';
import { TicketService } from '../ticket.service';
import {
  DEFAULT_GRID_KEYS,
  DUE_FIRST_SORT,
  buildGridColumns,
  customFieldIdOf,
  daysInStageOf,
  effectiveSort,
  isPastTarget,
  orderToSort,
  readPrefs,
  rowAccentFor,
  sortToOrder,
  writePrefs,
} from './grid-columns';

/** What narrows the grid: exactly what narrows the board (Chunk 59a), so the two show the same tickets. */
export interface PipelineGridFilters {
  savedViewId: string | null;
  clientId: string | null;
  facilityId: string | null;
  pipelineId: string | null;
  assigneeIds: string[];
  unassigned: boolean;
  blockedOnly: boolean;
  flaggedOnly: boolean;
  chip: TicketGridChipConstants | null;
  colorMode: BoardCardColorModeConstants | null;
  search: string;
}

const DEFAULT_PAGE_SIZE = 20;

/**
 * The Pipeline grid (Chunk 59a): the board's tickets as table rows, one page at a time from GET /tickets/grid, with inline edits for the few fields
 * PATCH /tickets/{id}/fields allows. The board owns the filters, the selection (and its bulk bar), stage moves and the ticket panel; this component
 * owns the page, the sort, the columns and the cell editors.
 *
 * Columns and sort are remembered on the viewer's own saved view (PUT /saved-views/{id}/grid-state). For anything else (no view, or a company-shared
 * view someone else owns) they are remembered on this device.
 */
@Component({
  selector: 'app-pipeline-grid',
  standalone: true,
  imports: [DataGridComponent, ExportCsvButtonComponent, GridCellDirective, IconComponent, PaginatorComponent],
  templateUrl: './pipeline-grid.html',
  styleUrl: './pipeline-grid.scss',
})
export class PipelineGridComponent {
  readonly filters = input.required<PipelineGridFilters>();
  /** Bumped by the board after anything that changes the tickets (a move, a bulk move, a panel save): the grid reloads its page. */
  readonly refresh = input(0);
  /** The saved view that is on (for its remembered columns), or null. */
  readonly view = input<SavedView | null>(null);
  readonly currentUserId = input<string | null>(null);
  readonly canEdit = input(false);
  readonly canMoveStage = input(false);
  readonly colour = input.required<ColourContext>();
  readonly selectedIds = input<ReadonlySet<string>>(new Set());
  /** The stages a row may move to (its own stage and the ones the workflow allows). */
  readonly stageOptionsFor = input<(row: TicketGridRowModel) => GridOption[]>(() => []);

  readonly ticketOpened = output<string>();
  readonly selectionToggled = output<string>();
  readonly pageSelected = output<{ ids: string[]; checked: boolean }>();
  readonly stageMoveRequested = output<{ ticketId: string; stageId: string }>();
  /** A ticket was changed by an inline edit: the board merges it into its own copy. */
  readonly ticketChanged = output<Ticket>();
  /** The viewer's own view got new columns or a new sort. */
  readonly viewSaved = output<SavedView>();

  private readonly tickets = inject(TicketService);
  private readonly savedViews = inject(SavedViewService);
  private readonly lookup = inject(TicketLookupService);
  private readonly customFieldService = inject(CustomFieldService);
  private readonly toast = inject(ToastService);

  protected readonly rows = signal<TicketGridRowModel[]>([]);
  protected readonly loading = signal(true);
  protected readonly failed = signal(false);
  protected readonly pageNumber = signal(1);
  protected readonly pageSize = signal(DEFAULT_PAGE_SIZE);
  protected readonly totalItems = signal(0);
  protected readonly totalPages = signal(1);
  private readonly customFields = signal<CustomField[]>([]);
  /** The viewer's pick, when they have made one this visit (or it was remembered): null = the view's / the default. */
  private readonly localColumns = signal<string[] | null>(null);
  private readonly localSort = signal<string | null>(null);
  private request = 0;
  private lastKey = '';
  private lastViewKey: string | null = '\u0000';

  /** The view is the viewer's own: its columns and sort are saved on it. */
  protected readonly ownsView = computed(() => {
    const view = this.view();
    const me = this.currentUserId();
    return !!view && !!me && view.ownerUserId === me;
  });

  protected readonly columns = computed<GridColumn<TicketGridRowModel>[]>(() =>
    buildGridColumns({
      canEdit: this.canEdit(),
      canMoveStage: this.canMoveStage(),
      stageOptions: this.stageOptionsFor(),
      userOptions: this.userOptions(),
      customFields: this.customFields(),
      now: () => new Date(),
    }),
  );
  private readonly userOptions = computed<GridOption[]>(() => this.lookup.userOptions().map((u: LookupOption) => ({ value: u.id, label: u.name })));

  protected readonly visibleKeys = computed<string[]>(() => {
    const own = this.localColumns();
    if (own) return own;
    const saved = this.view()?.gridColumns;
    return saved && saved.length > 0 ? saved : [...DEFAULT_GRID_KEYS];
  });
  protected readonly defaultKeys = [...DEFAULT_GRID_KEYS];
  private readonly orderText = computed<string | null>(() => this.localSort() ?? this.view()?.gridSort ?? null);
  protected readonly sort = computed<GridSort>(() => effectiveSort(orderToSort(this.orderText())));
  protected readonly persistNote = computed(() => {
    const view = this.view();
    if (this.ownsView()) return `Columns and sort are saved on your view "${view?.name}".`;
    return view
      ? `"${view.name}" belongs to someone else, so your columns and sort are kept on this device.`
      : 'Columns and sort are kept on this device. Choose one of your own views to save them there.';
  });

  /** Chunk 59c: the export asks for the same rows the grid shows (its filters and sort, every page) in the columns on screen, in the order shown. Read when the button is pressed. */
  protected readonly exportParams = (): ExportParams => {
    const f = this.filters();
    return {
      SavedViewId: f.savedViewId,
      ClientId: f.clientId,
      FacilityId: f.facilityId,
      PipelineId: f.pipelineId,
      AssigneeIds: f.assigneeIds,
      Unassigned: f.unassigned,
      BlockedOnly: f.blockedOnly,
      FlaggedOnly: f.flaggedOnly,
      Chip: f.chip,
      ColorMode: f.colorMode,
      Search: f.search.trim(),
      Order: this.orderText(),
      Columns: this.visibleKeys().join(','),
    };
  };

  private readonly assigneeColors = computed(() => assignAvatarColors(this.rows().map((r) => r.assignedToUserId).filter((id): id is string => !!id)));
  protected readonly rowId = (row: TicketGridRowModel): string => row.ticketId;
  protected readonly accent = (row: TicketGridRowModel) =>
    rowAccentFor(row, this.colour(), row.assignedToUserId ? this.assigneeColors().get(row.assignedToUserId) : undefined);
  protected readonly daysText = (row: TicketGridRowModel): string => `${daysInStageOf(row, new Date())} d`;
  protected readonly pastTarget = isPastTarget;
  /** Chunk 60a: the SLA clock of a row for the Due cell (words and an icon), or null when the stage has none. */
  protected readonly dueClock = (row: TicketGridRowModel) => slaClock(row.signals?.dueAt, new Date());
  /** The grid is sorted soonest-due first. */
  protected readonly dueFirst = computed(() => this.sort().key === DUE_FIRST_SORT.key && this.sort().direction === DUE_FIRST_SORT.direction);

  constructor() {
    this.customFieldService
      .list()
      .pipe(catchError(() => of<CustomField[]>([])))
      .subscribe((fields) => this.customFields.set(fields));

    // The view changed: what the viewer picked for the old one no longer applies; read what is remembered for this one.
    effect(() => {
      const view = this.view();
      const key = view?.id ?? null;
      untracked(() => {
        if (key === this.lastViewKey) return;
        this.lastViewKey = key;
        if (view && this.ownsView()) {
          this.localColumns.set(null);
          this.localSort.set(null);
        } else {
          const prefs = readPrefs(key);
          this.localColumns.set(prefs.columns);
          this.localSort.set(prefs.sort);
        }
      });
    });

    // Anything that changes the rows: filters, sort, page, size, a refresh from the board. A new filter or sort starts again at page 1.
    effect(() => {
      const key = JSON.stringify([this.filters(), this.orderText()]);
      const page = this.pageNumber();
      this.pageSize();
      this.refresh();
      untracked(() => {
        if (key !== this.lastKey) {
          this.lastKey = key;
          if (page !== 1) {
            this.pageNumber.set(1);
            return; // the page change runs this effect again
          }
        }
        this.load();
      });
    });
  }

  private load(): void {
    const request = ++this.request;
    const f = this.filters();
    this.loading.set(true);
    this.tickets
      .getGrid({
        savedViewId: f.savedViewId,
        clientId: f.clientId,
        facilityId: f.facilityId,
        pipelineId: f.pipelineId,
        assigneeIds: f.assigneeIds,
        unassigned: f.unassigned,
        blockedOnly: f.blockedOnly,
        flaggedOnly: f.flaggedOnly,
        chip: f.chip,
        colorMode: f.colorMode,
        search: f.search,
        order: this.orderText(),
        pageNumber: this.pageNumber(),
        pageSize: this.pageSize(),
      })
      .subscribe({
        next: (page) => {
          if (request !== this.request) return;
          this.rows.set(page.items);
          this.totalItems.set(page.totalItems);
          this.totalPages.set(Math.max(1, page.totalPages));
          this.failed.set(false);
          this.loading.set(false);
          // The last page can vanish under the viewer (rows moved away): go to the new last page.
          if (page.items.length === 0 && page.totalPages > 0 && this.pageNumber() > page.totalPages) this.pageNumber.set(page.totalPages);
        },
        error: (err) => {
          if (request !== this.request) return;
          this.loading.set(false);
          this.failed.set(true);
          this.toast.error(extractServerErrorMessage(err, "Couldn't load the grid."));
        },
      });
  }

  // --- Sort and columns ---

  protected onSort(sort: GridSort | null): void {
    this.remember(null, sortToOrder(sort), 'sort');
  }

  /** Chunk 60a, "Due first": sorts soonest-due first, and shows the Due column so the order can be read; pressed again, it goes back to the default sort. */
  protected toggleDueFirst(): void {
    if (this.dueFirst()) {
      this.onSort(null);
      return;
    }
    const keys = this.visibleKeys();
    if (!keys.includes(DUE_FIRST_SORT.key)) {
      const after = keys.indexOf('daysInStage');
      const next = [...keys];
      next.splice(after >= 0 ? after + 1 : next.length, 0, DUE_FIRST_SORT.key);
      this.onColumns(next);
    }
    this.onSort(DUE_FIRST_SORT);
  }

  protected onColumns(keys: string[]): void {
    this.remember(keys, undefined, 'columns');
  }

  /** Saves the choice: on the viewer's own view when there is one, else on this device. `undefined` leaves that half as it was. */
  private remember(columns: string[] | null, sort: string | null | undefined, changed: 'columns' | 'sort'): void {
    // The half the viewer did not touch keeps what it was, including "not chosen" (null), so a sort change never pins the default columns.
    const nextColumns = changed === 'columns' ? columns : (this.localColumns() ?? this.view()?.gridColumns ?? null);
    const nextSort = changed === 'sort' ? sort ?? null : this.orderText();
    const view = this.view();
    if (changed === 'columns') this.localColumns.set(nextColumns);
    else this.localSort.set(nextSort);
    if (view && this.ownsView()) {
      this.savedViews.saveGridState(view.id, { columns: nextColumns, sort: nextSort }).subscribe({
        next: (saved) => this.viewSaved.emit(saved),
        error: (err) => this.toast.error(extractServerErrorMessage(err, "Couldn't save the grid columns on your view.")),
      });
    } else {
      writePrefs(view?.id ?? null, { columns: nextColumns, sort: nextSort });
    }
  }

  // --- Inline edits ---

  protected onEdit(edit: GridCellEdit<TicketGridRowModel>): void {
    const row = edit.row;
    const key = edit.column.key;
    if (key === 'stage') {
      if (edit.value && edit.value !== row.stageId) this.stageMoveRequested.emit({ ticketId: row.ticketId, stageId: edit.value });
      return;
    }
    const body = this.bodyFor(key, edit.value);
    if (!body) return;
    this.tickets.patchFields(row.ticketId, body).subscribe({
      next: (ticket) => {
        this.rows.update((rows) => rows.map((r) => (r.ticketId === row.ticketId ? this.merge(r, ticket) : r)));
        this.ticketChanged.emit(ticket);
      },
      error: (err) => {
        this.toast.error(extractServerErrorMessage(err, `Couldn't save ${edit.column.label.toLowerCase()} for ${row.candidateName}.`));
        this.rows.update((rows) => [...rows]); // show the old value again
      },
    });
  }

  private bodyFor(key: string, value: string): PatchTicketFieldsPayload | null {
    if (key === 'assignee') return value ? { assignedToUserId: value } : { clearAssignee: true };
    if (key === 'blocked') {
      if (value && (value.length < 3 || value.length > 280)) {
        this.toast.error('A blocked reason is 3 to 280 characters. Clear the box to unblock.');
        return null;
      }
      return { blockedReason: value };
    }
    const fieldId = customFieldIdOf(key);
    return fieldId ? { customFieldValues: { [fieldId]: value || null } } : null;
  }

  /** The saved ticket's editable fields folded into the row (the rest of the row is read-only here and unchanged). */
  private merge(row: TicketGridRowModel, ticket: Ticket): TicketGridRowModel {
    const assigned = ticket.assignedToUserId ?? null;
    return {
      ...row,
      assignedToUserId: assigned,
      assignedToName: assigned ? (this.lookup.userName(assigned) ?? row.assignedToName ?? null) : null,
      blockedReason: ticket.blockedReason ?? null,
      customFieldValues: { ...row.customFieldValues, ...(ticket.customFieldValues ?? {}) },
    };
  }

  // --- Paging ---

  protected goToPage(page: number): void {
    this.pageNumber.set(page);
  }

  protected changePageSize(size: number): void {
    this.pageSize.set(size);
    this.pageNumber.set(1);
  }

  protected onSelectAll(checked: boolean): void {
    this.pageSelected.emit({ ids: this.rows().map((r) => r.ticketId), checked });
  }

  protected open(row: TicketGridRowModel, event: Event): void {
    event.preventDefault();
    this.ticketOpened.emit(row.ticketId);
  }
}
