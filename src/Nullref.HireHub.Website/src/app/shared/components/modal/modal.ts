import {
  Component,
  ElementRef,
  EventEmitter,
  HostListener,
  Input,
  OnDestroy,
  OnInit,
  Output,
  ViewChild,
  inject,
} from '@angular/core';
import { DOCUMENT } from '@angular/common';

export type ModalSize = 'sm' | 'md' | 'lg' | 'xl';

let nextModalId = 0;
/** Open modals, oldest first. Escape only closes the topmost one (e.g. a confirm over an editor). */
const openModals: object[] = [];

/**
 * General-purpose popup dialog. Replaces the inline "edit form in a card" and full-page editor
 * patterns: a page renders `<app-modal>` inside an `@if` and handles `(closed)` by hiding it.
 *
 * Put form buttons in a `<div class="modal-actions">` (global style, right-aligned) inside the
 * projected content so a submit button can stay inside its own `<form>`.
 *
 * Escape and the header "x" close the dialog. Clicking the backdrop only closes it when
 * `closeOnBackdrop` is set — editors default to off so a stray click can't discard typed input.
 */
@Component({
  selector: 'app-modal',
  standalone: true,
  templateUrl: './modal.html',
  styleUrl: './modal.scss',
})
export class ModalComponent implements OnInit, OnDestroy {
  @Input({ required: true }) title!: string;
  @Input() subtitle = '';
  @Input() size: ModalSize = 'md';
  @Input() closeOnBackdrop = false;
  @Output() closed = new EventEmitter<void>();

  @ViewChild('panel', { static: true }) private panel!: ElementRef<HTMLElement>;
  /** Left of the close button. `<app-page-help>` moves itself here when it sits inside a modal. */
  @ViewChild('headerActions', { static: true }) readonly headerActions!: ElementRef<HTMLElement>;

  readonly titleId = `app-modal-title-${nextModalId++}`;

  private readonly document = inject(DOCUMENT);
  private previouslyFocused: HTMLElement | null = null;
  private previousOverflow = '';

  ngOnInit(): void {
    openModals.push(this);
    this.previouslyFocused = this.document.activeElement as HTMLElement | null;
    this.previousOverflow = this.document.body.style.overflow;
    this.document.body.style.overflow = 'hidden';
    // Focus the first form control if there is one, otherwise the panel itself.
    queueMicrotask(() => {
      const first = this.panel.nativeElement.querySelector<HTMLElement>(
        '[data-autofocus], input:not([type=hidden]):not([disabled]), select:not([disabled]), textarea:not([disabled])',
      );
      (first ?? this.panel.nativeElement).focus();
    });
  }

  ngOnDestroy(): void {
    const index = openModals.indexOf(this);
    if (index >= 0) {
      openModals.splice(index, 1);
    }
    this.document.body.style.overflow = this.previousOverflow;
    this.previouslyFocused?.focus?.();
  }

  @HostListener('document:keydown.escape')
  onEscape(): void {
    if (openModals[openModals.length - 1] !== this) {
      return;
    }
    this.close();
  }

  onBackdropMouseDown(event: MouseEvent): void {
    if (this.closeOnBackdrop && event.target === event.currentTarget) {
      this.close();
    }
  }

  close(): void {
    this.closed.emit();
  }
}
