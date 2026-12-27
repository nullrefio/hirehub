import {
  Component,
  ElementRef,
  computed,
  effect,
  input,
  model,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { IconComponent } from '../icon/icon';

/** "12 B" / "3.4 KB" / "1.2 MB". */
export function formatFileSize(bytes: number): string {
  if (bytes < 1024) {
    return `${bytes} B`;
  }
  if (bytes < 1024 * 1024) {
    return `${(bytes / 1024).toFixed(1)} KB`;
  }
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
}

/**
 * The one file-upload control used everywhere in the app (CSV import, candidate resume, public
 * apply form): a dashed drag-and-drop zone that also opens the native picker on click / Enter /
 * Space, and turns into a card with the chosen file's name, size and a remove (x) button.
 *
 * The native `<input type="file">` stays inside the component, hidden. Never render a bare
 * `<input type="file">` in a template; use this instead.
 *
 * - Single file (default): bind `[file]` / `(fileChange)` (or `[(file)]`). `fileChange` emits the
 *   accepted `File`, or `null` when the user removes it or a file was rejected.
 * - `multiple`: bind `[files]` / `(filesChange)` instead; the zone stays visible so more files
 *   can be added, and each file gets its own card.
 * - `accept` is the same string an `<input accept>` takes (`.pdf,.docx`, `text/csv`, `image/*`).
 *   Unlike the native attribute it is also enforced on drops and picks, so a wrong file type is
 *   rejected (message shown inside the component and emitted on `rejected`).
 * - `maxSizeBytes` (optional) rejects larger files the same way.
 * - The parent can reset the control by setting `file` to `null` (or calling `clear()` through a
 *   `viewChild`), e.g. after a successful upload or a failed one that should be retried.
 * - `disabled` freezes the zone and the remove button (use it while an upload is in flight).
 */
@Component({
  selector: 'app-file-dropzone',
  standalone: true,
  imports: [IconComponent],
  templateUrl: './file-dropzone.html',
  styleUrl: './file-dropzone.scss',
})
export class FileDropzoneComponent {
  /** Same syntax as `<input accept>`; empty accepts anything. */
  readonly accept = input('');
  /** Text before the "browse" link. */
  readonly prompt = input('Drag and drop a file here, or');
  readonly browseLabel = input('browse');
  /** Small caption under the prompt, e.g. ".csv files only". */
  readonly hint = input<string | null>(null);
  /** Accessible name of the zone (role="button"). */
  readonly ariaLabel = input('Choose a file to upload. You can also drag and drop it here.');
  /** Id put on the hidden native input so an external `<label for>` can open the picker. */
  readonly inputId = input<string | null>(null);
  readonly disabled = input(false);
  /** Largest accepted file, in bytes. */
  readonly maxSizeBytes = input<number | null>(null);
  readonly multiple = input(false);
  /** Tighter padding, for use inside dense panels. */
  readonly compact = input(false);
  /** Overrides the default "Only .x files can be selected." rejection message. */
  readonly invalidTypeMessage = input<string | null>(null);
  /** Overrides the default "File must be N MB or smaller." rejection message. */
  readonly invalidSizeMessage = input<string | null>(null);

  /** Selected file (single mode). */
  readonly file = model<File | null>(null);
  /** Selected files (`multiple` mode). */
  readonly files = model<File[]>([]);
  /** Emits the rejection message whenever a dropped/picked file fails the type or size check. */
  readonly rejected = output<string>();

  /** True while a file is being dragged over the zone (highlight state). */
  readonly dragOver = signal(false);
  /** Last rejection message, cleared by the next pick, drop or removal. */
  readonly error = signal<string | null>(null);

  readonly selected = computed<File[]>(() => {
    if (this.multiple()) {
      return this.files();
    }
    const file = this.file();
    return file ? [file] : [];
  });
  readonly showZone = computed(() => this.multiple() || this.selected().length === 0);

  private readonly nativeInput = viewChild<ElementRef<HTMLInputElement>>('nativeInput');

  constructor() {
    // Parent-driven reset (file set back to null): the native input must forget its value too,
    // otherwise re-picking the same file fires no change event.
    effect(() => {
      if (this.selected().length === 0) {
        this.resetNativeInput();
      }
    });
  }

  readonly formatFileSize = formatFileSize;

  /** Deselects everything and clears the error and the native input. */
  clear(): void {
    this.error.set(null);
    this.file.set(null);
    this.files.set([]);
    this.resetNativeInput();
  }

  /** Opens the native file dialog via the hidden input (zone click / Enter / Space target). */
  openPicker(): void {
    if (this.disabled()) {
      return;
    }
    this.nativeInput()?.nativeElement.click();
  }

  onZoneKeydown(event: Event): void {
    // Space would otherwise scroll the page or dialog.
    event.preventDefault();
    this.openPicker();
  }

  onNativeChange(event: Event): void {
    const input = event.target as HTMLInputElement;
    this.handlePicked(Array.from(input.files ?? []));
  }

  onDragOver(event: DragEvent): void {
    event.preventDefault();
    this.dragOver.set(!this.disabled());
  }

  onDragLeave(event: DragEvent): void {
    const zone = event.currentTarget as HTMLElement | null;
    // dragleave also fires when moving onto a child element; only clear on a real exit.
    if (!zone || !zone.contains(event.relatedTarget as Node | null)) {
      this.dragOver.set(false);
    }
  }

  onDrop(event: DragEvent): void {
    event.preventDefault();
    this.dragOver.set(false);
    if (this.disabled()) {
      return;
    }
    this.handlePicked(Array.from(event.dataTransfer?.files ?? []));
  }

  remove(index: number): void {
    if (this.disabled()) {
      return;
    }
    if (this.multiple()) {
      this.error.set(null);
      this.files.set(this.files().filter((_, i) => i !== index));
      this.resetNativeInput();
    } else {
      this.clear();
    }
  }

  private handlePicked(picked: File[]): void {
    this.error.set(null);
    if (this.disabled()) {
      return;
    }
    const candidates = this.multiple() ? picked : picked.slice(0, 1);

    const valid: File[] = [];
    let firstProblem: string | null = null;
    for (const f of candidates) {
      const problem = this.validate(f);
      if (problem) {
        firstProblem ??= problem;
      } else {
        valid.push(f);
      }
    }

    if (firstProblem) {
      this.error.set(firstProblem);
      this.rejected.emit(firstProblem);
    }

    if (this.multiple()) {
      if (valid.length > 0) {
        this.files.set([...this.files(), ...valid]);
      }
    } else {
      // Rejected or emptied selection leaves nothing selected (emits null).
      this.file.set(valid[0] ?? null);
    }
    this.resetNativeInput();
  }

  private validate(file: File): string | null {
    if (!this.matchesAccept(file)) {
      return this.invalidTypeMessage() ?? this.defaultTypeMessage();
    }
    const max = this.maxSizeBytes();
    if (max != null && file.size > max) {
      return this.invalidSizeMessage() ?? `File must be ${formatFileSize(max)} or smaller.`;
    }
    return null;
  }

  private acceptTokens(): string[] {
    return this.accept()
      .split(',')
      .map((t) => t.trim().toLowerCase())
      .filter((t) => t.length > 0);
  }

  private matchesAccept(file: File): boolean {
    const tokens = this.acceptTokens();
    if (tokens.length === 0) {
      return true;
    }
    const name = (file.name ?? '').toLowerCase();
    const type = (file.type ?? '').toLowerCase();
    return tokens.some((t) => {
      if (t.startsWith('.')) {
        return name.endsWith(t);
      }
      if (t.endsWith('/*')) {
        return type.startsWith(t.slice(0, -1));
      }
      return type === t;
    });
  }

  private defaultTypeMessage(): string {
    const exts = this.acceptTokens().filter((t) => t.startsWith('.'));
    const labels = exts.length > 0 ? exts : this.acceptTokens();
    return `Only ${labels.join(', ')} files can be selected.`;
  }

  private resetNativeInput(): void {
    const input = this.nativeInput()?.nativeElement;
    if (input) {
      // Otherwise re-picking the same file fires no change event.
      input.value = '';
    }
  }
}
