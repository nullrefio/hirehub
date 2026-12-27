import { Component, EventEmitter, Input, OnInit, Output, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { catchError, of } from 'rxjs';
import { ClientContactModel } from '../../api/models/client-contact-model';
import { SubmittalDetailsModel } from '../../api/models/submittal-details-model';
import { SubmittalDuplicateCheckModel } from '../../api/models/submittal-duplicate-check-model';
import { TicketSubmittalsModel } from '../../api/models/ticket-submittals-model';
import { ButtonComponent } from '../../shared/components/button/button';
import { FormFieldComponent } from '../../shared/components/form-field/form-field';
import { ModalComponent } from '../../shared/components/modal/modal';
import { ClientService } from '../../shared/services/client.service';
import { SubmittalDuplicateWarningComponent } from './submittal-duplicate-warning';
import { SubmittalService } from './submittal.service';
import { contactLabel, parseRate } from './submittal-view';

/**
 * "Submit to client" (Chunk 58a): who the candidate is sent to, an optional note and, for someone who holds ViewRates, the rates presented. It opens when a card is moved into a Submitted-to-client stage
 * (the board's drag and the ticket drawer's move) and for "Record submittal" in the drawer. It only collects the details and hands them to the caller (`confirmed`); the move or the save happens there.
 *
 * Chunk 58c: it also asks whether the candidate was already sent to this client inside the company's ownership window and shows "Already submitted to Mercy Health by Devon Pike on 12 Sep (Ortiz ICU job)"
 * above the form. That is a warning; the person can still submit. Only when the company blocks duplicates is the button off (the server refuses it anyway).
 *
 * It loads the facility, the client and the contact to pre-select from the ticket's submittals answer, then the client's active contacts at that facility (or client-wide). A job without a facility has no
 * client to pick from; the submittal is then recorded without a contact. If the contacts cannot be loaded the dialog still works: the server falls back to the facility's primary contact.
 */
@Component({
  selector: 'app-submit-to-client-dialog',
  standalone: true,
  imports: [ReactiveFormsModule, ModalComponent, FormFieldComponent, ButtonComponent, SubmittalDuplicateWarningComponent],
  template: `
    <app-modal [title]="title" [subtitle]="subtitle()" size="sm" (closed)="closed.emit()">
      @if (loading()) {
        <p class="submit__muted" data-testid="submit-loading">Loading…</p>
      } @else {
        <app-submittal-duplicate-warning [check]="duplicates()" />
        <form [formGroup]="form" (ngSubmit)="submit()" data-testid="submit-form">
          @if (contacts().length > 0) {
            <app-form-field label="Send to" [hint]="clientName() ? 'A contact at ' + clientName() + '.' : ''">
              <select formControlName="clientContactId" aria-label="Client contact" data-testid="submit-contact">
                @for (c of contacts(); track c.id) {
                  <option [value]="c.id">{{ label(c) }}</option>
                }
              </select>
            </app-form-field>
          } @else {
            <p class="submit__muted" data-testid="submit-no-contacts">
              @if (clientName()) {
                {{ clientName() }} has no active contacts yet, so this is recorded without a contact.
              } @else {
                This job has no facility, so this is recorded without a contact.
              }
            </p>
          }
          <app-form-field label="Note (optional)" hint="What you told the client about the candidate.">
            <textarea formControlName="note" rows="3" maxlength="1000" aria-label="Submittal note" data-testid="submit-note"></textarea>
          </app-form-field>
          @if (canViewRates()) {
            <div class="submit__rates">
              <app-form-field label="Bill rate (optional)" [error]="rateError('billRate')">
                <input type="number" min="0" step="0.01" formControlName="billRate" aria-label="Bill rate presented" data-testid="submit-bill" />
              </app-form-field>
              <app-form-field label="Pay rate (optional)" [error]="rateError('payRate')">
                <input type="number" min="0" step="0.01" formControlName="payRate" aria-label="Pay rate presented" data-testid="submit-pay" />
              </app-form-field>
            </div>
          }
          <div class="modal-actions">
            <app-button type="button" variant="ghost" (clicked)="closed.emit()">Cancel</app-button>
            <app-button type="submit" [disabled]="blocked()" data-testid="submit-confirm">{{ confirmLabel }}</app-button>
          </div>
        </form>
      }
    </app-modal>
  `,
  styles: [
    `
      .submit__muted {
        margin: 0 0 var(--space-3, 0.75rem);
        color: var(--color-text-muted, #5b6472);
      }
      .submit__rates {
        display: grid;
        grid-template-columns: 1fr 1fr;
        gap: var(--space-3, 0.75rem);
      }
    `,
  ],
})
export class SubmitToClientDialogComponent implements OnInit {
  @Input({ required: true }) ticketId!: string;
  @Input() candidateName = '';
  /** "Submit to client" for a move, "Record submittal" for the drawer's hand entry. */
  @Input() title = 'Submit to client';
  @Input() confirmLabel = 'Submit';
  @Output() confirmed = new EventEmitter<SubmittalDetailsModel>();
  @Output() closed = new EventEmitter<void>();

  private readonly fb = inject(FormBuilder);
  private readonly submittals = inject(SubmittalService);
  private readonly clients = inject(ClientService);

  readonly loading = signal(true);
  readonly header = signal<TicketSubmittalsModel | null>(null);
  readonly contacts = signal<ClientContactModel[]>([]);
  readonly submitted = signal(false);
  /** Chunk 58c: earlier submittals of this candidate to the same client (null until loaded, or if the check failed: the server still enforces the company's block). */
  readonly duplicates = signal<SubmittalDuplicateCheckModel | null>(null);

  readonly form = this.fb.nonNullable.group({
    clientContactId: [''],
    note: ['', Validators.maxLength(1000)],
    billRate: [''],
    payRate: [''],
  });

  readonly label = contactLabel;

  readonly subtitle = () => [this.candidateName, this.header()?.facilityName].filter(Boolean).join(' · ');
  readonly clientName = () => this.header()?.clientName ?? null;
  readonly canViewRates = () => this.header()?.canViewRates === true;
  /** The company refuses a duplicate and there is one: the button is off, since the server would answer 422. */
  readonly blocked = () => this.duplicates()?.isBlocked === true;

  ngOnInit(): void {
    this.submittals
      .duplicates(this.ticketId)
      .pipe(catchError(() => of<SubmittalDuplicateCheckModel | null>(null)))
      .subscribe((check) => this.duplicates.set(check));
    this.submittals
      .get(this.ticketId)
      .pipe(catchError(() => of<TicketSubmittalsModel | null>(null)))
      .subscribe((header) => {
        this.header.set(header);
        const clientId = header?.clientId;
        if (!clientId) {
          this.loading.set(false);
          return;
        }
        this.clients
          .contacts(clientId)
          .pipe(catchError(() => of<ClientContactModel[]>([])))
          .subscribe((all) => {
            const facilityId = header.facilityId ?? null;
            // The contacts of this facility first, then the client-wide ones; retired contacts never.
            const usable = all
              .filter((c) => c.isActive && (!c.facilityId || c.facilityId === facilityId))
              .sort((a, b) => Number(b.facilityId === facilityId) - Number(a.facilityId === facilityId) || a.lastName.localeCompare(b.lastName));
            this.contacts.set(usable);
            const suggested = usable.find((c) => c.id === header.suggestedContactId) ?? usable[0];
            this.form.patchValue({ clientContactId: suggested?.id ?? '' });
            this.loading.set(false);
          });
      });
  }

  rateError(which: 'billRate' | 'payRate'): string | null {
    if (!this.submitted()) return null;
    return parseRate(this.form.controls[which].value).invalid ? 'Enter a rate of zero or more.' : null;
  }

  submit(): void {
    this.submitted.set(true);
    if (this.form.invalid || this.blocked()) return;
    const value = this.form.getRawValue();
    const bill = parseRate(value.billRate);
    const pay = parseRate(value.payRate);
    if (bill.invalid || pay.invalid) return;
    const details: SubmittalDetailsModel = {
      clientContactId: value.clientContactId || null,
      note: value.note.trim() || null,
    };
    if (this.canViewRates()) {
      details.billRatePresented = bill.value;
      details.payRatePresented = pay.value;
    }
    this.confirmed.emit(details);
  }
}
