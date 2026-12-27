import { Component, EventEmitter, Input, Output } from '@angular/core';
import { ButtonComponent } from '../../../shared/components/button/button';
import { ModalComponent } from '../../../shared/components/modal/modal';
import { SHORTCUTS } from '../board-shortcuts';

/** Chunk 52e: the "?" dialog listing the board's keyboard shortcuts. */
@Component({
  selector: 'app-shortcuts-dialog',
  standalone: true,
  imports: [ModalComponent, ButtonComponent],
  templateUrl: './shortcuts-dialog.html',
  styleUrl: './shortcuts-dialog.scss',
})
export class ShortcutsDialogComponent {
  /** False for a viewer without EditCandidates: the editing shortcuts are then listed as unavailable. */
  @Input() canEdit = true;
  @Output() closed = new EventEmitter<void>();

  readonly shortcuts = SHORTCUTS;
}
