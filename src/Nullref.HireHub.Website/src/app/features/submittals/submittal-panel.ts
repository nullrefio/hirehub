import { DatePipe } from '@angular/common';
import { Component, Input, OnChanges, SimpleChanges, computed, inject, signal } from '@angular/core';
import { catchError, of } from 'rxjs';
import { SubmittalDetailsModel } from '../../api/models/submittal-details-model';
import { SubmittalDuplicateCheckModel } from '../../api/models/submittal-duplicate-check-model';
import { SubmittalModel } from '../../api/models/submittal-model';
import { TicketSubmittalsModel } from '../../api/models/ticket-submittals-model';
import { ButtonComponent } from '../../shared/components/button/button';
import { HintComponent } from '../../shared/components/hint/hint';
import { IconComponent } from '../../shared/components/icon/icon';
import { SkeletonListComponent } from '../../shared/components/skeleton/skeleton-list';
import { ToastService } from '../../shared/notifications/toast.service';
import { extractServerErrorMessage } from '../../shared/utils/http-error';
import { SubmitToClientDialogComponent } from './submit-to-client-dialog';
import { SubmittalDuplicateWarningComponent } from './submittal-duplicate-warning';
import { SubmittalService } from './submittal.service';
import { SubmittalStatusDialogComponent } from './submittal-status-dialog';
import { money, statusView } from './submittal-view';

/**
 * The Submittals section of the ticket drawer (Chunk 58a): every time this candidate was sent to a client contact for the job, newest first, with what the client said. Someone who may move the card
 * can record one by hand ("Record submittal") and write the client's answer on any row. Presented rates appear only when the server sent them (the viewer holds ViewRates).
 *
 * Chunk 58c: it also shows the duplicate warning ("Already submitted to Mercy Health by Devon Pike on 12 Sep (Ortiz ICU job)") when the candidate was sent to the same client on another card, which makes the section
 * visible even before this card has a submittal of its own. The card's own earlier submittals are left out of the warning, since the list below shows them.
 *
 * It shows nothing for an application that was never submitted, except in a Submitted-to-client stage (`showWhenEmpty`) where it offers to record one. It loads its own data and reloads when the
 * ticket or its stage changes: moving a card into a Submitted-to-client stage writes the row on the server, so the section fills in without a page refresh.
 */
@Component({
  selector: 'app-submittal-panel',
  standalone: true,
  imports: [DatePipe, ButtonComponent, HintComponent, IconComponent, SkeletonListComponent, SubmitToClientDialogComponent, SubmittalStatusDialogComponent, SubmittalDuplicateWarningComponent],
  templateUrl: './submittal-panel.html',
  styleUrl: './submittal-panel.scss',
})
export class SubmittalPanelComponent implements OnChanges {
  @Input({ required: true }) ticketId!: string;
  /** Changes when the card moves stage, so a row written by the move is picked up. */
  @Input() stageId: string | null = null;
  @Input() candidateName = '';
  /** The viewer may move the card (the server enforces it on every change). */
  @Input() canEdit = false;
  /** The card is in a Submitted-to-client stage: show the section (and the record button) even with no submittal yet. */
  @Input() showWhenEmpty = false;

  private readonly service = inject(SubmittalService);
  private readonly toast = inject(ToastService);

  readonly loading = signal(true);
  readonly failed = signal(false);
  readonly data = signal<TicketSubmittalsModel | null>(null);
  readonly recording = signal(false);
  readonly answering = signal<SubmittalModel | null>(null);
  readonly saving = signal(false);

  /** Chunk 58c: the candidate was already sent to this client on ANOTHER card (or under another record with the same email). */
  readonly duplicates = signal<SubmittalDuplicateCheckModel | null>(null);
  readonly items = computed(() => this.data()?.items ?? []);
  readonly hasOtherDuplicates = computed(() => (this.duplicates()?.items ?? []).some((x) => !x.isThisTicket));
  /** Hidden for an application never submitted anywhere, unless it is in a Submitted-to-client stage or the warning applies (so it shows before the first submittal is recorded). */
  readonly empty = computed(() => !this.loading() && !this.failed() && this.items().length === 0 && !this.showWhenEmpty && !this.hasOtherDuplicates());

  readonly statusView = statusView;
  readonly money = money;

  ngOnChanges(changes: SimpleChanges): void {
    if (changes['ticketId'] || changes['stageId']) this.load();
  }

  load(): void {
    this.loading.set(true);
    this.failed.set(false);
    this.service
      .get(this.ticketId)
      .pipe(
        catchError(() => {
          this.failed.set(true);
          return of<TicketSubmittalsModel | null>(null);
        }),
      )
      .subscribe((result) => {
        this.data.set(result);
        this.loading.set(false);
      });
    this.service
      .duplicates(this.ticketId)
      .pipe(catchError(() => of<SubmittalDuplicateCheckModel | null>(null)))
      .subscribe((check) => this.duplicates.set(check));
  }

  record(details: SubmittalDetailsModel): void {
    if (this.saving()) return;
    this.saving.set(true);
    this.service.create(this.ticketId, details).subscribe({
      next: (created) => {
        this.saving.set(false);
        this.recording.set(false);
        this.toast.success('Submittal recorded.');
        const current = this.data();
        if (current) this.data.set({ ...current, items: [created, ...current.items] });
        else this.load();
      },
      error: (err) => {
        this.saving.set(false);
        this.recording.set(false);
        this.toast.error(extractServerErrorMessage(err, "Couldn't record the submittal."));
      },
    });
  }

  onAnswered(updated: SubmittalModel): void {
    const current = this.data();
    if (current) this.data.set({ ...current, items: current.items.map((s) => (s.id === updated.id ? updated : s)) });
    this.answering.set(null);
  }
}
