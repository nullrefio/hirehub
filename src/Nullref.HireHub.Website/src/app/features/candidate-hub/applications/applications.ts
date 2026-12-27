import { DatePipe, NgClass } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { catchError, forkJoin, of } from 'rxjs';
import { CandidateApplicationModel } from '../../../api/models/candidate-application-model';
import { CandidateHubMeModel } from '../../../api/models/candidate-hub-me-model';
import { CandidatePendingActionKindConstants } from '../../../api/models/candidate-pending-action-kind-constants';
import { CandidatePendingActionModel } from '../../../api/models/candidate-pending-action-model';
import { StageKindConstants } from '../../../api/models/stage-kind-constants';
import { CandidateHubService } from '../../../api/services/candidate-hub.service';
import { CandidateMessageService } from '../../../api/services/candidate-message.service';
import { CandidateSessionService } from '../../../core/candidate/candidate-session.service';
import { ButtonComponent } from '../../../shared/components/button/button';
import { CardComponent } from '../../../shared/components/card/card';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton';

/**
 * The signed-in candidate's applications across the tenant, with a prominent button for each
 * thing waiting on them (pick an interview time, review an offer). Those buttons open the
 * existing token-based scheduling and offer pages unchanged. A 401 from the API is handled by
 * candidateAuthInterceptor (session cleared, back to sign-in).
 */
@Component({
  selector: 'app-candidate-applications',
  standalone: true,
  imports: [DatePipe, NgClass, RouterLink, ButtonComponent, CardComponent, SkeletonComponent],
  templateUrl: './applications.html',
  styleUrl: './applications.scss',
})
export class CandidateApplicationsComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly api = inject(CandidateHubService);
  private readonly messageApi = inject(CandidateMessageService);
  private readonly session = inject(CandidateSessionService);

  readonly tenantSlug = this.route.snapshot.paramMap.get('tenantSlug')!;

  readonly me = signal<CandidateHubMeModel | null>(null);
  readonly applications = signal<CandidateApplicationModel[]>([]);
  readonly unread = signal(0);
  readonly loading = signal(true);
  readonly failed = signal(false);

  constructor() {
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.failed.set(false);
    forkJoin({
      me: this.api.apiV1CandidateMeGet(),
      applications: this.api.apiV1CandidateApplicationsGet(),
      // The unread badge is a nicety: never let it fail the page.
      unread: this.messageApi.apiV1CandidateMessagesUnreadCountGet().pipe(catchError(() => of({ count: 0 }))),
    }).subscribe({
      next: ({ me, applications, unread }) => {
        this.me.set(me);
        this.unread.set(unread.count ?? 0);
        this.applications.set(applications.items ?? []);
        this.loading.set(false);
      },
      error: () => {
        this.failed.set(true);
        this.loading.set(false);
      },
    });
  }

  signOut(): void {
    this.session.signOut();
    void this.router.navigate(['/careers', this.tenantSlug, 'my']);
  }

  actionLink(action: CandidatePendingActionModel): string[] {
    return action.kind === CandidatePendingActionKindConstants.RespondToOffer
      ? ['/offers', this.tenantSlug, action.token]
      : ['/scheduling', this.tenantSlug, action.token];
  }

  actionLabel(action: CandidatePendingActionModel): string {
    return action.kind === CandidatePendingActionKindConstants.RespondToOffer ? 'Review your offer' : 'Pick an interview time';
  }

  // Same mapping as CandidatePortalComponent.getStageBadgeClass (StageKindConstants string values).
  getStageBadgeClass(kind: StageKindConstants | null | undefined): string {
    switch (kind) {
      case StageKindConstants.Hired:
        return 'hub-badge--hired';
      case StageKindConstants.Rejected:
        return 'hub-badge--rejected';
      case StageKindConstants.Withdrawn:
        return 'hub-badge--withdrawn';
      case StageKindConstants.OnHold:
        return 'hub-badge--on-hold';
      default:
        return 'hub-badge--active';
    }
  }
}
