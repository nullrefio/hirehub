import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { CardComponent } from '../../shared/components/card/card';
import { ButtonComponent } from '../../shared/components/button/button';
import { FormFieldComponent } from '../../shared/components/form-field/form-field';
import { SkeletonComponent } from '../../shared/components/skeleton/skeleton';
import { PublicOfferService } from '../../api/services/public-offer.service';
import { PublicOfferDeclineReasonService } from '../../api/services/public-offer-decline-reason.service';
import { OfferDeclineReasonModel } from '../../api/models/offer-decline-reason-model';
import { PublicOfferModel } from '../../api/models/public-offer-model';
import { OfferStatusConstants } from '../../api/models/offer-status-constants';

@Component({
  selector: 'app-offer-acceptance',
  standalone: true,
  imports: [RouterLink, FormsModule, CardComponent, ButtonComponent, FormFieldComponent, SkeletonComponent],
  templateUrl: './offer-acceptance.html',
  styleUrl: './offer-acceptance.scss',
})
export class OfferAcceptanceComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly offerService = inject(PublicOfferService);
  private readonly declineReasonService = inject(PublicOfferDeclineReasonService);

  readonly tenantSlug = this.route.snapshot.paramMap.get('tenantSlug')!;
  readonly token = this.route.snapshot.paramMap.get('token')!;

  readonly offer = signal<PublicOfferModel | null>(null);
  readonly loading = signal(true);
  readonly invalid = signal(false);
  readonly submitting = signal(false);
  readonly error = signal<string | null>(null);

  readonly signedByName = signal('');
  readonly declineReasons = signal<OfferDeclineReasonModel[]>([]);
  readonly selectedDeclineReasonId = signal<string>('');
  private declineReasonsRequested = false;
  readonly actionStep = signal<'review' | 'sign' | 'decline' | 'accepted' | 'declined'>('review');

  constructor() {
    this.offerService.apiV1PublicTenantSlugOffersTokenGet({
      tenantSlug: this.tenantSlug,
      token: this.token,
    }).subscribe({
      next: (res) => {
        this.offer.set(res);
        this.loading.set(false);
        if (res.status === OfferStatusConstants.Accepted) {
          this.actionStep.set('accepted');
        } else if (res.status === OfferStatusConstants.Declined) {
          this.actionStep.set('declined');
        }
      },
      error: () => {
        this.invalid.set(true);
        this.loading.set(false);
      },
    });
  }

  get isExtended(): boolean {
    return this.offer()?.status === OfferStatusConstants.Extended;
  }

  openSignDialog(): void {
    this.error.set(null);
    this.actionStep.set('sign');
  }

  openDeclineDialog(): void {
    this.error.set(null);
    this.actionStep.set('decline');
    this.loadDeclineReasons();
  }

  private loadDeclineReasons(): void {
    if (this.declineReasonsRequested) {
      return;
    }
    this.declineReasonsRequested = true;
    // Best-effort: the picker is optional, so a failure leaves the list empty and never blocks declining.
    this.declineReasonService.apiV1PublicTenantSlugOfferDeclineReasonsGet({
      tenantSlug: this.tenantSlug,
    }).subscribe({
      next: (res) => this.declineReasons.set(res.items ?? []),
      error: () => this.declineReasons.set([]),
    });
  }

  cancelDialog(): void {
    this.error.set(null);
    this.actionStep.set('review');
  }

  confirmAccept(): void {
    const name = this.signedByName().trim();
    if (!name) {
      this.error.set('Please type your full legal name to sign and accept.');
      return;
    }

    this.submitting.set(true);
    this.error.set(null);

    this.offerService.apiV1PublicTenantSlugOffersTokenAcceptPost({
      tenantSlug: this.tenantSlug,
      token: this.token,
      body: { signedByName: name },
    }).subscribe({
      next: (res) => {
        this.offer.set(res);
        this.submitting.set(false);
        this.actionStep.set('accepted');
      },
      error: (err) => {
        this.submitting.set(false);
        if (err.status === 404 || err.status === 410) {
          this.invalid.set(true);
        } else {
          this.error.set(err.error?.message || 'Unable to accept this offer. Please try again or contact the hiring team.');
        }
      },
    });
  }

  confirmDecline(): void {
    const reasonId = this.selectedDeclineReasonId();
    this.submitting.set(true);
    this.error.set(null);

    this.offerService.apiV1PublicTenantSlugOffersTokenDeclinePost({
      tenantSlug: this.tenantSlug,
      token: this.token,
      body: reasonId ? { offerDeclineReasonId: reasonId } : {},
    }).subscribe({
      next: (res) => {
        this.offer.set(res);
        this.submitting.set(false);
        this.actionStep.set('declined');
      },
      error: (err) => {
        this.submitting.set(false);
        if (err.status === 404 || err.status === 410) {
          this.invalid.set(true);
        } else {
          this.error.set(err.error?.message || 'Unable to decline this offer. Please try again.');
        }
      },
    });
  }
}
