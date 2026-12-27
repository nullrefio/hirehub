import { DatePipe } from '@angular/common';
import { Component, Input, OnChanges, SimpleChanges, computed, inject, signal } from '@angular/core';
import { AssignmentEvaluationModel } from '../../../api/models/assignment-evaluation-model';
import { AssignmentEvaluationsModel } from '../../../api/models/assignment-evaluations-model';
import { AssignmentModel } from '../../../api/models/assignment-model';
import { DoNotReturnScopeConstants } from '../../../api/models/do-not-return-scope-constants';
import { TicketService } from '../../../api/services/ticket.service';
import { Permission } from '../../../core/auth/auth.models';
import { AuthService } from '../../../core/auth/auth.service';
import { ButtonComponent } from '../../../shared/components/button/button';
import { ToastService } from '../../../shared/notifications/toast.service';
import { extractServerErrorMessage } from '../../../shared/utils/http-error';
import {
  REHIRE_CHOICES,
  RATING_CHOICES,
  RehireChoice,
  canEvaluate,
  choiceToRehire,
  contactEvaluations,
  emptyEvaluationMessage,
  ratingText,
  rehireText,
  rehireToChoice,
  scopeText,
  staffEvaluation,
} from './assignment-evaluation-view';
import { PageHelpComponent } from '../../../shared/components/page-help/page-help';

/**
 * Chunk 67b: "How did it go?" on the assignment panel. The recruiter rates the placement 1 to 5, says whether the facility would take the clinician back (Yes, No, Not asked) and adds a note.
 * Only someone holding ManageDoNotReturn sees the Do Not Return fieldset (checkbox, scope, "Clear DNR" with a required reason); everyone else sees an active Do Not Return read-only. Saving never lifts an
 * active Do Not Return: that goes through the clear route with a reason. The card is not shown for a placement that has not started or was cancelled. The server's refusals (`not_started`,
 * `facility_required`, 403, 422) are shown in words under the form.
 */
@Component({
  selector: 'app-assignment-evaluation-card',
  standalone: true,
  imports: [PageHelpComponent, DatePipe, ButtonComponent],
  templateUrl: './assignment-evaluation-card.html',
  styleUrl: './assignment-evaluation-card.scss',
})
export class AssignmentEvaluationCardComponent implements OnChanges {
  @Input({ required: true }) ticketId!: string;
  @Input({ required: true }) assignment!: AssignmentModel;
  /** The viewer may edit candidates (the server enforces it). */
  @Input() canEdit = false;

  private readonly api = inject(TicketService);
  private readonly auth = inject(AuthService);
  private readonly toast = inject(ToastService);

  readonly ratings = RATING_CHOICES;
  readonly rehireChoices = REHIRE_CHOICES;
  readonly Scope = DoNotReturnScopeConstants;
  readonly ratingText = ratingText;
  readonly rehireText = rehireText;

  readonly loading = signal(true);
  readonly failed = signal(false);
  readonly saving = signal(false);
  readonly error = signal<string | null>(null);
  readonly data = signal<AssignmentEvaluationsModel | null>(null);

  readonly rating = signal<number | null>(null);
  readonly rehire = signal<RehireChoice>('unknown');
  readonly note = signal('');
  readonly doNotReturn = signal(false);
  readonly scope = signal<DoNotReturnScopeConstants>(DoNotReturnScopeConstants.Facility);
  readonly clearing = signal(false);
  readonly clearReason = signal('');
  readonly clearError = signal<string | null>(null);

  readonly visible = computed(() => canEvaluate(this.assignment));
  readonly mine = computed(() => staffEvaluation(this.data()?.items ?? []));
  readonly others = computed(() => contactEvaluations(this.data()?.items ?? []));
  readonly dnrActive = computed(() => this.mine()?.isDoNotReturnActive === true);
  /** The fieldset is for ManageDoNotReturn holders only. */
  readonly canManageDnr = computed(() => this.auth.hasPermission(Permission.ManageDoNotReturn));
  readonly hasFacility = computed(() => !!this.assignment.facilityId);
  readonly clientLabel = computed(() => this.assignment.clientName || 'this client');
  readonly lastCleared = computed(() => {
    const m = this.mine();
    return m && !m.isDoNotReturnActive && m.doNotReturnClearedAt ? m : null;
  });
  readonly activeScopeText = computed(() => scopeText(this.mine()?.doNotReturnScope, this.assignment.facility, this.assignment.clientName));
  readonly name = computed(() => `eval-${this.ticketId}`);

