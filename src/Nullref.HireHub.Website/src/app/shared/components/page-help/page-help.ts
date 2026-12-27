import { Component, DestroyRef, ElementRef, Input, OnInit, afterNextRender, computed, effect, inject, signal, untracked } from '@angular/core';
import { PAGE_HELP } from '../../help/page-help-registry';
import { PageHelpService } from '../../help/page-help.service';
import { ButtonComponent } from '../button/button';
import { IconComponent } from '../icon/icon';
import { ModalComponent } from '../modal/modal';

/**
 * "Help" button for a screen or dialog. Opens a popup saying what the screen is, what it does,
 * how to do the main task and what to watch out for. The text comes from `PAGE_HELP[key]`.
 *
 *   <app-page-help key="integrations" />                       // page header, next to the actions
 *   <app-page-help key="integrations-new-client" [page]="false" /> // inside a dialog
 *
 * Inside an `<app-modal>` the button moves itself into the dialog header, left of the close "x", wherever
 * it is written in the dialog body (leave the body wrapper empty-safe: it is hidden by `:empty`).
 *
 * `page` (default true) registers the button with PageHelpService so the sidebar Help menu's
 * "About this page" opens it; leave it off for dialogs. Always visible: it is not hidden by
 * "Show hints", because it is an explicit button, not an inline "?" nudge. An unknown key renders
 * nothing (and a spec guards that every key used in a template exists).
 */
@Component({
  selector: 'app-page-help',
  standalone: true,
  imports: [ButtonComponent, IconComponent, ModalComponent],
  templateUrl: './page-help.html',
  styleUrl: './page-help.scss',
})
export class PageHelpComponent implements OnInit {
  @Input({ required: true }) key!: string;
  /** Register as the current page's help (sidebar Help menu). Turn off inside dialogs. */
  @Input() page = true;

  private readonly service = inject(PageHelpService);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  /** Set when this button is declared inside an `<app-modal>`: it then sits in that dialog's header. */
  private readonly parentModal = inject(ModalComponent, { optional: true });
  private readonly lastRequest = signal(this.service.openRequest());
  readonly open = signal(false);

  get help() {
    return PAGE_HELP[this.key];
  }

  readonly guideUrl = computed(() => `/help/hirehub-walkthrough.html#${encodeURIComponent(this.help?.guide ?? '')}`);

  constructor() {
    effect(() => {
      const request = this.service.openRequest();
      if (request !== untracked(this.lastRequest)) {
        this.lastRequest.set(request);
        if (this.page && this.service.current() === this.key) {
          this.open.set(true);
        }
      }
    });
    afterNextRender(() => {
      const target = this.parentModal?.headerActions.nativeElement;
      if (!target) return;
      const origin = this.host.nativeElement.parentElement;
      target.appendChild(this.host.nativeElement);
      // A wrapper that only held the button would leave an empty gap in the dialog body.
      if (origin && origin !== target && origin.children.length === 0) origin.style.display = 'none';
    });
    inject(DestroyRef).onDestroy(() => {
      if (this.page) {
        this.service.unregister(this.key);
      }
    });
  }

  ngOnInit(): void {
    if (this.page) {
      this.service.register(this.key);
    }
  }
}
