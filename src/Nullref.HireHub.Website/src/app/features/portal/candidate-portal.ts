import { Component, inject, signal } from '@angular/core';
import { NgClass } from '@angular/common';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { CardComponent } from '../../shared/components/card/card';
import { SkeletonComponent } from '../../shared/components/skeleton/skeleton';
import { PublicPortalService } from '../../api/services/public-portal.service';
import { PublicTicketStatusModel } from '../../api/models/public-ticket-status-model';
import { StageKindConstants } from '../../api/models/stage-kind-constants';

@Component({
  selector: 'app-candidate-portal',
  standalone: true,
  imports: [RouterLink, CardComponent, NgClass, SkeletonComponent],
  templateUrl: './candidate-portal.html',
  styleUrl: './candidate-portal.scss',
})
export class CandidatePortalComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly portalService = inject(PublicPortalService);

  readonly tenantSlug = this.route.snapshot.paramMap.get('tenantSlug')!;
  readonly token = this.route.snapshot.paramMap.get('token')!;

  readonly status = signal<PublicTicketStatusModel | null>(null);
  readonly loading = signal(true);
  readonly notFound = signal(false);

  constructor() {
    this.portalService.apiV1PublicTenantSlugPortalTokenGet({
      tenantSlug: this.tenantSlug,
      token: this.token,
    }).subscribe({
      next: (res) => {
        this.status.set(res);
        this.loading.set(false);
      },
      error: () => {
        this.notFound.set(true);
        this.loading.set(false);
      },
    });
  }

  // Fixed during the Website build-breakage remediation session: this switched on
  // 1/2/3/4 (StageKindConstants' underlying C# ordinal values), which stopped matching
  // the wire format once commit 2ef12cd added a global `JsonStringEnumConverter` to
  // Program.cs -- the exact same bug class Chunk 20 Session 2 fixed for
  // `getStageKindBadge` in features/analytics/analytics.ts. Switches on the real
  // StageKindConstants string values now.
  getStageBadgeClass(kind: StageKindConstants | null | undefined): string {
    switch (kind) {
      case StageKindConstants.Hired:
        return 'portal-badge--hired';
      case StageKindConstants.Rejected:
        return 'portal-badge--rejected';
      case StageKindConstants.Withdrawn:
        return 'portal-badge--withdrawn';
      case StageKindConstants.OnHold:
        return 'portal-badge--on-hold';
      default:
        return 'portal-badge--active';
    }
  }
}
