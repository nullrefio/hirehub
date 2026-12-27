import { DatePipe } from '@angular/common';
import { Component, OnDestroy, effect, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { CardComponent } from '../../../shared/components/card/card';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton';
import { CareersService, PublicCompanyModel, PublicJobDetailModel } from '../careers.service';
import { JobPostingSchemaService, metaDescription } from '../job-posting-schema';
import { ReferralLinkService } from '../referral-link';
import { formatCompensationRange } from '../../../shared/utils/compensation';

/**
 * Public job detail page. No "Apply" affordance — application flow is out
 * of scope until Chunk 7 (see TIER0-CHUNK6-SPEC.md).
 */
@Component({
  selector: 'app-job-detail',
  standalone: true,
  imports: [RouterLink, CardComponent, DatePipe, SkeletonComponent],
  templateUrl: './job-detail.html',
  styleUrl: './job-detail.scss',
})
export class JobDetailComponent implements OnDestroy {
  private readonly route = inject(ActivatedRoute);
  private readonly careersService = inject(CareersService);
  private readonly schema = inject(JobPostingSchemaService);

  readonly tenantSlug = this.route.snapshot.paramMap.get('tenantSlug')!;
  private readonly jobId = this.route.snapshot.paramMap.get('jobId')!;

  /** Phase 3: a candidate's referral link (`?ref=`) is remembered for the apply form and reported once as opened. */
  private readonly referralCode = inject(ReferralLinkService).resolve(this.tenantSlug, this.route.snapshot.queryParamMap.get('ref'));

  /** Chunk 49c: keep `?src=flyer` on the Apply link so the apply page can report the flyer as the source; phase 3: and the referral code, so a
   *  new tab or a cleared session still applies with it. */
  readonly applyQueryParams: { src?: string; ref?: string } | null = this.buildApplyQueryParams();

  readonly job = signal<PublicJobDetailModel | null>(null);
  readonly company = signal<PublicCompanyModel | null>(null);
  readonly loading = signal(true);
  readonly notFound = signal(false);

  constructor() {
    // Google for Jobs: JSON-LD, title and description follow the loaded job (and the company, once it arrives).
    effect(() => {
      const job = this.job();
      if (!job) return;
      const company = this.company();
      this.schema.setJobPosting(job, company);
      this.schema.setPage(company?.name ? `${job.title} at ${company.name}` : job.title, metaDescription(job));
    });

    this.careersService.getCompany(this.tenantSlug).subscribe({
      next: (company) => this.company.set(company),
      error: () => {
        // Branding is a nice-to-have on this page; a failure to load it
        // shouldn't block showing the job itself.
      },
    });

    this.careersService.getJob(this.tenantSlug, this.jobId).subscribe({
      next: (job) => {
        this.job.set(job);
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

  private buildApplyQueryParams(): { src?: string; ref?: string } | null {
    const params: { src?: string; ref?: string } = {};
    if (this.route.snapshot.queryParamMap.get('src') === 'flyer') params.src = 'flyer';
    if (this.referralCode) params.ref = this.referralCode;
    return Object.keys(params).length > 0 ? params : null;
  }

  formatCompensation(job: PublicJobDetailModel): string | null {
    return formatCompensationRange(job);
  }
}
