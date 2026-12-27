import {
  Component,
  DestroyRef,
  ElementRef,
  HostListener,
  Injector,
  Input,
  afterNextRender,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { DOCUMENT } from '@angular/common';
import { HelpPreferencesService } from '../../tours/help-preferences.service';
import { placeBeside } from '../../tours/placement';
import { TourPlacement } from '../../tours/tour.model';

let nextHintId = 0;

/**
 * Inline "?" help button that toggles a small popover with a title, the projected content and an
 * optional "Read more in the guide" link (`guide` = walkthrough section id, e.g. `b1`).
 *
 *   <app-hint title="Stages">Short explanation, may contain <strong>markup</strong>.</app-hint>
 *
 * The popover element is moved to <body> and positioned `fixed`, so overflow:hidden / transformed
 * parents (tables, cards, the ticket slide-out) never clip it. The button is type="button" and
 * stops click propagation, so it is safe inside forms, labels and clickable card headers.
 * Renders nothing while the user has hints turned off (Help menu > Show hints).
 */
@Component({
  selector: 'app-hint',
  standalone: true,
  templateUrl: './hint.html',
  styleUrl: './hint.scss',
  // `title` is an input; don't also leave it as a native tooltip attribute on the host.
  host: { '[attr.title]': 'null' },
})
export class HintComponent {
  /** Only one hint popover is open at a time. */
  private static openHint: HintComponent | null = null;

  @Input({ required: true }) title!: string;
  /** Walkthrough section id (welcome, concepts, roadmap, a1, a1b, a2..a16, b1..b9, b4b, c1..c4; Parts A and B agency sections: ins-targets (A4b), ins-clients (B1b), ins-sla (in B3), ins-grid (B3b), ins-compare (B3c), ins-queues (B3d), ins-submittals (B4c), ins-calendar (B5b), ins-export (in B7), ins-hotlists (B7b); and Part C: ins-desk, ins-readiness, ins-radar, ins-licence, ins-assignments, ins-timeline, ins-ending, ins-team, ins-yield, ins-demand, ins-openings (in C10), ins-spread, ins-crosstab, ins-ttf, ins-digest, ins-wallboard, ins-shots). hint-guide-anchors.spec.ts checks every id used exists. */
  @Input() guide?: string;
  @Input() placement: TourPlacement = 'bottom';

  readonly prefs = inject(HelpPreferencesService);
  readonly open = signal(false);
  readonly pos = signal<{ top: number; left: number } | null>(null);
  readonly popId = `app-hint-${nextHintId++}`;
  readonly titleId = `${this.popId}-title`;

  private readonly document = inject(DOCUMENT);
  private readonly injector = inject(Injector);
  private readonly button = viewChild<ElementRef<HTMLButtonElement>>('btn');
  private readonly pop = viewChild.required<ElementRef<HTMLElement>>('pop');

  constructor() {
    const onScroll = () => {
      if (this.open()) {
        this.position();
      }
    };
    this.document.addEventListener('scroll', onScroll, true);
    afterNextRender(() => this.document.body.appendChild(this.pop().nativeElement));
    inject(DestroyRef).onDestroy(() => {
      this.document.removeEventListener('scroll', onScroll, true);
      if (HintComponent.openHint === this) {
        HintComponent.openHint = null;
      }
      this.pop().nativeElement.remove();
    });
  }

  get guideUrl(): string {
    return `/help/hirehub-walkthrough.html#${encodeURIComponent(this.guide ?? '')}`;
  }

  toggle(event: Event): void {
    event.stopPropagation();
    if (this.open()) {
      this.close();
    } else {
      this.show();
    }
  }

  show(): void {
    if (HintComponent.openHint && HintComponent.openHint !== this) {
      HintComponent.openHint.close();
    }
    HintComponent.openHint = this;
    this.pos.set(null);
    this.open.set(true);
    afterNextRender(() => this.position(), { injector: this.injector });
  }

  close(restoreFocus = false): void {
    if (!this.open()) {
      return;
    }
    this.open.set(false);
    if (HintComponent.openHint === this) {
      HintComponent.openHint = null;
    }
    if (restoreFocus) {
      this.button()?.nativeElement.focus();
    }
  }

  onEscape(event: Event): void {
    if (this.open()) {
      event.stopPropagation(); // don't also close a surrounding modal
      this.close(true);
    }
  }

  @HostListener('document:click')
  onDocumentClick(): void {
    // Clicks on the button and inside the popover stop propagation, so this is an outside click.
    this.close();
  }

  @HostListener('document:keydown.escape')
  onDocumentEscape(): void {
    this.close(true);
  }

  @HostListener('window:resize')
  onResize(): void {
    if (this.open()) {
      this.position();
    }
  }

  private position(): void {
    const btn = this.button()?.nativeElement;
    if (!btn || !this.open()) {
      return;
    }
    const pop = this.pop().nativeElement;
    const placed = placeBeside(btn.getBoundingClientRect(), pop.offsetWidth || 300, pop.offsetHeight || 120, this.placement);
    this.pos.set({ top: placed.top, left: placed.left });
  }
}
