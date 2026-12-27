import { HttpErrorResponse } from '@angular/common/http';
import { Component, computed, inject, signal } from '@angular/core';
import { SourceSpendCellModel } from '../../../api/models/source-spend-cell-model';
import { Permission } from '../../../core/auth/auth.models';
import { AuthService } from '../../../core/auth/auth.service';
import { ButtonComponent } from '../../../shared/components/button/button';
import { DataGridComponent } from '../../../shared/components/data-grid/data-grid';
import { GridCellEdit } from '../../../shared/components/data-grid/data-grid.model';
import { ModalComponent } from '../../../shared/components/modal/modal';
import { PageHelpComponent } from '../../../shared/components/page-help/page-help';
import { SkeletonTableComponent } from '../../../shared/components/skeleton/skeleton-table';
import { ToastService } from '../../../shared/notifications/toast.service';
import { extractServerErrorMessage } from '../../../shared/utils/http-error';
import { isoDay } from '../../analytics/flow/date-range';
import { SourceSpendAdminService } from './source-spend.service';
import {
  MAX_SOURCE_LENGTH,
  SpendRow,
  WINDOW_MONTHS,
  columnsFor,
  defaultWindowStart,
  localKey,
  monthLabel,
  monthOfColumn,
  monthsFrom,
  parseAmount,
  saveBody,
  shiftWindow,
  spendText,
  totalOf,
  toRows,
  validateSourceName,
} from './source-spend-model';

/** Currencies offered for a new cell (shape-only on the server: any three letters are accepted, these are the common ones). */
export const SPEND_CURRENCIES = ['USD', 'CAD', 'GBP', 'EUR', 'AUD'] as const;

/**
 * Chunk 69: Admin > Source Spend. A month by source grid of what was paid each job board or other source; the Analytics Source yield tab divides it by applications, submittals and starts. Needs ManageSourceSpend and
 * ViewRates (the API answers 403 otherwise; the page says which permission is missing without calling it). Typing an amount saves that cell at once, clearing a cell deletes it, and a failed save puts the old value back.
 * Enter on a source name opens its notes (one per month that has spend).
 */
@Component({
  selector: 'app-source-spend',
  standalone: true,
  imports: [ButtonComponent, DataGridComponent, ModalComponent, PageHelpComponent, SkeletonTableComponent],
  templateUrl: './source-spend.html',
  styleUrl: './source-spend.scss',
})
export class SourceSpendComponent {
  private readonly service = inject(SourceSpendAdminService);
  private readonly auth = inject(AuthService);
  private readonly toast = inject(ToastService);

  readonly hasViewRates = this.auth.hasPermission(Permission.ViewRates);
  readonly hasManage = this.auth.hasPermission(Permission.ManageSourceSpend);
  readonly canEdit = this.hasViewRates && this.hasManage;
  /** Why the page cannot show the grid, or null. */
  readonly blocked = !this.hasViewRates ? 'You need the View Rates permission to see spend.' : !this.hasManage ? 'You need the Manage Source Spend permission to enter spend.' : null;

