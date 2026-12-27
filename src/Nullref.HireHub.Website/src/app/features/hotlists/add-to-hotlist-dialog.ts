import { Component, EventEmitter, Input, OnInit, Output, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { HotlistBulkResultModel } from '../../api/models/hotlist-bulk-result-model';
import { HotlistModel } from '../../api/models/hotlist-model';
import { SavedViewShareScopeConstants } from '../../api/models/saved-view-share-scope-constants';
import { ButtonComponent } from '../../shared/components/button/button';
import { FormFieldComponent } from '../../shared/components/form-field/form-field';
import { ModalComponent } from '../../shared/components/modal/modal';
import { extractServerErrorMessage } from '../../shared/utils/http-error';
import { HotlistService } from './hotlist.service';
import { resultText } from './hotlist-view';

/** The value of the "New hotlist" option in the list picker. */
export const NEW_LIST = '__new';

/**
 * Adds the selected candidates, jobs, contacts (or board tickets, which are added as their candidates) to one of the caller's hotlists, or to a new one (Chunk 59b).
 * Used by the board grid's bulk bar, the candidate list and the client page. The server answers per entry (an entry already on the list counts as added), and the dialog shows any that failed.
 */
@Component({
  selector: 'app-add-to-hotlist-dialog',
  standalone: true,
  imports: [FormsModule, RouterLink, ModalComponent, FormFieldComponent, ButtonComponent],
  template: `
    <app-modal title="Add to hotlist" size="md" (closed)="closed.emit()">
      @if (result(); as r) {
        <div data-testid="add-hotlist-result">
          <p role="status">{{ summary() }}</p>
          @if (failures().length > 0) {
            <ul class="add-hotlist__failures" data-testid="add-hotlist-failures">
              @for (f of failures(); track f.targetId) {
                <li>{{ f.name || 'An entry' }}: {{ f.message || 'Could not be added.' }}</li>
              }
            </ul>
          }
          <div class="modal-actions">
            @if (target(); as t) {
              <a [routerLink]="['/hotlists', t.id]" class="add-hotlist__open" (click)="done.emit(r)">Open the hotlist</a>
            }
            <app-button type="button" (clicked)="done.emit(r)" data-testid="add-hotlist-done">Done</app-button>
          </div>
        </div>
      } @else {
        <p class="add-hotlist__count" data-testid="add-hotlist-count">{{ countText }}</p>
        @if (loading()) {
          <p role="status">Loading your hotlists…</p>
        } @else {
          <app-form-field label="Hotlist">
            <select [ngModel]="choice()" (ngModelChange)="choice.set($event)" aria-label="Hotlist" data-testid="add-hotlist-pick">
              @for (l of ownLists(); track l.id) {
                <option [value]="l.id">{{ l.name }}</option>
              }
              <option [value]="newList">New hotlist…</option>
            </select>
          </app-form-field>
          @if (choice() === newList) {
            <app-form-field label="Name of the new hotlist" [error]="nameError()">
              <input type="text" [ngModel]="newName()" (ngModelChange)="newName.set($event)" maxlength="120" aria-label="Name of the new hotlist" data-testid="add-hotlist-name" />
            </app-form-field>
            <label class="add-hotlist__check">
              <input type="checkbox" [ngModel]="shared()" (ngModelChange)="shared.set($event)" data-testid="add-hotlist-shared" />
              Share it with everyone in the company
            </label>
          }
        }
        @if (error()) {
          <p class="add-hotlist__error" role="alert" data-testid="add-hotlist-error">{{ error() }}</p>
        }
        <div class="modal-actions">
          <app-button type="button" variant="ghost" (clicked)="closed.emit()">Cancel</app-button>
          <app-button type="button" [disabled]="saving() || loading()" (clicked)="submit()" data-testid="add-hotlist-submit">{{ saving() ? 'Adding…' : 'Add' }}</app-button>
        </div>
      }
    </app-modal>
  `,
  styles: [
    `
      .add-hotlist__error {
        color: var(--color-danger, #b42318);
      }
      .add-hotlist__check {
        display: flex;
        gap: 0.5rem;
        align-items: center;
        margin: 0 0 var(--space-3, 0.75rem);
      }
      .add-hotlist__failures {
        margin: 0 0 var(--space-3, 0.75rem);
        padding-left: 1.25rem;
      }
    `,
  ],
})
export class AddToHotlistDialogComponent implements OnInit {
  @Input() candidateIds: string[] = [];
  @Input() jobIds: string[] = [];
  @Input() clientContactIds: string[] = [];
  /** Board tickets: the server adds each one's candidate (two tickets of one candidate count once). */
  @Input() ticketIds: string[] = [];
  @Output() done = new EventEmitter<HotlistBulkResultModel>();
  @Output() closed = new EventEmitter<void>();

  private readonly service = inject(HotlistService);

  readonly newList = NEW_LIST;
  readonly loading = signal(true);
  readonly saving = signal(false);
  readonly error = signal<string | null>(null);
  readonly ownLists = signal<HotlistModel[]>([]);
  readonly choice = signal<string>(NEW_LIST);
  readonly newName = signal('');
  readonly shared = signal(false);
  readonly submitted = signal(false);
  readonly result = signal<HotlistBulkResultModel | null>(null);
  readonly target = signal<HotlistModel | null>(null);

  readonly failures = computed(() => this.result()?.items.filter((i) => !i.succeeded) ?? []);
  readonly summary = computed(() => {
    const r = this.result();
    const name = this.target()?.name;
    return r ? `${resultText('Added', r)}${name ? ` to "${name}".` : ''}` : '';
  });

  get countText(): string {
    const n = this.candidateIds.length + this.jobIds.length + this.clientContactIds.length + this.ticketIds.length;
    return `${n} ${n === 1 ? 'entry' : 'entries'} selected.`;
  }

  ngOnInit(): void {
    this.service.list().subscribe({
      next: (lists) => {
        // Only your own lists can be added to; a list shared by someone else is read-only.
        const own = lists.filter((l) => l.isOwner);
        this.ownLists.set(own);
        this.choice.set(own[0]?.id ?? NEW_LIST);
        this.loading.set(false);
      },
      error: () => {
        this.loading.set(false);
        this.error.set("Couldn't load your hotlists. You can still start a new one.");
      },
    });
  }

  nameError(): string | null {
    return this.submitted() && this.choice() === NEW_LIST && !this.newName().trim() ? 'Enter a name.' : null;
  }

  submit(): void {
    this.submitted.set(true);
    if (this.saving() || this.nameError()) return;
    this.saving.set(true);
    this.error.set(null);
    if (this.choice() === NEW_LIST) {
      const shareScope = this.shared() ? SavedViewShareScopeConstants.Tenant : SavedViewShareScopeConstants.Private;
      this.service.create({ name: this.newName().trim(), description: null, shareScope }).subscribe({
        next: (list) => this.addTo(list),
        error: (err) => this.fail(err),
      });
    } else {
      this.addTo(this.ownLists().find((l) => l.id === this.choice()) ?? null);
    }
  }

  private addTo(list: HotlistModel | null): void {
    if (!list) {
      this.saving.set(false);
      this.error.set('Choose a hotlist.');
      return;
    }
    this.service
      .addItems(list.id, {
        candidateIds: this.candidateIds,
        jobIds: this.jobIds,
        clientContactIds: this.clientContactIds,
        ticketIds: this.ticketIds,
      })
      .subscribe({
        next: (r) => {
          this.saving.set(false);
          this.target.set(list);
          this.result.set(r);
        },
        error: (err) => this.fail(err),
      });
  }

  private fail(err: unknown): void {
    this.saving.set(false);
    this.error.set(extractServerErrorMessage(err, "Couldn't add to the hotlist."));
  }
}
