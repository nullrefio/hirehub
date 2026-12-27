import { Component, EventEmitter, Input, Output, inject, signal } from '@angular/core';
import { catchError, of } from 'rxjs';
import { OutcomeReason } from '../../models/outcome-reason';
import { OutcomeReasonService } from '../../services/outcome-reason.service';
import { StageKindConstants } from '../../../api/models/stage-kind-constants';
import { ButtonComponent } from '../button/button';
import { SkeletonComponent } from '../skeleton/skeleton';

/**
 * A minimal, purpose-built overlay prompt asking for an outcome reason before a board drag
 * completes a move into a Rejected or Withdrawn stage (TIER0-CHUNK9-SPEC.md §8; see board.ts's
 * onTicketDropped). This app has no general modal/dialog framework yet — building one is out
 * of scope for a single prompt, so this is a standalone overlay component instead.
 *
 * A reason is required to confirm when stageKind is Rejected (the server itself rejects a
 * Rejected-kind move with no outcomeReasonId), and optional when stageKind is Withdrawn.
 */
@Component({
  selector: 'app-outcome-reason-prompt',
  standalone: true,
  imports: [ButtonComponent, SkeletonComponent],
  templateUrl: './outcome-reason-prompt.html',
  styleUrl: './outcome-reason-prompt.scss',
})
export class OutcomeReasonPromptComponent {
  @Input({ required: true }) stageKind!: StageKindConstants.Rejected | StageKindConstants.Withdrawn;
  @Input({ required: true }) candidateName!: string;
  @Output() confirmed = new EventEmitter<string | undefined>();
  @Output() cancelled = new EventEmitter<void>();

  private readonly outcomeReasonService = inject(OutcomeReasonService);

  readonly reasons = signal<OutcomeReason[]>([]);
  readonly loading = signal(true);
  readonly selectedReasonId = signal<string>('');

  readonly StageKindConstants = StageKindConstants;

  constructor() {
    this.outcomeReasonService
      .list(this.stageKind)
      .pipe(catchError(() => of<OutcomeReason[]>([])))
      .subscribe((reasons) => {
        this.reasons.set(reasons);
        this.loading.set(false);
      });
  }

  get canConfirm(): boolean {
    if (this.stageKind === StageKindConstants.Rejected) {
      return this.selectedReasonId().length > 0;
    }
    return true;
  }

  onReasonChange(event: Event): void {
    this.selectedReasonId.set((event.target as HTMLSelectElement).value);
  }

  confirm(): void {
    if (!this.canConfirm) return;
    const id = this.selectedReasonId();
    this.confirmed.emit(id.length > 0 ? id : undefined);
  }

  cancel(): void {
    this.cancelled.emit();
  }
}
