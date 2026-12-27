import { DatePipe } from '@angular/common';
import { Component, Input, OnChanges, SimpleChanges, computed, inject, signal } from '@angular/core';
import { catchError, of } from 'rxjs';
import { AssignmentModel } from '../../api/models/assignment-model';
import { TicketAssignmentModel } from '../../api/models/ticket-assignment-model';
import { ButtonComponent } from '../../shared/components/button/button';
import { HintComponent } from '../../shared/components/hint/hint';
import { IconComponent } from '../../shared/components/icon/icon';
import { SkeletonListComponent } from '../../shared/components/skeleton/skeleton-list';
import { AssignmentEvaluationCardComponent } from './assignment-evaluation/assignment-evaluation-card';
import { AssignmentFormDialogComponent } from './assignment-form-dialog';
import { AssignmentService } from './assignment.service';
import { calledOffLine, canCancel, canEndEarly, canExtend, durationLabel, isClosed, money, ratePeriodLabel, statusView } from './assignment-view';
import { EndAssignmentDialogComponent } from './end-assignment-dialog';
import { ExtendAssignmentDialogComponent } from './extend-assignment-dialog';

type Dialog = 'record' | 'edit' | 'extend' | 'end-early' | 'cancel' | null;

/**
 * The assignment panel of the ticket drawer (Chunk 54a). Shows nothing for a ticket that is not Hired and has no assignment. For a Hired ticket without one it offers "Record assignment"
 * (pre-filled from the job when the job has the facility, shift or dates). With one it shows the placement (status as words plus an icon, dates, length, extension history, the end reason) and,
 * for someone who may edit candidates, the edit, extend, end-early and cancel actions that fit its status. Rates and margin appear only when the server sent them (the viewer holds ViewRates).
 *
 * It loads its own data, and reloads when the ticket or its stage changes: moving a card to a Hired stage creates the assignment on the server, so the panel appears without a page refresh.
 */
@Component({
  selector: 'app-assignment-panel',
  standalone: true,
  imports: [
    DatePipe,
    ButtonComponent,
    HintComponent,
    IconComponent,
    SkeletonListComponent,
    AssignmentFormDialogComponent,
    ExtendAssignmentDialogComponent,
    EndAssignmentDialogComponent,
    AssignmentEvaluationCardComponent,
  ],
  templateUrl: './assignment-panel.html',
  styleUrl: './assignment-panel.scss',
})
export class AssignmentPanelComponent implements OnChanges {
  @Input({ required: true }) ticketId!: string;
  /** Changes when the card moves stage, so a new Hired assignment is picked up. */
  @Input() stageId: string | null = null;
  /** The viewer may edit candidates (the server enforces it on every change). */
  @Input() canEdit = false;

  private readonly service = inject(AssignmentService);

  readonly loading = signal(true);
  readonly failed = signal(false);
  readonly data = signal<TicketAssignmentModel | null>(null);
  readonly dialog = signal<Dialog>(null);

  readonly assignment = computed(() => this.data()?.assignment ?? null);
  /** Nothing to show: no assignment and nothing to record. */
  readonly empty = computed(() => !this.loading() && !this.failed() && !this.assignment() && !this.data()?.canRecord);

  readonly statusView = statusView;
  readonly durationLabel = durationLabel;
  readonly ratePeriodLabel = ratePeriodLabel;
  readonly money = money;
  readonly isClosed = isClosed;
  readonly canExtend = canExtend;
  readonly canEndEarly = canEndEarly;
  readonly canCancel = canCancel;
  readonly calledOff = calledOffLine;

  ngOnChanges(changes: SimpleChanges): void {
    if (changes['ticketId'] || changes['stageId']) {
      this.load();
    }
  }

  load(): void {
    this.loading.set(true);
    this.failed.set(false);
    this.service
      .get(this.ticketId)
      .pipe(
        catchError(() => {
          this.failed.set(true);
          return of<TicketAssignmentModel | null>(null);
        }),
      )
      .subscribe((result) => {
        this.data.set(result);
        this.loading.set(false);
      });
  }

  open(dialog: Exclude<Dialog, null>): void {
    this.dialog.set(dialog);
  }

  closeDialog(): void {
    this.dialog.set(null);
  }

  /** A dialog saved: show the answer it returned (it carries everything the panel shows) and close it. */
  onSaved(updated: AssignmentModel): void {
    const current = this.data();
    this.data.set({ ticketId: this.ticketId, assignment: updated, canRecord: false, suggestion: current?.suggestion ?? null });
    this.dialog.set(null);
  }

  extensionLabel(count: number): string {
    return count === 0 ? 'Not extended' : count === 1 ? 'Extended once' : `Extended ${count} times`;
  }
}
