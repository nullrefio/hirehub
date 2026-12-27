import { DatePipe } from '@angular/common';
import { Component, OnDestroy, effect, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { CardComponent } from '../../../shared/components/card/card';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton';
import { SkeletonListComponent } from '../../../shared/components/skeleton/skeleton-list';
import { CareersService, PublicCompanyModel, PublicJobModel } from '../careers.service';
import { JobPostingSchemaService } from '../job-posting-schema';
import { ReferralLinkService } from '../referral-link';
import { formatCompensationRange } from '../../../shared/utils/compensation';

/**
 * Public, unauthenticated job board for one tenant (career.slug resolved by
 * PublicTenantResolutionMiddleware on the API side from :tenantSlug in the URL).
 * Deliberately has no "Apply" affordance — application flow is out of scope
 * until Chunk 7 (see TIER0-CHUNK6-SPEC.md).
 */
@Component({
  selector: 'app-job-list',
  standalone: true,
  imports: [RouterLink, CardComponent, DatePipe, SkeletonComponent, SkeletonListComponent],
  templateUrl: './job-list.html',
  styleUrl: './job-list.scss',
})
export class JobListComponent implements OnDestroy {
  private readonly route = inject(ActivatedRoute);
  private readonly careersService = inject(CareersService);
  private readonly schema = inject(JobPostingSchemaService);

  readonly tenantSlug = this.route.snapshot.paramMap.get('tenantSlug')!;

  /** Phase 3: a candidate's referral link (`?ref=`) is remembered for the apply form and reported once as opened. */
  private readonly referralCode = inject(ReferralLinkService).resolve(this.tenantSlug, this.route.snapshot.queryParamMap.get('ref'));

  readonly jobs = signal<PublicJobModel[]>([]);
  readonly company = signal<PublicCompanyModel | null>(null);
  readonly loading = signal(true);
  readonly notFound = signal(false);

  constructor() {
    effect(() => {
      const company = this.company();
      if (!company?.name) return;
      const description = (company.headline || company.careerSiteDescription || '').replace(/\s+/g, ' ').trim();
      this.schema.setPage(
        `${company.name} careers`,
        description ? (description.length > 160 ? `${description.slice(0, 157).trimEnd()}...` : description) : null,
      );
    });

    this.careersService.getCompany(this.tenantSlug).subscribe({
      next: (company) => this.company.set(company),
      error: () => this.notFound.set(true),
    });

    this.careersService.listJobs(this.tenantSlug).subscribe({
      next: (jobs) => {
        this.jobs.set(jobs);
        this.loading.set(false);
      },
      error: () => {
        this.notFound.set(true);
        this.loading.set(false);
      },
    });
  }

  ngOnDestroy(): void {
    this.schema.clear();
  }

  formatCompensation(job: PublicJobModel): string | null {
    return formatCompensationRange(job);
  }
}
