import { Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Permission } from '../../../core/auth/auth.models';
import { AuthService } from '../../../core/auth/auth.service';
import { PageHelpComponent } from '../../../shared/components/page-help/page-help';
import { SetupStatus } from '../../../shared/models/setup';
import { SetupService } from '../../../shared/services/setup.service';
import { HelpPreferencesService } from '../../../shared/tours/help-preferences.service';
import { SETUP_STEPS, isSetupComplete, stepsDone } from '../setup-steps';

/**
 * The board's dismissible "Getting started (6 of 8)" card (Chunk 48). Shown only to staff who can use the wizard
 * (ManageCompanySettings), only while a step is not done, and never after they dismiss it; the dismissal lives in
 * HelpPreferencesService's per-user record. A failed or forbidden status call just leaves the card hidden.
 */
@Component({
  selector: 'app-setup-card',
  standalone: true,
  imports: [RouterLink, PageHelpComponent],
  template: `
    @if (visible()) {
      <section class="setup-card-banner" aria-label="Getting started">
        <div class="setup-card-banner__text">
          <strong>Getting started ({{ done() }} of {{ total }})</strong>
          <span>Finish setting up your workspace: {{ nextStepTitle() }} is next.</span>
        </div>
        <a class="setup-card-banner__link" routerLink="/setup">Continue setup</a>
        <app-page-help key="setup-card" [page]="false" />
        <button type="button" class="setup-card-banner__dismiss" aria-label="Dismiss getting started" (click)="dismiss()">×</button>
      </section>
    }
  `,
  styles: `
    .setup-card-banner {
      display: flex;
      align-items: center;
      gap: var(--space-3);
      flex-wrap: wrap;
      margin-bottom: var(--space-4);
      padding: var(--space-3) var(--space-4);
      border: 1px solid var(--color-border);
      border-left: 4px solid var(--color-primary);
      border-radius: var(--radius-md);
      background: var(--color-surface);
    }

    .setup-card-banner__text {
      display: flex;
      flex-direction: column;
      flex: 1 1 16rem;
      font-size: 0.9rem;
      color: var(--color-text-muted);
    }

    .setup-card-banner__text strong {
      color: var(--color-text);
    }

    .setup-card-banner__link {
      padding: 0.4rem 0.8rem;
      border-radius: var(--radius-sm);
      background: var(--color-primary);
      color: var(--color-primary-contrast);
      font-size: 0.85rem;
      font-weight: 600;
      text-decoration: none;
    }

    .setup-card-banner__dismiss {
      border: 0;
      background: transparent;
      color: var(--color-text-muted);
      font-size: 1.25rem;
      line-height: 1;
      cursor: pointer;
    }
  `,
})
export class SetupCardComponent {
  private readonly auth = inject(AuthService);
  private readonly prefs = inject(HelpPreferencesService);

  readonly total = SETUP_STEPS.length;
  private readonly status = signal<SetupStatus | null>(null);

  readonly done = computed(() => {
    const status = this.status();
    return status ? stepsDone(status) : 0;
  });
  readonly nextStepTitle = computed(() => {
    const status = this.status();
    return (status ? SETUP_STEPS.find((s) => !s.done(status)) : undefined)?.title.toLowerCase() ?? '';
  });
  readonly visible = computed(() => {
    const status = this.status();
    return status !== null && !isSetupComplete(status) && !this.prefs.setupCardDismissed();
  });

  constructor() {
    if (this.auth.hasPermission(Permission.ManageCompanySettings) && !this.prefs.setupCardDismissed()) {
      inject(SetupService)
        .status()
        .subscribe({ next: (status) => this.status.set(status), error: () => undefined });
    }
  }

  dismiss(): void {
    this.prefs.dismissSetupCard();
  }
}