  private requestId = 0;

  ngOnChanges(changes: SimpleChanges): void {
    if (changes['ticketId']) this.load();
  }

  load(): void {
    if (!this.visible()) return;
    const id = ++this.requestId;
    this.loading.set(true);
    this.failed.set(false);
    this.api.apiV1TicketsIdAssignmentEvaluationGet({ id: this.ticketId }).subscribe({
      next: (res) => {
        if (id !== this.requestId) return;
        this.data.set(res);
        this.fill(staffEvaluation(res.items));
        this.loading.set(false);
      },
      error: () => {
        if (id !== this.requestId) return;
        this.failed.set(true);
        this.loading.set(false);
      },
    });
  }

  private fill(e: AssignmentEvaluationModel | null): void {
    this.rating.set(e?.rating ?? null);
    this.rehire.set(rehireToChoice(e?.wouldRehire));
    this.note.set(e?.note ?? '');
    this.doNotReturn.set(e?.isDoNotReturnActive === true);
    this.scope.set(e?.doNotReturnScope ?? DoNotReturnScopeConstants.Facility);
  }

  private apply(saved: AssignmentEvaluationModel): void {
    const current = this.data();
    if (!current) return;
    const rest = current.items.filter((i) => i.id !== saved.id);
    this.data.set({ ...current, items: [saved, ...rest] });
    this.fill(saved);
  }

  onNote(value: string): void {
    this.note.set(value);
  }

  setDoNotReturn(on: boolean): void {
    this.doNotReturn.set(on);
  }

  save(): void {
    if (this.saving() || !this.canEdit) return;
    const active = this.dnrActive();
    // A viewer without ManageDoNotReturn never changes it: send back what is stored so the server sees no change.
    const sendDnr = this.canManageDnr() ? this.doNotReturn() : active;
    const sendScope = sendDnr ? (this.canManageDnr() ? this.scope() : (this.mine()?.doNotReturnScope ?? this.scope())) : null;
    const empty = emptyEvaluationMessage({ rating: this.rating(), rehire: this.rehire(), note: this.note(), doNotReturn: sendDnr });
    if (empty) {
      this.error.set(empty);
      return;
    }
    if (active && !sendDnr) {
      this.error.set('To lift a Do Not Return, use "Clear DNR" and give a reason.');
      return;
    }
    this.saving.set(true);
    this.error.set(null);
    this.api
      .apiV1TicketsIdAssignmentEvaluationPut({
        id: this.ticketId,
        body: { rating: this.rating(), wouldRehire: choiceToRehire(this.rehire()), note: this.note().trim() || null, doNotReturn: sendDnr, doNotReturnScope: sendScope },
      })
      .subscribe({
        next: (saved) => {
          this.saving.set(false);
          this.apply(saved);
          this.toast.success('Evaluation saved.');
        },
        error: (err) => {
          this.saving.set(false);
          this.error.set(extractServerErrorMessage(err, "Couldn't save the evaluation."));
        },
      });
  }

  startClear(): void {
    this.clearing.set(true);
    this.clearReason.set('');
    this.clearError.set(null);
  }

  cancelClear(): void {
    this.clearing.set(false);
    this.clearError.set(null);
  }

  confirmClear(): void {
    const mine = this.mine();
    const reason = this.clearReason().trim();
    if (!mine || this.saving()) return;
    if (reason.length < 3 || reason.length > 500) {
      this.clearError.set('Give a reason of 3 to 500 characters.');
      return;
    }
    this.saving.set(true);
    this.clearError.set(null);
    this.api.apiV1TicketsIdAssignmentEvaluationEvaluationIdClearDoNotReturnPost({ id: this.ticketId, evaluationId: mine.id, body: { reason } }).subscribe({
      next: (saved) => {
        this.saving.set(false);
        this.clearing.set(false);
        this.apply(saved);
        this.toast.success('Do Not Return cleared.');
      },
      error: (err) => {
        this.saving.set(false);
        this.clearError.set(extractServerErrorMessage(err, "Couldn't clear Do Not Return."));
      },
    });
  }
}
