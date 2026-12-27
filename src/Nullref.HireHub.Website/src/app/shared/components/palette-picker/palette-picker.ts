import { Component, EventEmitter, Input, Output } from '@angular/core';
import { BOARD_PALETTE, isPaletteKey, paletteVar } from '../../utils/board-palette';

/** The board palette as a row of swatch buttons (Chunk 52d): a job's colour and a colour rule's colour. Every swatch is a button with a
 * text label (tooltip and accessible name), never colour alone; the chosen one says so with aria-pressed and a tick. The value is a palette
 * key, or '' for no colour. */
@Component({
  selector: 'app-palette-picker',
  standalone: true,
  templateUrl: './palette-picker.html',
  styleUrl: './palette-picker.scss',
})
export class PalettePickerComponent {
  /** The chosen palette key, '' for none. */
  @Input() value = '';
  /** Shows a "None" button (a job may have no colour; a rule may not). */
  @Input() allowNone = false;
  @Input() disabled = false;
  /** Names the group for assistive technology, e.g. "Job colour". */
  @Input({ required: true }) label = '';
  @Output() valueChange = new EventEmitter<string>();

  protected readonly palette = BOARD_PALETTE.map((p) => ({ ...p, css: paletteVar(p.key) }));

  protected pick(key: string): void {
    if (this.disabled) return;
    this.valueChange.emit(key);
  }

  protected isSelected(key: string): boolean {
    return isPaletteKey(this.value) ? this.value === key : key === '' && this.allowNone;
  }
}