  readonly currencies = SPEND_CURRENCIES;
  readonly maxName = MAX_SOURCE_LENGTH;
  readonly windowStart = signal(defaultWindowStart(isoDay(new Date())));
  readonly months = computed(() => monthsFrom(this.windowStart(), WINDOW_MONTHS));
  readonly rangeLabel = computed(() => `${monthLabel(this.months()[0])} to ${monthLabel(this.months()[WINDOW_MONTHS - 1])}`);
  readonly columns = computed(() => columnsFor(this.months(), this.canEdit));
  readonly rows = signal<SpendRow[]>([]);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);
  readonly currency = signal('USD');
  readonly addText = signal('');
  readonly addError = signal<string | null>(null);
  /** Names typed into "Add a source" that have no saved spend yet; kept across window changes. */
  private readonly added = signal<string[]>([]);
  readonly knownNames = computed(() => this.rows().map((r) => r.name));
  readonly rowId = (r: SpendRow): string => r.key;

  /** The source whose notes are open. */
  readonly notesFor = signal<SpendRow | null>(null);
  readonly noteDrafts = signal<Record<string, string>>({});
  readonly savingNote = signal(false);
  readonly notesMonths = computed(() => {
    const row = this.notesFor();
    return row ? this.months().filter((m) => row.cells[m]?.amount !== null && row.cells[m]?.amount !== undefined) : [];
  });

  readonly monthLabel = monthLabel;
  readonly spendText = spendText;

  private loadId = 0;
  /** Counts the saves of each cell so only the latest one may settle (or revert) it. */
  private readonly cellSeq = new Map<string, number>();

  constructor() {
    if (!this.blocked) this.load();
  }

  load(): void {
    if (this.blocked) return;
    const id = ++this.loadId;
    const months = this.months();
    this.loading.set(true);
    this.error.set(null);
    this.service.grid(months[0], months[months.length - 1]).subscribe({
      next: (grid) => {
        if (id !== this.loadId) return;
        const rows = toRows(grid);
        for (const name of this.added()) {
          if (!rows.some((r) => r.key === localKey(name))) rows.push({ key: localKey(name), name, isIntegrationClient: false, integrationClientId: null, cells: {}, total: null, added: true });
        }
        this.currency.set(this.currency() || grid.defaultCurrency);
        this.rows.set(rows);
        this.loading.set(false);
      },
      error: (err: HttpErrorResponse) => {
        if (id !== this.loadId) return;
        this.rows.set([]);
        this.error.set(err?.status === 403 ? 'Source spend needs the Manage Source Spend and View Rates permissions.' : 'The spend grid could not be loaded. Try again.');
        this.loading.set(false);
      },
    });
  }

  move(direction: -1 | 1): void {
    this.windowStart.set(shiftWindow(this.windowStart(), direction));
    this.load();
  }

  onCurrency(event: Event): void {
    this.currency.set((event.target as HTMLSelectElement).value);
  }

  onAddInput(event: Event): void {
    this.addText.set((event.target as HTMLInputElement).value);
    this.addError.set(null);
  }

  addSource(): void {
    const name = this.addText().trim();
    const problem = validateSourceName(name, this.rows());
    this.addError.set(problem);
    if (problem) return;
    this.added.update((names) => [...names, name]);
    this.rows.update((rows) => [...rows, { key: localKey(name), name, isIntegrationClient: false, integrationClientId: null, cells: {}, total: null, added: true }]);
    this.addText.set('');
    this.toast.success(`${name} added. Type an amount in a month to save it.`);
  }

  // --- Cell edits ---

  onCellEdit(edit: GridCellEdit<SpendRow>): void {
    const month = monthOfColumn(edit.column.key);
    if (!month || !this.canEdit) return;
    const parsed = parseAmount(edit.value);
    if (!parsed.ok) {
      this.toast.error(parsed.error);
      return;
    }
    const previous = edit.row.cells[month];
    const currency = (previous?.currency ?? this.currency()).toUpperCase();
    this.persist(edit.row, month, parsed.amount, currency, previous?.note ?? null, previous);
  }

  /** Saves one cell with the new value showing at once; on an error the previous cell comes back. */
  private persist(row: SpendRow, month: string, amount: number | null, currency: string, note: string | null, previous: SourceSpendCellModel | undefined, done?: (ok: boolean) => void): void {
    const slot = `${row.key}|${month}`;
    const seq = (this.cellSeq.get(slot) ?? 0) + 1;
    this.cellSeq.set(slot, seq);
    this.setCell(row.key, month, amount === null ? undefined : { id: previous?.id ?? null, month, amount, currency, note });
    this.service.save(saveBody(row, month, amount, currency, note)).subscribe({
      next: (cell) => {
        if (this.cellSeq.get(slot) === seq) this.setCell(row.key, month, cell.amount === null || cell.amount === undefined ? undefined : cell);
        done?.(true);
      },
      error: (err) => {
        if (this.cellSeq.get(slot) === seq) this.setCell(row.key, month, previous);
        this.toast.error(extractServerErrorMessage(err, "Couldn't save the spend. Please try again."));
        done?.(false);
      },
    });
  }

  private setCell(key: string, month: string, cell: SourceSpendCellModel | undefined): void {
    this.rows.update((rows) =>
      rows.map((r) => {
        if (r.key !== key) return r;
        const cells = { ...r.cells };
        if (cell) cells[month] = cell;
        else delete cells[month];
        return { ...r, cells, total: totalOf(cells) };
      }),
    );
    const open = this.notesFor();
    if (open && open.key === key) this.notesFor.set(this.rows().find((r) => r.key === key) ?? null);
  }

  // --- Notes ---

  openNotes(row: SpendRow): void {
    this.noteDrafts.set(Object.fromEntries(Object.entries(row.cells).map(([m, c]) => [m, c.note ?? ''])));
    this.notesFor.set(row);
  }

  closeNotes(): void {
    this.notesFor.set(null);
  }

  noteDraft(month: string): string {
    return this.noteDrafts()[month] ?? '';
  }

  onNoteInput(month: string, event: Event): void {
    const value = (event.target as HTMLInputElement).value;
    this.noteDrafts.update((d) => ({ ...d, [month]: value }));
  }

  saveNote(month: string): void {
    const row = this.notesFor();
    const cell = row?.cells[month];
    if (!row || !cell || this.savingNote() || !this.canEdit) return;
    const note = this.noteDraft(month).trim().slice(0, 500);
    this.savingNote.set(true);
    this.persist(row, month, cell.amount ?? null, (cell.currency ?? this.currency()).toUpperCase(), note || null, cell, (ok) => {
      this.savingNote.set(false);
      if (ok) this.toast.success(`Note saved for ${monthLabel(month)}.`);
    });
  }
}
