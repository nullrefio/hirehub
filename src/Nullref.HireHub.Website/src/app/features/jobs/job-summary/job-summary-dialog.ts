import { Component, EventEmitter, Input, OnInit, Output, inject, signal } from '@angular/core';
import { SummaryModel } from '../../../api/models/summary-model';
import { Permission } from '../../../core/auth/auth.models';
import { AuthService } from '../../../core/auth/auth.service';
import { ButtonComponent } from '../../../shared/components/button/button';
import { ModalComponent } from '../../../shared/components/modal/modal';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton';
import { SummaryCardsComponent } from '../../../shared/components/summary-cards/summary-cards';
import { LicenceReachComponent } from '../licence-reach/licence-reach';
import { NearbyCandidatesComponent } from '../nearby-candidates/nearby-candidates';
import { JobService } from '../../../shared/services/job.service';

/**
 * Chunk 57b: the Summary of one job, as a dialog over the job list: the same cards and "Candidates by stage" donut as a client's Summary tab, from `GET jobs/{id}/summary` (same builder on the
 * server). Needs the board permission; without it, or for a confidential job the viewer cannot see, the server answers 403 / 404 and the dialog says it cannot show the summary.
 */
@Component({
  selector: 'app-job-summary-dialog',
  standalone: true,
  imports: [ModalComponent, ButtonComponent, SkeletonComponent, SummaryCardsComponent, LicenceReachComponent, NearbyCandidatesComponent],
  template: `
    <app-modal [title]="title" subtitle="Summary" size="lg" [closeOnBackdrop]="true" (closed)="closed.emit()">
      @if (loading()) {
        <app-skeleton variant="block" height="8rem" />
      } @else if (summary(); as s) {
        <app-summary-cards [summary]="s" />
        @if (canViewCandidates) {
          <app-licence-reach [jobId]="jobId" />
          <app-nearby-candidates [jobId]="jobId" [facilityId]="facilityId" />
        }
      } @else {
        <p role="alert" data-testid="job-summary-error">Couldn't show the summary for this job.</p>
      }
      <div class="modal-actions">
        <app-button variant="ghost" (clicked)="closed.emit()">Close</app-button>
      </div>
    </app-modal>
  `,
})
export class JobSummaryDialogComponent implements OnInit {
  @Input({ required: true }) jobId!: string;
  @Input() title = 'Job';
  /** Chunk 68c: the job's facility, so "See all on the candidate list" can link to the radius search from it. */
  @Input() facilityId: string | null = null;
  @Output() closed = new EventEmitter<void>();

  private readonly jobs = inject(JobService);
  private readonly auth = inject(AuthService);
  /** Chunk 66b: the licence-reach bar lists people, so it is for a viewer who may view candidates (the server checks it too). */
  readonly canViewCandidates = this.auth.hasPermission(Permission.ViewCandidates);
  readonly loading = signal(true);
  readonly summary = signal<SummaryModel | null>(null);

  ngOnInit(): void {
    this.jobs.summary(this.jobId).subscribe({
      next: (s) => {
        this.summary.set(s);
        this.loading.set(false);
      },
      error: () => this.loading.set(false),
    });
  }
}
