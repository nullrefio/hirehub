import { Component, EventEmitter, Input, OnInit, Output, signal } from '@angular/core';
import { ButtonComponent } from '../../../shared/components/button/button';
import { FormFieldComponent } from '../../../shared/components/form-field/form-field';
import { ModalComponent } from '../../../shared/components/modal/modal';
import { LookupOption } from '../../../shared/services/ticket-lookup.service';

/** Chunk 52e: the "A" shortcut's dialog -- picks who the card is assigned to (or nobody). The board had no quick-assign before: the only other
 * way is the Assignee select on the ticket panel's Details tab, so this is the same choice in a small dialog. Saving is the board's job. */
@Component({
  selector: 'app-assign-dialog',
  standalone: true,
  imports: [ModalComponent, FormFieldComponent, ButtonComponent],
  templateUrl: './assign-dialog.html',
  styleUrl: './assign-dialog.scss',
})
export class AssignDialogComponent implements OnInit {
  @Input({ required: true }) candidateName = '';
  /** Everyone who can be picked (empty when the viewer may not list users). */
  @Input() options: LookupOption[] = [];
  /** The current assignee id, or null for unassigned. */
  @Input() currentUserId: string | null = null;
  /** True while the request is in flight: blocks a double submit. */
  @Input() saving = false;
  /** The chosen user id, or null for Unassigned. */
  @Output() confirmed = new EventEmitter<string | null>();
  @Output() cancelled = new EventEmitter<void>();

  readonly selected = signal('');

  ngOnInit(): void {
    this.selected.set(this.currentUserId ?? '');
  }

  onChange(event: Event): void {
    this.selected.set((event.target as HTMLSelectElement).value);
  }

  submit(event?: Event): void {
    event?.preventDefault();
    if (this.saving) return;
    this.confirmed.emit(this.selected() || null);
  }
}
