import { DatePipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { ButtonComponent } from '../../../shared/components/button/button';
import { CardComponent } from '../../../shared/components/card/card';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton';
import { FormFieldComponent } from '../../../shared/components/form-field/form-field';
import { ToastService } from '../../../shared/notifications/toast.service';
import { extractServerErrorMessage } from '../../../shared/utils/http-error';
import { Scorecard, ScorecardAttribute } from '../../../shared/models/scorecard';
import { ScorecardService } from '../../../shared/services/scorecard.service';
import { InterviewKit } from '../../../shared/models/interview-kit';
import { InterviewKitService } from '../../../shared/services/interview-kit.service';
import { ScorecardSubmission, SaveScorecardSubmissionPayload } from '../../../shared/models/scorecard-submission';
import { ScorecardSubmissionService } from '../../../shared/services/scorecard-submission.service';
import { ScorecardRatingConstants } from '../../../api/models/scorecard-rating-constants';
import { ScorecardSubmissionStatusConstants } from '../../../api/models/scorecard-submission-status-constants';
import { TicketService } from '../../board/ticket.service';
import { HintComponent } from '../../../shared/components/hint/hint';
import { PageHelpComponent } from '../../../shared/components/page-help/page-help';

/** The four-point Greenhouse-style scale (ScorecardRatingConstants), offered everywhere a
 * rating is picked (per-attribute and overall recommendation). */
const RATING_OPTIONS: ScorecardRatingConstants[] = [
  ScorecardRatingConstants.StrongNo,
  ScorecardRatingConstants.No,
  ScorecardRatingConstants.Yes,
  ScorecardRatingConstants.StrongYes,
];

/**
 * The caller's own scorecard submission for one interview kit (TIER0-CHUNK11-SPEC.md §0
 * Decisions 6/8). Routed at `tickets/:ticketId/interview-panels/:panelId/kit/submission` — a
 * necessary correction of the plan's own loose "kitId"-keyed route phrasing: this form's kit is
 * reached by panelId (InterviewKitController's real, panel-keyed route — see
 * kit-builder.ts's own doc comment for why), not by the InterviewKit's own id. Only once the kit
 * is loaded (via GET /interview-panels/{panelId}/kit) is its own `id` known, and THAT id — not
 * panelId — is what every ScorecardSubmissionController call underneath is keyed by
 * (`/interview-kits/{kitId}/submissions/...`, ScorecardSubmissionService here always calls with
 * `kit().id`).
 *
 * Load-or-fresh-draft: `GET mine` 404 means start from an empty draft, not an error state (same
 * pattern job-scorecard.ts uses for "no scorecard yet"). Once the loaded submission's
 * `status === 'Submitted'`, every input goes read-only — the API rejects any further `PUT mine`
 * once submitted, so the UI doesn't pretend otherwise.
 */
@Component({
  selector: 'app-scorecard-submission-form',
  standalone: true,
  imports: [PageHelpComponent, HintComponent, DatePipe, RouterLink, ButtonComponent, CardComponent, FormFieldComponent, SkeletonComponent],
  templateUrl: './scorecard-submission-form.html',
  styleUrl: './scorecard-submission-form.scss',
})
export class ScorecardSubmissionFormComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly ticketService = inject(TicketService);
  private readonly scorecardService = inject(ScorecardService);
  private readonly interviewKitService = inject(InterviewKitService);
  private readonly submissionService = inject(ScorecardSubmissionService);
  private readonly toastService = inject(ToastService);

  readonly ticketId = this.route.snapshot.paramMap.get('ticketId')!;
  readonly panelId = this.route.snapshot.paramMap.get('panelId')!;

  readonly ratingOptions = RATING_OPTIONS;

  readonly loading = signal(true);
  readonly loadError = signal(false);
  readonly kit = signal<InterviewKit | null>(null);
  readonly scorecard = signal<Scorecard | null>(null);
  readonly submission = signal<ScorecardSubmission | null>(null);
  readonly saving = signal(false);
  readonly submitting = signal(false);

  readonly readOnly = computed(
    () => this.submission()?.status === ScorecardSubmissionStatusConstants.Submitted,
  );

  // --- Form state ---
  private readonly ratingsByAttribute = signal<Record<string, ScorecardRatingConstants | ''>>({});
  private readonly answersByQuestion = signal<Record<string, string>>({});
  readonly overallRecommendation = signal<ScorecardRatingConstants | ''>('');
  readonly generalNotes = signal('');

  readonly canSubmit = computed(
    () => !this.readOnly() && !!this.overallRecommendation() && !this.saving() && !this.submitting(),
  );

  constructor() {
    this.load();
  }

  private load(): void {
    this.loading.set(true);
    this.loadError.set(false);

    this.ticketService.get(this.ticketId).subscribe({
      next: (ticket) => this.loadKitAndScorecard(ticket.jobId),
      error: () => {
        this.loading.set(false);
        this.loadError.set(true);
      },
    });
  }

  private loadKitAndScorecard(jobId: string): void {
    this.interviewKitService.get(this.panelId).subscribe({
      next: (kit) => {
        this.kit.set(kit);
        this.scorecardService.get(jobId).subscribe({
          next: (scorecard) => {
            this.scorecard.set(scorecard);
            this.loadSubmission(kit.id);
          },
          error: () => {
            this.loading.set(false);
            this.loadError.set(true);
          },
        });
      },
      error: () => {
        // No kit for this panel yet — there is nothing to submit a scorecard against.
        this.loading.set(false);
        this.loadError.set(true);
      },
    });
  }

  private loadSubmission(kitId: string): void {
    this.submissionService.getMine(kitId).subscribe({
      next: (submission) => {
        this.submission.set(submission);
        this.populateFormFromSubmission(submission);
        this.loading.set(false);
      },
      error: (err) => {
        this.loading.set(false);
        if (err.status === 404) {
          this.submission.set(null);
          this.resetForm();
        } else {
          this.loadError.set(true);
        }
      },
    });
  }

  private populateFormFromSubmission(submission: ScorecardSubmission): void {
    const ratings: Record<string, ScorecardRatingConstants | ''> = {};
    for (const r of submission.ratings) ratings[r.scorecardAttributeId] = r.rating;
    this.ratingsByAttribute.set(ratings);

    const answers: Record<string, string> = {};
    for (const a of submission.answers) answers[a.customQuestionId] = a.answerText;
    this.answersByQuestion.set(answers);

    this.overallRecommendation.set(submission.overallRecommendation ?? '');
    this.generalNotes.set(submission.generalNotes ?? '');
  }

  private resetForm(): void {
    this.ratingsByAttribute.set({});
    this.answersByQuestion.set({});
    this.overallRecommendation.set('');
    this.generalNotes.set('');
  }

  private allAttributes(): { attribute: ScorecardAttribute; categoryName: string }[] {
    const sc = this.scorecard();
    if (!sc) return [];
    return sc.categories.flatMap((c) =>
      c.attributes.map((attribute) => ({ attribute, categoryName: c.name })),
    );
  }

  focusAttributes(): { attribute: ScorecardAttribute; categoryName: string }[] {
    const focusIds = new Set(this.kit()?.focusAttributeIds ?? []);
    return this.allAttributes().filter((row) => focusIds.has(row.attribute.id));
  }

  otherAttributes(): { attribute: ScorecardAttribute; categoryName: string }[] {
    const focusIds = new Set(this.kit()?.focusAttributeIds ?? []);
    return this.allAttributes().filter((row) => !focusIds.has(row.attribute.id));
  }

  ratingFor(attributeId: string): ScorecardRatingConstants | '' {
    return this.ratingsByAttribute()[attributeId] ?? '';
  }

  onRatingChange(attributeId: string, event: Event): void {
    const value = (event.target as HTMLSelectElement).value as ScorecardRatingConstants | '';
    this.ratingsByAttribute.update((r) => ({ ...r, [attributeId]: value }));
  }

  answerFor(questionId: string): string {
    return this.answersByQuestion()[questionId] ?? '';
  }

  onAnswerInput(questionId: string, event: Event): void {
    const value = (event.target as HTMLTextAreaElement).value;
    this.answersByQuestion.update((a) => ({ ...a, [questionId]: value }));
  }

  onOverallRecommendationChange(event: Event): void {
    this.overallRecommendation.set((event.target as HTMLSelectElement).value as ScorecardRatingConstants | '');
  }

  onGeneralNotesInput(event: Event): void {
    this.generalNotes.set((event.target as HTMLTextAreaElement).value);
  }

  private buildPayload(): SaveScorecardSubmissionPayload {
    const ratings = Object.entries(this.ratingsByAttribute())
      .filter((entry): entry is [string, ScorecardRatingConstants] => entry[1] !== '')
      .map(([scorecardAttributeId, rating]) => ({ scorecardAttributeId, rating }));

    const answers = Object.entries(this.answersByQuestion())
      .filter(([, text]) => text.trim().length > 0)
      .map(([customQuestionId, answerText]) => ({ customQuestionId, answerText }));

    return {
      overallRecommendation: this.overallRecommendation() || undefined,
      generalNotes: this.generalNotes() || undefined,
      ratings,
      answers,
    };
  }

  saveDraft(): void {
    const kit = this.kit();
    if (!kit || this.readOnly() || this.saving() || this.submitting()) return;

    this.saving.set(true);
    this.submissionService.saveMine(kit.id, this.buildPayload()).subscribe({
      next: (saved) => {
        this.saving.set(false);
        this.submission.set(saved);
        this.populateFormFromSubmission(saved);
        this.toastService.success('Draft saved.');
      },
      error: (err) => {
        this.saving.set(false);
        this.toastService.error(
          extractServerErrorMessage(err, "Couldn't save draft. Please try again."),
        );
      },
    });
  }

  submit(): void {
    const kit = this.kit();
    if (!kit || !this.canSubmit()) return;

    // Persist the latest edits first — SubmitMine acts on the already-saved
    // OverallRecommendation, not on unsaved form state.
    this.submitting.set(true);
    this.submissionService.saveMine(kit.id, this.buildPayload()).subscribe({
      next: () => {
        this.submissionService.submitMine(kit.id).subscribe({
          next: (submitted) => {
            this.submitting.set(false);
            this.submission.set(submitted);
            this.populateFormFromSubmission(submitted);
            this.toastService.success('Scorecard submitted.');
          },
          error: (err) => {
            this.submitting.set(false);
            this.toastService.error(
              extractServerErrorMessage(err, "Couldn't submit scorecard. Please try again."),
            );
          },
        });
      },
      error: (err) => {
        this.submitting.set(false);
        this.toastService.error(
          extractServerErrorMessage(err, "Couldn't save draft before submitting. Please try again."),
        );
      },
    });
  }
}
