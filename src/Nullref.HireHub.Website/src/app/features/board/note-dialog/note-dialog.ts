import { Component, EventEmitter, Input, Output, computed, signal } from '@angular/core';
import { ButtonComponent } from '../../../shared/components/button/button';
import { FormFieldComponent } from '../../../shared/components/form-field/form-field';
import { ModalComponent } from '../../../shared/components/modal/modal';

/** Chunk 52e: the "M" shortcut's note box. A note belongs to the candidate (POST /candidates/{id}/notes), not to the ticket, so it shows on
 * every card of that candidate and on the profile's Notes tab. Saving is the board's job. */
@Component({
  selector: 'app-note-dialog',
  standalone: true,
  imports: [ModalComponent, FormFieldComponent, ButtonComponent],
  templateUrl: './note-dialog.html',
  styleUrl: './note-dialog.scss',
})
export class NoteDialogComponent {
  @Input({ required: true }) candidateName = '';
  /** True while the request is in flight: blocks a double submit. */
  @Input() saving = false;
  @Output() confirmed = new EventEmitter<string>();
  @Output() cancelled = new EventEmitter<void>();

  readonly body = signal('');
  readonly touched = signal(false);
  readonly valid = computed(() => this.body().trim().length > 0);
  readonly error = computed(() => (this.touched() && !this.valid() ? 'Write a note first.' : null));

  onInput(event: Event): void {
    this.body.set((event.target as HTMLTextAreaElement).value);
  }

  submit(event?: Event): void {
    event?.preventDefault();
    this.touched.set(true);
    if (!this.valid() || this.saving) return;
    this.confirmed.emit(this.body().trim());
  }
}
