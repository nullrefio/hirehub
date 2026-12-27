import { DatePipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Subject, catchError, debounceTime, of } from 'rxjs';
import { HotlistBulkResultModel } from '../../api/models/hotlist-bulk-result-model';
import { HotlistItemKindConstants } from '../../api/models/hotlist-item-kind-constants';
import { HotlistItemModel } from '../../api/models/hotlist-item-model';
import { HotlistModel } from '../../api/models/hotlist-model';
import { HotlistMoveDirectionConstants } from '../../api/models/hotlist-move-direction-constants';
import { Permission } from '../../core/auth/auth.models';
import { AuthService } from '../../core/auth/auth.service';
import { ButtonComponent } from '../../shared/components/button/button';
import { DataGridComponent, GridCellDirective } from '../../shared/components/data-grid/data-grid';
import { GridColumn } from '../../shared/components/data-grid/data-grid.model';
import { ExportCsvButtonComponent } from '../../shared/components/export-csv-button/export-csv-button';
import { IconComponent } from '../../shared/components/icon/icon';
import { PaginatorComponent } from '../../shared/components/paginator/paginator';
import { ToastService } from '../../shared/notifications/toast.service';
import { ConfirmService } from '../../shared/services/confirm.service';
import { EmailTemplateService } from '../../shared/services/email-template.service';
import { EmailTemplate } from '../../shared/models/email-template';
import { extractServerErrorMessage } from '../../shared/utils/http-error';
import { DEFAULT_PAGE_SIZE } from '../../shared/utils/paging';
import { HotlistFormDialogComponent } from './hotlist-form-dialog';
import { HotlistService } from './hotlist.service';
import { KIND_OPTIONS, countsText, describeSummary, itemLink, kindView, resultText, scopeLabel } from './hotlist-view';

/** The most entries one bulk call takes (the server's HotlistRules.MaxBatch). */
export const HOTLIST_BULK_MAX = 200;

/**
 * One hotlist as a grid (Chunk 59b), at `/hotlists/:id`, on the shared data grid from Chunk 59a: tick entries, then move them up or down the list, remove them or email the
 * candidates among them from an existing template. The order is the owner's, so the grid has no sort: position 1 is who to call first. Anyone who can see the list may filter, search
 * and export it; only the owner reorders, removes or edits, and only someone with Edit candidates emails. Every kind is shown as a word and an icon, never colour alone.
 * Each bulk call answers per entry, and a partial success is listed line by line.
 */
