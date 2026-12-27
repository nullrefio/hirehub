import {
  Component,
  DestroyRef,
  ElementRef,
  HostListener,
  Injector,
  OnDestroy,
  afterNextRender,
  computed,
  effect,
  inject,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { DOCUMENT } from '@angular/common';
import { TourService } from '../tour.service';
import { TourStep } from '../tour.model';
import { placeBeside } from '../placement';
import { IconComponent } from '../../components/icon/icon';

interface Rect {
  top: number;
  left: number;
  width: number;
  height: number;
}

const SPOT_PADDING = 6;
const CARD_WIDTH = 340;

/**
 * Renders the active page tour: a dimmed screen with a spotlight cut-out around the step's target
 * and a card beside it. Mounted once in app.html. Clicks on the dimmed area are swallowed (they
 * neither end the tour nor reach the page); Escape, "Skip tour" and the x end it; ArrowRight /
 * ArrowLeft go next / back. Steps whose target is missing or hidden show centered, unspotlit.
 */
@Component({
  selector: 'app-tour-overlay',
  standalone: true,
  imports: [IconComponent],
  templateUrl: './tour-overlay.html',
  styleUrl: './tour-overlay.scss',
})
export class TourOverlayComponent implements OnDestroy {
  readonly tours = inject(TourService);
  private readonly document = inject(DOCUMENT);
  private readonly injector = inject(Injector);
  private readonly card = viewChild<ElementRef<HTMLElement>>('card');

  readonly step = this.tours.activeStep;
  readonly total = computed(() => this.tours.activeTour()?.steps.length ?? 0);
  readonly isFirst = computed(() => this.tours.activeStepIndex() === 0);
  readonly isLast = computed(() => this.tours.activeStepIndex() >= this.total() - 1);
  /** Spotlight box (viewport coordinates, padded); null = centered step. */
  readonly spot = signal<Rect | null>(null);
  readonly cardPos = signal<{ top: number; left: number } | null>(null);

  private target: Element | null = null;
  private returnFocus: HTMLElement | null = null;
  private frame = 0;

  constructor() {
    // Capture phase: page content scrolls inside .shell__content, and scroll events don't bubble.
    const onScroll = () => this.onViewportChange();
    this.document.addEventListener('scroll', onScroll, true);
    inject(DestroyRef).onDestroy(() => this.document.removeEventListener('scroll', onScroll, true));
    effect(() => {
      const step = this.step();
      untracked(() => this.showStep(step));
    });
  }

  ngOnDestroy(): void {
    cancelAnimationFrame(this.frame);
  }

  @HostListener('document:keydown', ['$event'])
  onKeydown(event: KeyboardEvent): void {
    if (!this.tours.activeTour()) {
      return;
    }
    if (event.key === 'Escape') {
      event.preventDefault();
      this.tours.end();
    } else if (event.key === 'ArrowRight') {
      event.preventDefault();
      this.tours.next();
    } else if (event.key === 'ArrowLeft') {
      event.preventDefault();
      this.tours.back();
    }
  }

  @HostListener('window:resize')
  onViewportChange(): void {
    if (!this.step()) {
      return;
    }
    cancelAnimationFrame(this.frame);
    this.frame = requestAnimationFrame(() => this.position());
  }

  private showStep(step: TourStep | null): void {
    if (!step) {
      this.target = null;
      this.spot.set(null);
      this.cardPos.set(null);
      const focus = this.returnFocus;
      this.returnFocus = null;
      focus?.focus?.();
      return;
    }
    if (!this.returnFocus) {
      const active = this.document.activeElement as HTMLElement | null;
      this.returnFocus = active && active !== this.document.body ? active : null;
    }
    this.target = this.findTarget(step.target);
    this.target?.scrollIntoView?.({ block: 'center', inline: 'nearest' });
    this.cardPos.set(null);
    this.position();
    afterNextRender(
      () => {
        this.position();
        this.card()?.nativeElement.focus();
      },
      { injector: this.injector },
    );
  }

  private findTarget(selector: string | undefined): Element | null {
    if (!selector) {
      return null;
    }
    try {
      const el = this.document.querySelector(selector);
      return el && this.isVisible(el) ? el : null;
    } catch {
      return null; // invalid selector
    }
  }

  private isVisible(el: Element): boolean {
    const r = el.getBoundingClientRect();
    return el.getClientRects().length > 0 && r.width > 0 && r.height > 0;
  }

  private position(): void {
    const step = this.step();
    if (!step) {
      return;
    }
    if (this.target && !this.target.isConnected) {
      this.target = null;
    }
    if (!this.target) {
      this.spot.set(null);
      this.cardPos.set(null);
      return;
    }
    const r = this.target.getBoundingClientRect();
    const spot = {
      top: r.top - SPOT_PADDING,
      left: r.left - SPOT_PADDING,
      width: r.width + SPOT_PADDING * 2,
      height: r.height + SPOT_PADDING * 2,
    };
    this.spot.set(spot);
    const cardEl = this.card()?.nativeElement;
    const width = Math.min(CARD_WIDTH, window.innerWidth - 16);
    const height = cardEl?.offsetHeight || 180;
    const placed = placeBeside(
      { ...spot, bottom: spot.top + spot.height, right: spot.left + spot.width },
      width,
      height,
      step.placement ?? 'bottom',
      12,
    );
    this.cardPos.set({ top: placed.top, left: placed.left });
  }
}
