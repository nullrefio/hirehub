import { Component, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { CardComponent } from '../../shared/components/card/card';
import { ButtonComponent } from '../../shared/components/button/button';
import { SkeletonComponent } from '../../shared/components/skeleton/skeleton';
import { PublicSchedulingService } from '../../api/services/public-scheduling.service';
import { PublicInterviewSlotOfferModel } from '../../api/models/public-interview-slot-offer-model';
import { PublicInterviewConfirmationModel } from '../../api/models/public-interview-confirmation-model';

@Component({
  selector: 'app-scheduling',
  standalone: true,
  imports: [RouterLink, CardComponent, ButtonComponent, DatePipe, SkeletonComponent],
  templateUrl: './scheduling.html',
  styleUrl: './scheduling.scss',
})
export class SchedulingComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly schedulingService = inject(PublicSchedulingService);

  readonly tenantSlug = this.route.snapshot.paramMap.get('tenantSlug')!;
  readonly token = this.route.snapshot.paramMap.get('token')!;

  readonly offer = signal<PublicInterviewSlotOfferModel | null>(null);
  readonly selectedOptionId = signal<string | null>(null);
  readonly confirmation = signal<PublicInterviewConfirmationModel | null>(null);
  readonly loading = signal(true);
  readonly invalid = signal(false);
  readonly submitting = signal(false);
  readonly error = signal<string | null>(null);

  constructor() {
    this.schedulingService.apiV1PublicTenantSlugSchedulingTokenGet({
      tenantSlug: this.tenantSlug,
      token: this.token,
    }).subscribe({
      next: (res) => {
        this.offer.set(res);
        this.loading.set(false);
        // Pre-select first unselected slot if available
        if (res.options && res.options.length > 0) {
          const first = res.options.find((o) => !o.wasSelected) || res.options[0];
          this.selectedOptionId.set(first.id);
        }
      },
      error: () => {
        this.invalid.set(true);
        this.loading.set(false);
      },
    });
  }

  selectOption(id: string): void {
    this.selectedOptionId.set(id);
    this.error.set(null);
  }

  onConfirm(): void {
    const optionId = this.selectedOptionId();
    if (!optionId) {
      this.error.set('Please select an available interview time.');
      return;
    }

    if (this.submitting()) {
      return;
    }
    this.submitting.set(true);
    this.error.set(null);

    this.schedulingService.apiV1PublicTenantSlugSchedulingTokenSelectPost({
      tenantSlug: this.tenantSlug,
      token: this.token,
      body: { interviewSlotOptionId: optionId },
    }).subscribe({
      next: (res) => {
        this.confirmation.set(res);
        this.submitting.set(false);
      },
      error: (err) => {
        this.submitting.set(false);
        if (err.status === 404 || err.status === 410) {
          this.invalid.set(true);
        } else {
          this.error.set(
            err.error?.message || 'Failed to confirm selected slot. The slot may have just been claimed or expired.'
          );
        }
      },
    });
  }
}
