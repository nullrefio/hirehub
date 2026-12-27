import { Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, NavigationEnd, Router, RouterLink, RouterOutlet } from '@angular/router';
import { catchError, filter, map, of } from 'rxjs';
import { SkeletonListComponent } from '../../../shared/components/skeleton/skeleton-list';
import { CardComponent } from '../../../shared/components/card/card';
import { Job } from '../../../shared/models/job';
import { formatCompensationRange } from '../../../shared/utils/compensation';
import { JobSummaryDialogComponent } from '../job-summary/job-summary-dialog';
import { describeJobFilter, isJobFilterActive, matchesJobFilter, parseJobLocationState, readJobFilter } from '../../../shared/utils/job-filter';
import { JobService } from '../../../shared/services/job.service';
import { HintComponent } from '../../../shared/components/hint/hint';
import { usePageTour } from '../../../shared/tours';
import { JOBS_TOUR } from './job-list.tour';
import { PageHelpComponent } from '../../../shared/components/page-help/page-help';

/**
 * Staff-facing job list. Originally shipped as a click-through-only page with "no
 * create/edit-job-title affordance, no other job settings" (Website/AGENTS.md's Chunk 11
 * design note about a per-job scorecard editor turned out to overstate what existed here --
 * see this file's own prior doc comment / PROGRESS.md's Chunk 23 entries for the full
 * history). That gap is now closed: features/jobs/job-form (`app-job-form`, routed at
 * `/jobs/new` and `/jobs/:id/edit`) provides the create/edit affordance this page itself
 * still doesn't build inline -- this list links out to it (a "New job" action here, an
 * "Edit" link per row) rather than editing in place. Viewing a job's scorecard is still a
 * separate destination (`/jobs/:id/scorecard`, features/jobs/job-scorecard) -- this page
 * links to both, never merges them. Gated at the route level by Permission.ManageJobs.
 *
 * Chunk 55d: the list can be narrowed by query string (`?open=1&specialty=ICU&state=TX`, see `shared/utils/job-filter.ts`), which is how a cell of the Demand tab's heat grid opens "the jobs in this cell". There is no
 * filter bar; a banner says what the list is narrowed to and links back to all jobs. The filter runs in the browser on the list the server returned.
 */
@Component({
  selector: 'app-job-list',
  standalone: true,
  imports: [PageHelpComponent, HintComponent, JobSummaryDialogComponent, RouterLink, RouterOutlet, CardComponent, SkeletonListComponent],
  templateUrl: './job-list.html',
  styleUrl: './job-list.scss',
})
export class JobListComponent {
  private readonly jobService = inject(JobService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);

  readonly jobs = signal<Job[]>([]);
  /** The job whose Summary dialog is open (Chunk 57b). */
  readonly summaryJob = signal<Job | null>(null);
  readonly loading = signal(true);
  readonly loadError = signal(false);

  /** What the query string narrows the list to (nothing, by default). */
  readonly jobFilter = toSignal(this.route.queryParamMap.pipe(map((params) => readJobFilter((name) => params.get(name)))), {
    initialValue: readJobFilter((name) => this.route.snapshot.queryParamMap.get(name)),
  });
  readonly filterActive = computed(() => isJobFilterActive(this.jobFilter()));
  readonly filterText = computed(() => describeJobFilter(this.jobFilter()));
  readonly visibleJobs = computed(() => {
    const filterNow = this.jobFilter();
    return isJobFilterActive(filterNow) ? this.jobs().filter((job) => matchesJobFilter(job, filterNow)) : this.jobs();
  });

  constructor() {
    usePageTour(JOBS_TOUR);
    this.load();

    // The create/edit dialog is a child route rendered in our outlet, so this component stays alive
    // while it is open. Reload when the dialog closes back to the bare list so a saved edit shows.
    this.router.events
      .pipe(
        filter((e): e is NavigationEnd => e instanceof NavigationEnd),
        filter((e) => e.urlAfterRedirects.split(/[?#]/)[0] === '/jobs'),
        takeUntilDestroyed(),
      )
      .subscribe(() => this.load());
  }

  /** Trimmed location, or null when unset/blank (so the template omits the item entirely). */
  locationText(job: Job): string | null {
    return job.location?.trim() || null;
  }

  /**
   * Chunk 53c: the US state at the end of the job's location ("Portland, OR" gives "OR"), read by the same rule as the Demand tab, or null when the location has none ("Remote - US", a spelled-out state, blank). Never guessed:
   * a job without a parseable state gets no "Licensed candidates" link.
   */
  licensedState(job: Job): string | null {
    return parseJobLocationState(job.location);
  }

  /** Reuses the careers pages' formatter; null unless all four compensation fields are set. */
  salaryText(job: Job): string | null {
    return formatCompensationRange(job);
  }

  /** A flyer is only useful for a job the public career site shows (PublicJobVisibility: posted, open, not confidential). */
  canPrintFlyer(job: Job): boolean {
    return job.isPosted && job.isOpen && !job.isConfidential;
  }

  private load(): void {
    this.jobService
      .list()
      .pipe(
        catchError(() => {
          this.loadError.set(true);
          return of<Job[]>([]);
        }),
      )
      .subscribe((jobs) => {
        this.jobs.set(jobs);
        this.loading.set(false);
      });
  }
}
