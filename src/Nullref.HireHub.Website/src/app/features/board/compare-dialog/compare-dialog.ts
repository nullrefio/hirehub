import { Component, DestroyRef, EventEmitter, HostListener, Input, OnInit, Output, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { TicketCompareModel } from '../../../api/models/ticket-compare-model';
import { ButtonComponent } from '../../../shared/components/button/button';
import { ModalComponent } from '../../../shared/components/modal/modal';
import { extractServerErrorMessage } from '../../../shared/utils/http-error';
import { TicketService } from '../ticket.service';
import { compareRows, dateText, headline } from './compare-view';

/** On <body> while the browser prints (see `styles.scss`, `@media print`): hides the app and prints only `.compare-print-area`. */
export const COMPARE_PRINT_BODY_CLASS = 'compare-printing';
const PAGE_STYLE_ID = 'compare-print-page-style';
/** The form is wide (up to four candidates), so it always prints landscape. */
export const COMPARE_PRINT_PAGE_CSS = '@page { size: landscape; margin: 12mm; }';
/** Empty ruled lines under the table for the recruiter's notes. */
const NOTE_LINES = [1, 2, 3, 4, 5, 6];

/**
 * Chunk 63f "Compare candidates": two to four tickets of the same job as side-by-side columns (credential readiness, licensed states, availability, scorecard averages per attribute, submittal history and, with View rates, the rate presented). Opened from the
 * board's bulk bar (up to four at a time). One call, `GET tickets/compare`; the server decides what the viewer may see, and a fact they may not see reads "Not shown to you". The highest average in a row is named in words, not marked by colour.
 */
@Component({
  selector: 'app-compare-dialog',
  standalone: true,
  imports: [RouterLink, ModalComponent, ButtonComponent],
  template: `
    <app-modal title="Compare candidates" size="xl" (closed)="closed.emit()">
      @if (error()) {
        <p class="compare__error" role="alert" data-testid="compare-error">{{ error() }}</p>
      } @else if (model(); as m) {
        <div class="compare-print-area" data-testid="compare-print-area">
        <h2 class="compare__print-only compare__print-title" data-testid="compare-print-title">Candidate comparison form</h2>
        <p class="compare__headline" data-testid="compare-headline">{{ headline() }}</p>
        <p class="compare__print-only compare__print-date" data-testid="compare-print-date">Date: {{ printedOn() }}</p>
        <div class="compare__scroll">
          <table class="compare__table" data-testid="compare-table" [style.min-width.rem]="11 + 13 * m.columns.length">
            <caption class="compare__caption">
              Side by side: each column is one candidate. Scorecard averages run from 1 (Strong No) to {{ m.scaleMax }} (Strong Yes).
            </caption>
            <thead>
              <tr>
                <th scope="col"><span class="compare__sr">Fact</span></th>
                @for (c of m.columns; track c.ticketId) {
                  <th scope="col">
                    <a [routerLink]="['/tickets', c.ticketId]" (click)="closed.emit()">{{ c.candidateName }}</a>
                  </th>
                }
              </tr>
            </thead>
            <tbody>
              @for (row of rows(); track row.key) {
                <tr [attr.data-testid]="'compare-row-' + row.key">
                  <th scope="row">{{ row.label }}</th>
                  @for (cell of row.cells; track $index) {
                    <td>
                      {{ cell }}
                      @if (row.details[$index].length > 0) {
                        <ul class="compare__lines">
                          @for (line of row.details[$index]; track $index) {
                            <li>{{ line }}</li>
                          }
                        </ul>
                      }
                    </td>
                  }
                </tr>
              }
              <tr class="compare__print-only compare__decision" data-testid="compare-row-decision">
                <th scope="row">Decision</th>
                @for (c of m.columns; track c.ticketId) {
                  <td class="compare__write"><span class="compare__sr">Decision for {{ c.candidateName }}: write here</span></td>
                }
              </tr>
            </tbody>
          </table>
        </div>
        <div class="compare__print-only compare__notes" data-testid="compare-notes">
          <p class="compare__notes-title">Notes</p>
          @for (n of noteLines; track n) {
            <div class="compare__notes-line"></div>
          }
        </div>
        </div>
      } @else {
        <p role="status" aria-busy="true" data-testid="compare-loading">Loading the comparison…</p>
      }
      <div class="modal-actions compare__actions">
        <app-button type="button" variant="secondary" [disabled]="!model()" (clicked)="print()" data-testid="compare-print">Print</app-button>
        <app-button type="button" (clicked)="closed.emit()" data-testid="compare-close">Close</app-button>
      </div>
    </app-modal>
  `,
  styles: [
    `
      .compare__scroll {
        overflow-x: auto;
      }
      .compare__table {
        border-collapse: collapse;
        width: 100%;
      }
      /* Four columns do not fit a laptop dialog: the table scrolls sideways and the label column stays put. */
      .compare__table th[scope='row'],
      .compare__table thead th:first-child {
        position: sticky;
        left: 0;
        z-index: 1;
        background: var(--color-surface, #fff);
        box-shadow: 1px 0 0 var(--color-border, #d0d5dd);
        min-width: 9rem;
      }
      .compare__print-only {
        display: none;
      }
      .compare__table th,
      .compare__table td {
        border: 1px solid var(--color-border, #d0d5dd);
        padding: 0.5rem 0.75rem;
        text-align: left;
        vertical-align: top;
      }
      .compare__caption {
        text-align: left;
        font-size: 0.85rem;
        padding-bottom: 0.5rem;
      }
      .compare__lines {
        margin: 0.25rem 0 0;
        padding-left: 1.1rem;
        font-size: 0.85rem;
      }
      .compare__headline {
        font-weight: 600;
      }
      .compare__error {
        color: var(--color-danger, #b42318);
        font-weight: 600;
      }
      .compare__sr {
        position: absolute;
        width: 1px;
        height: 1px;
        overflow: hidden;
        clip: rect(0 0 0 0);
      }
      .compare__write {
        height: 4.5rem;
      }
      .compare__notes-title {
        margin: 1rem 0 0;
        font-weight: 600;
      }
      .compare__notes-line {
        height: 1.75rem;
        border-bottom: 1px solid #000;
      }
      /* The paper form: black on white, every border visible without colour, long text wrapped, no buttons. The app itself is hidden by the global rules for body.compare-printing in styles.scss. */
      @media print {
        .compare__print-only {
          display: revert;
        }
        .compare__actions {
          display: none !important;
        }
        .compare__print-title {
          margin: 0 0 0.25rem;
          font-size: 1.25rem;
        }
        .compare__print-date,
        .compare__headline {
          margin: 0 0 0.5rem;
          color: #000;
        }
        .compare__scroll {
          overflow: visible;
        }
        .compare__table {
          min-width: 0 !important;
          table-layout: fixed;
          font-size: 0.8rem;
          color: #000;
          background: #fff;
        }
        .compare__table th,
        .compare__table td {
          position: static !important;
          box-shadow: none !important;
          background: #fff !important;
          color: #000 !important;
          border: 1px solid #000 !important;
          overflow-wrap: anywhere;
          word-break: break-word;
          min-width: 0 !important;
        }
        .compare__table a {
          color: #000;
          text-decoration: none;
        }
        .compare__table tr {
          break-inside: avoid;
        }
      }
    `,
  ],
})
export class CompareDialogComponent implements OnInit {
  private readonly tickets = inject(TicketService);

  /** The 2 to 4 tickets to compare, in the order of the columns. */
  @Input({ required: true }) ticketIds: readonly string[] = [];
  @Output() closed = new EventEmitter<void>();

  readonly model = signal<TicketCompareModel | null>(null);
  readonly error = signal<string | null>(null);
  readonly rows = computed(() => (this.model() ? compareRows(this.model()!) : []));
  readonly headline = computed(() => (this.model() ? headline(this.model()!) : ''));
  /** The date on the printed form: when the comparison was made. */
  readonly printedOn = computed(() => (this.model() ? dateText(this.model()!.generatedAt) : ''));
  readonly noteLines = NOTE_LINES;

  constructor() {
    inject(DestroyRef).onDestroy(() => this.endPrint());
  }

  /** Chunk 63f follow-up: the printable form. Ctrl+P prints it the same way, so the page is prepared on the browser's own beforeprint event. */
  print(): void {
    window.print();
  }

  @HostListener('window:beforeprint')
  beginPrint(): void {
    document.body.classList.add(COMPARE_PRINT_BODY_CLASS);
    let style = document.getElementById(PAGE_STYLE_ID);
    if (!style) {
      style = document.createElement('style');
      style.id = PAGE_STYLE_ID;
      document.head.appendChild(style);
    }
    style.textContent = COMPARE_PRINT_PAGE_CSS;
  }

  @HostListener('window:afterprint')
  endPrint(): void {
    document.body.classList.remove(COMPARE_PRINT_BODY_CLASS);
    document.getElementById(PAGE_STYLE_ID)?.remove();
  }

  ngOnInit(): void {
    this.tickets.compare(this.ticketIds).subscribe({
      next: (model) => this.model.set(model),
      error: (err) => this.error.set(extractServerErrorMessage(err, "Couldn't load the comparison. Please try again.")),
    });
  }
}
