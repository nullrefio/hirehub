import { DatePipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { catchError, of } from 'rxjs';
import { CardComponent } from '../../../shared/components/card/card';
import { SkeletonListComponent } from '../../../shared/components/skeleton/skeleton-list';
import { AuthService } from '../../../core/auth/auth.service';
import { TicketLookupService } from '../../../shared/services/ticket-lookup.service';
import { Scorecard } from '../../../shared/models/scorecard';
import { ScorecardService } from '../../../shared/services/scorecard.service';
import { InterviewKit } from '../../../shared/models/interview-kit';
import { InterviewKitService } from '../../../shared/services/interview-kit.service';
import { ScorecardSubmission } from '../../../shared/models/scorecard-submission';
import { ScorecardSubmissionService } from '../../../shared/services/scorecard-submission.service';
import { ScorecardSubmissionStatusConstants } from '../../../api/models/scorecard-submission-status-constants';
import { TicketService } from '../../board/ticket.service';
import { HintComponent } from '../../../shared/components/hint/hint';
import { PageHelpComponent } from '../../../shared/components/page-help/page-help';

/**
 * Submission review list for one interview kit (TIER0-CHUNK11-SPEC.md §0 Decision 6). Routed at
 * `tickets/:ticketId/interview-panels/:panelId/kit/submissions` — same panel-keyed resolution as
 * scorecard-submission-form.ts (kit is reached by panelId, then every submission call underneath
 * uses the resolved `kit.id`).
 *
 * Calls `GET /interview-kits/{kitId}/submissions` and renders exactly whatever rows come back.
 * The server, not this component, decides visibility: it may be just the caller's own row, or
 * every panelist's row, depending on server-side state (own submission already `Submitted`, or
 * the caller holds the tenant-wide `ViewScorecards` bypass) — no attempt is made here to infer
 * or pre-compute which case applies.
 */
@Component({
  selector: 'app-submission-review',
  standalone: true,
  imports: [PageHelpComponent, HintComponent, DatePipe, RouterLink, CardComponent, SkeletonListComponent],
  templateUrl: './submission-review.html',
  styleUrl: './submission-review.scss',
})
export class SubmissionReviewComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly authService = inject(AuthService);
  private readonly lookup = inject(TicketLookupService);
  private readonly ticketService = inject(TicketService);
  private readonly scorecardService = inject(ScorecardService);
  private readonly interviewKitService = inject(InterviewKitService);
  private readonly submissionService = inject(ScorecardSubmissionService);

  readonly ticketId = this.route.snapshot.paramMap.get('ticketId')!;
  readonly panelId = this.route.snapshot.paramMap.get('panelId')!;

  readonly loading = signal(true);
  readonly loadError = signal(false);
  readonly kit = signal<InterviewKit | null>(null);
  /** Best-effort — used only to resolve attribute names for display; a failed fetch still
   * renders the list, just with raw attribute ids where a name would have gone. */
  readonly scorecard = signal<Scorecard | null>(null);
  readonly submissions = signal<ScorecardSubmission[]>([]);

  readonly currentUserId = computed(() => this.authService.currentUser()?.userId);

  /** TIER0-CHUNK11-SPEC.md §0 Decision 6's own UI guidance: when there's exactly one row and
   * it's the caller's own unsubmitted draft, this isn't "everyone else has nothing to show" —
   * it's "you haven't unlocked the rest of the panel's scorecards yet." */
  readonly showSubmitYoursHint = computed(() => {
    const rows = this.submissions();
    if (rows.length !== 1) return false;
    const only = rows[0];
    return (
      only.interviewerUserId === this.currentUserId() &&
      only.status === ScorecardSubmissionStatusConstants.Draft
    );
  });

  constructor() {
    this.load();
  }

  private load(): void {
    this.loading.set(true);
    this.loadError.set(false);

    this.lookup.ensureLoaded().subscribe(() => {
      this.ticketService.get(this.ticketId).subscribe({
        next: (ticket) => this.loadKitAndScorecard(ticket.jobId),
        error: () => {
          this.loading.set(false);
          this.loadError.set(true);
        },
      });
    });
  }

  private loadKitAndScorecard(jobId: string): void {
    this.interviewKitService.get(this.panelId).subscribe({
      next: (kit) => {
        this.kit.set(kit);
        this.scorecardService
          .get(jobId)
          .pipe(catchError(() => of(null)))
          .subscribe((scorecard) => {
            this.scorecard.set(scorecard);
            this.loadSubmissions(kit.id);
          });
      },
      error: () => {
        this.loading.set(false);
        this.loadError.set(true);
      },
    });
  }

  private loadSubmissions(kitId: string): void {
    this.submissionService.list(kitId).subscribe({
      next: (rows) => {
        this.submissions.set(rows);
        this.loading.set(false);
      },
      error: () => {
        this.loading.set(false);
        this.loadError.set(true);
      },
    });
  }

  interviewerName(userId: string): string {
    return this.lookup.userName(userId) ?? userId;
  }

  attributeName(attributeId: string): string {
    for (const category of this.scorecard()?.categories ?? []) {
      const attribute = category.attributes.find((a) => a.id === attributeId);
      if (attribute) return `${category.name} — ${attribute.name}`;
    }
    return attributeId;
  }

  questionText(customQuestionId: string): string {
    return this.kit()?.customQuestions.find((q) => q.id === customQuestionId)?.text ?? customQuestionId;
  }

  isMine(submission: ScorecardSubmission): boolean {
    return submission.interviewerUserId === this.currentUserId();
  }
}
