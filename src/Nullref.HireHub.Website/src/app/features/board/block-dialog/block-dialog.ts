import { Component, EventEmitter, Input, OnInit, Output, computed, signal } from '@angular/core';
import { ButtonComponent } from '../../../shared/components/button/button';
import { FormFieldComponent } from '../../../shared/components/form-field/form-field';
import { ModalComponent } from '../../../shared/components/modal/modal';

/** BlockTicketModel: the reason is 3 to 280 characters after trimming. */
export const BLOCK_REASON_MIN = 3;
export const BLOCK_REASON_MAX = 280;

/** Chunk 52c: "Mark as blocked" -- asks why the card is stuck. The reason shows on the card (in the flag pill and its tooltip), in the
 * stale-candidate digest and on the timeline, so it should say what is being waited for, never anything about the person. */
@Component({
  selector: 'app-block-dialog',
  standalone: true,
  imports: [ModalComponent, FormFieldComponent, ButtonComponent],
  templateUrl: './block-dialog.html',
  styleUrl: './block-dialog.scss',
})
export class BlockDialogComponent implements OnInit {
  @Input({ required: true }) candidateName = '';
  /** The current reason when changing an existing block. */
  @Input() initialReason = '';
  /** True while the request is in flight: blocks a double submit. */
  @Input() saving = false;
  @Output() confirmed = new EventEmitter<string>();
  @Output() cancelled = new EventEmitter<void>();

  readonly max = BLOCK_REASON_MAX;
  readonly reason = signal('');
  readonly touched = signal(false);
  readonly trimmedLength = computed(() => this.reason().trim().length);
  readonly valid = computed(() => this.trimmedLength() >= BLOCK_REASON_MIN && this.trimmedLength() <= BLOCK_REASON_MAX);
  readonly error = computed(() =>
    this.touched() && !this.valid() ? `Enter a reason of ${BLOCK_REASON_MIN} to ${BLOCK_REASON_MAX} characters.` : null,
  );

  ngOnInit(): void {
    this.reason.set(this.initialReason);
  }

  onInput(event: Event): void {
    this.reason.set((event.target as HTMLTextAreaElement).value);
  }

  submit(event?: Event): void {
    event?.preventDefault();
    this.touched.set(true);
    if (!this.valid() || this.saving) return;
    this.confirmed.emit(this.reason().trim());
  }
}
