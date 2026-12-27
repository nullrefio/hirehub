import { Component, ElementRef, EventEmitter, HostListener, Input, OnInit, Output, inject } from '@angular/core';

/** Chunk 52c: the small menu of a card's actions ("Mark as blocked…", "Clear blocked"). Rendered once by the board at
 * viewport coordinates (fixed position), not inside the card: a card clips its own overflow and a column scrolls, so a
 * menu inside either would be cut off. Closes on Escape, on a click elsewhere, and on scroll or resize. */
@Component({
  selector: 'app-card-menu',
  standalone: true,
  template: `
    <div class="card-menu" role="menu" [attr.aria-label]="label" [style.left.px]="left" [style.top.px]="top">
      @if (blocked) {
        <button type="button" role="menuitem" class="card-menu__item" (click)="clearBlocked.emit()">Clear blocked</button>
        <button type="button" role="menuitem" class="card-menu__item" (click)="markBlocked.emit()">Change blocked reason…</button>
      } @else {
        <button type="button" role="menuitem" class="card-menu__item" (click)="markBlocked.emit()">Mark as blocked…</button>
      }
    </div>
  `,
  styleUrl: './card-menu.scss',
})
export class CardMenuComponent implements OnInit {
  /** Where the menu opens (viewport px); it is nudged left and up when it would leave the screen. */
  @Input({ required: true }) x = 0;
  @Input({ required: true }) y = 0;
  /** Whether the card is blocked right now: it then offers "Clear blocked". */
  @Input() blocked = false;
  /** Accessible name, e.g. "Actions for Alice Smith". */
  @Input() label = 'Card actions';
  @Output() markBlocked = new EventEmitter<void>();
  @Output() clearBlocked = new EventEmitter<void>();
  @Output() closed = new EventEmitter<void>();

  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  private static readonly WIDTH = 210;
  private static readonly HEIGHT = 84;

  get left(): number {
    return Math.max(4, Math.min(this.x, window.innerWidth - CardMenuComponent.WIDTH - 4));
  }

  get top(): number {
    return Math.max(4, Math.min(this.y, window.innerHeight - CardMenuComponent.HEIGHT - 4));
  }

  ngOnInit(): void {
    queueMicrotask(() => this.host.nativeElement.querySelector<HTMLElement>('[role=menuitem]')?.focus());
  }

  @HostListener('document:keydown.escape')
  onEscape(): void {
    this.closed.emit();
  }

  @HostListener('document:mousedown', ['$event'])
  onOutsidePress(event: MouseEvent): void {
    if (!this.host.nativeElement.contains(event.target as Node)) this.closed.emit();
  }

  @HostListener('window:resize')
  @HostListener('window:scroll')
  onViewportChange(): void {
    this.closed.emit();
  }
}