@Component({
  selector: 'app-hotlist-detail',
  standalone: true,
  imports: [DatePipe, FormsModule, RouterLink, ButtonComponent, DataGridComponent, GridCellDirective, ExportCsvButtonComponent, IconComponent, PaginatorComponent, HotlistFormDialogComponent],
  templateUrl: './hotlist-detail.html',
  styleUrl: './hotlist-detail.scss',
})
export class HotlistDetailComponent {
  private readonly service = inject(HotlistService);
  private readonly auth = inject(AuthService);
  private readonly confirm = inject(ConfirmService);
  private readonly toast = inject(ToastService);
  private readonly templates = inject(EmailTemplateService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  readonly id = this.route.snapshot.paramMap.get('id') ?? '';
  readonly hotlist = signal<HotlistModel | null>(null);
  readonly notFound = signal(false);
  readonly rows = signal<HotlistItemModel[]>([]);
  readonly loading = signal(true);
  readonly loadError = signal(false);
  readonly totalItems = signal(0);
  readonly totalPages = signal(0);
  readonly pageNumber = signal(1);
  readonly pageSize = signal(DEFAULT_PAGE_SIZE);
  readonly kind = signal<HotlistItemKindConstants | ''>('');
  readonly search = signal('');
  readonly selectedIds = signal<ReadonlySet<string>>(new Set());
  readonly busy = signal(false);
  readonly editing = signal(false);
  readonly emailTemplates = signal<EmailTemplate[]>([]);
  readonly emailTemplateId = signal('');
  /** The last bulk call, shown as "Removed 2. 1 could not be removed." with the failed lines under it. */
  readonly outcome = signal<{ text: string; failures: { targetId: string; name: string; message: string }[] } | null>(null);

  readonly kinds = KIND_OPTIONS;
  readonly kindView = kindView;
  readonly directions = HotlistMoveDirectionConstants;
  readonly bulkMax = HOTLIST_BULK_MAX;
  readonly counts = computed(() => (this.hotlist() ? countsText(this.hotlist()!) : ''));
  readonly scope = computed(() => (this.hotlist() ? scopeLabel(this.hotlist()!.shareScope) : ''));
  readonly isOwner = computed(() => this.hotlist()?.isOwner ?? false);
  readonly canEmail = computed(() => this.auth.hasPermission(Permission.EditCandidates));
  readonly selectedCount = computed(() => this.selectedIds().size);
  readonly overCap = computed(() => this.selectedCount() > HOTLIST_BULK_MAX);
  readonly filtered = computed(() => this.kind() !== '' || this.search().trim() !== '');
  readonly summary = computed(() => (this.loading() && this.rows().length === 0 ? '' : describeSummary(this.totalItems(), this.filtered())));

  readonly columns: readonly GridColumn<HotlistItemModel>[] = [
    { key: 'position', label: '#', required: true, width: '4rem', value: (r) => String(r.ordinal + 1) },
    { key: 'type', label: 'Type', value: (r) => kindView(r.kind).label, width: '8rem' },
    { key: 'name', label: 'Name', required: true, value: (r) => r.name },
    { key: 'detail', label: 'Detail', value: (r) => r.detail ?? '' },
    { key: 'email', label: 'E-mail', value: (r) => r.email ?? '' },
    { key: 'phone', label: 'Phone', value: (r) => r.phone ?? '' },
    { key: 'available', label: 'Available from', value: (r) => r.availableFrom ?? '', width: '9rem' },
    { key: 'added', label: 'Added by', value: (r) => r.addedByName ?? '' },
  ];

  readonly rowId = (row: HotlistItemModel): string => row.id;
  readonly exportPath = computed(() => `/hotlists/${this.id}/export`);

  private readonly searchTyped = new Subject<string>();

  constructor() {
    this.searchTyped.pipe(debounceTime(250), takeUntilDestroyed()).subscribe((text) => {
      this.search.set(text);
      this.pageNumber.set(1);
      this.loadItems();
    });
    this.loadList();
    this.loadItems();
    // Listing templates needs an admin permission: someone without it just gets an empty picker, not an error.
    if (this.canEmail()) {
      this.templates
        .list()
        .pipe(catchError(() => of<EmailTemplate[]>([])))
        .subscribe((t) => this.emailTemplates.set(t));
    }
  }

  loadList(): void {
    this.service.get(this.id).subscribe({
      next: (h) => this.hotlist.set(h),
      error: () => this.notFound.set(true),
    });
  }

  loadItems(): void {
    this.loading.set(true);
    this.service.items(this.id, { kind: this.kind() || null, search: this.search(), pageNumber: this.pageNumber(), pageSize: this.pageSize() }).subscribe({
      next: (page) => {
        this.rows.set(page.items);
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

  onKind(value: string): void {
    this.kind.set(KIND_OPTIONS.find((k) => k === value) ?? '');
    this.pageNumber.set(1);
    this.loadItems();
  }

  onSearch(text: string): void {
    this.searchTyped.next(text);
  }

  goToPage(page: number): void {
    this.pageNumber.set(page);
    this.loadItems();
  }

  changePageSize(size: number): void {
    this.pageSize.set(size);
    this.pageNumber.set(1);
    this.loadItems();
  }

  toggle(id: string): void {
    this.selectedIds.update((current) => {
      const next = new Set(current);
      if (!next.delete(id)) next.add(id);
      return next;
    });
  }

  selectPage(on: boolean): void {
    this.selectedIds.update((current) => {
      const next = new Set(current);
      for (const r of this.rows()) {
        if (on) next.add(r.id);
        else next.delete(r.id);
      }
      return next;
    });
  }

  clearSelection(): void {
    this.selectedIds.set(new Set());
  }

  open(row: HotlistItemModel): void {
    const link = itemLink(row);
    if (link) void this.router.navigate(link);
  }

  link(row: HotlistItemModel): string[] | null {
    return itemLink(row);
  }

  move(direction: HotlistMoveDirectionConstants): void {
    if (!this.isOwner() || this.busy() || this.selectedCount() === 0 || this.overCap()) return;
    this.busy.set(true);
    this.service.moveItems(this.id, [...this.selectedIds()], direction).subscribe({
      next: () => {
        this.busy.set(false);
        this.outcome.set({ text: `Moved ${this.selectedCount()} ${this.selectedCount() === 1 ? 'entry' : 'entries'}.`, failures: [] });
        this.loadItems();
      },
      error: (err) => this.fail(err, "Couldn't move the entries."),
    });
  }

  async removeSelected(): Promise<void> {
    if (!this.isOwner() || this.busy() || this.selectedCount() === 0 || this.overCap()) return;
    const n = this.selectedCount();
    const ok = await this.confirm.confirm({
      title: `Remove ${n} ${n === 1 ? 'entry' : 'entries'}?`,
      message: 'They come off this hotlist only. The candidates, jobs and contacts themselves are not deleted.',
      confirmLabel: 'Remove',
      destructive: true,
    });
    if (!ok) return;
    this.busy.set(true);
    this.service.removeItems(this.id, [...this.selectedIds()]).subscribe({
      next: (r) => this.finished('Removed', r, true),
      error: (err) => this.fail(err, "Couldn't remove the entries."),
    });
  }

  sendEmail(): void {
    if (!this.canEmail() || this.busy() || this.selectedCount() === 0 || this.overCap() || !this.emailTemplateId()) return;
    this.busy.set(true);
    this.service.email(this.id, { itemIds: [...this.selectedIds()], emailTemplateId: this.emailTemplateId() }).subscribe({
      next: (r) => this.finished('Emailed', r, false),
      error: (err) => this.fail(err, "Couldn't send the email."),
    });
  }

  dismissOutcome(): void {
    this.outcome.set(null);
  }

  saved(h: HotlistModel): void {
    this.editing.set(false);
    this.hotlist.set(h);
  }

  async deleteList(): Promise<void> {
    const h = this.hotlist();
    if (!h || !h.isOwner) return;
    const ok = await this.confirm.confirmDelete(`hotlist "${h.name}"`, 'The people, jobs and contacts on it are not deleted, only the list.');
    if (!ok) return;
    this.service.delete(h.id).subscribe({
      next: () => {
        this.toast.success('Hotlist deleted.');
        void this.router.navigate(['/hotlists']);
      },
      error: (err) => this.toast.error(extractServerErrorMessage(err, "Couldn't delete the hotlist.")),
    });
  }

  private finished(verb: string, result: HotlistBulkResultModel, clear: boolean): void {
    this.busy.set(false);
    this.outcome.set({
      text: resultText(verb, result),
      failures: result.items.filter((i) => !i.succeeded).map((i) => ({ targetId: i.targetId, name: i.name ?? 'An entry', message: i.message ?? 'Failed.' })),
    });
    if (clear) this.clearSelection();
    this.loadList();
    this.loadItems();
  }

  private fail(err: unknown, fallback: string): void {
    this.busy.set(false);
    this.toast.error(extractServerErrorMessage(err, fallback));
  }
}
