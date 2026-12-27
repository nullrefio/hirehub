import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { EndingSoonAssignmentModel } from '../../../api/models/ending-soon-assignment-model';
import { EndingSoonModel } from '../../../api/models/ending-soon-model';
import { RedeployMatchModel } from '../../../api/models/redeploy-match-model';
import { RedeployOutcomeConstants } from '../../../api/models/redeploy-outcome-constants';
import { Permission } from '../../../core/auth/auth.models';
import { AuthService } from '../../../core/auth/auth.service';
import { ButtonComponent } from '../../../shared/components/button/button';
import { CardComponent } from '../../../shared/components/card/card';
import { HintComponent } from '../../../shared/components/hint/hint';
import { ScopeBannerComponent } from '../../../shared/components/scope-banner/scope-banner';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton';
import { ToastService } from '../../../shared/notifications/toast.service';
import { NO_CLIENT_SCOPE, describeClientScope, isClientScopeActive, readClientScope } from '../../../shared/utils/client-scope';
import { extractServerErrorMessage } from '../../../shared/utils/http-error';
import { AssignmentService } from '../assignment.service';
import { ExtendAssignmentDialogComponent, ExtendTarget } from '../extend-assignment-dialog';
import {
  LOOK_AHEADS,
  NOTE_MAX_LENGTH,
  OUTCOME_CHOICES,
  addLabel,
  daysLeftText,
  describeQueue,
  lastOutcomeText,
  noteError,
  outcomeLabel,
  reasonLine,
  urgencyLabel,
  urgencyOf,
  visibleItems,
} from './ending-soon-view';

/**
 * Chunk 54c "Ending soon" (next to Assignment timeline in the sidebar): the redeployment queue. One card per Active assignment ending in the next 28 days (soonest first) with the
 * days left, the top three open jobs that fit the clinician and WHY (rule-based, in words), a one-click "Add to pipeline" and an outcome menu (Not interested / Extending / Placed
 * elsewhere, with a note). "Extending" logs the outcome and then opens the existing extend dialog, which is where the new end date is chosen and saved; nothing extends by itself.
 *
 * Reading needs ViewCandidates (the route); the buttons need EditCandidates and the server checks both. The page never shows a rate or anything about the person beyond their work.
 */
@Component({
  selector: 'app-ending-soon',
  standalone: true,
  imports: [FormsModule, RouterLink, ButtonComponent, CardComponent, HintComponent, SkeletonComponent, ScopeBannerComponent, ExtendAssignmentDialogComponent],
  templateUrl: './ending-soon.html',
  styleUrl: './ending-soon.scss',
})
export class EndingSoonComponent {
  private readonly api = inject(AssignmentService);
  private readonly auth = inject(AuthService);
  private readonly toast = inject(ToastService);
  private readonly route = inject(ActivatedRoute, { optional: true });
  private readonly router = inject(Router, { optional: true });

  /** Chunk 57b: a link from the client page narrows the queue to one client's facilities (`?clientId=`); the banner says so and drops it. */
  readonly scope = signal(readClientScope((name) => this.route?.snapshot?.queryParamMap?.get(name) ?? null));
  readonly scopeActive = computed(() => isClientScopeActive(this.scope()));
  readonly scopeLabel = computed(() => describeClientScope(this.scope()));

  readonly lookAheads = LOOK_AHEADS;
  readonly choices = OUTCOME_CHOICES;
  readonly noteMax = NOTE_MAX_LENGTH;

  readonly days = signal(28);
  readonly hideHandled = signal(false);
  readonly model = signal<EndingSoonModel | null>(null);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);

  /** "assignmentId:jobId" of the add-to-pipeline calls in flight. */
  readonly adding = signal<ReadonlySet<string>>(new Set());

  /** The assignment whose outcome form is open, and what has been typed in it. */
  readonly outcomeFor = signal<string | null>(null);
  readonly outcomeChoice = signal<RedeployOutcomeConstants | null>(null);
  readonly outcomeNote = signal('');
  readonly outcomeSaving = signal(false);
  readonly outcomeError = signal<string | null>(null);

  readonly extendTarget = signal<ExtendTarget | null>(null);

  readonly canEdit = computed(() => this.auth.hasPermission(Permission.EditCandidates));
  readonly items = computed(() => {
    const m = this.model();
    return m ? visibleItems(m.items, this.hideHandled()) : [];
  });
  readonly handledCount = computed(() => (this.model()?.items ?? []).length - visibleItems(this.model()?.items ?? [], true).length);
  readonly summary = computed(() => {
    const m = this.model();
    return m ? describeQueue(m, this.items()) : '';
  });
  readonly noteProblem = computed(() => noteError(this.outcomeNote()));

  constructor() {
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.api.endingSoon(this.days(), this.scope().clientId).subscribe({
      next: (model) => {
        this.model.set(model);
        this.loading.set(false);
      },
      error: (err) => {
        this.model.set(null);
        this.error.set(extractServerErrorMessage(err, 'The ending-soon list could not be loaded. Try again.'));
        this.loading.set(false);
      },
    });
  }

  clearScope(): void {
    this.scope.set(NO_CLIENT_SCOPE);
    void this.router?.navigate([], { relativeTo: this.route, queryParams: {}, replaceUrl: true });
    this.load();
  }

  onDaysChange(value: number): void {
    this.days.set(Number(value));
    this.load();
  }

  // ---- words (pure helpers, re-exposed for the template)

  readonly daysLeftText = daysLeftText;
  readonly urgencyLabel = urgencyLabel;
  readonly urgencyOf = urgencyOf;
  readonly reasonLine = reasonLine;
  readonly addLabel = addLabel;
  readonly lastOutcomeText = lastOutcomeText;

  // ---- add to pipeline

  isAdding(item: EndingSoonAssignmentModel, match: RedeployMatchModel): boolean {
    return this.adding().has(`${item.assignmentId}:${match.jobId}`);
  }

  addToPipeline(item: EndingSoonAssignmentModel, match: RedeployMatchModel): void {
    const key = `${item.assignmentId}:${match.jobId}`;
    if (this.adding().has(key) || match.inPipeline) return;
    this.adding.update((s) => new Set(s).add(key));
    this.api.redeploy(item.assignmentId, match.jobId).subscribe({
      next: (result) => {
        this.release(key);
        this.patchMatch(item.assignmentId, match.jobId, { inPipeline: true, ticketId: result.ticketId });
        this.toast.success(result.created ? `${item.candidateName} was added to the pipeline for ${result.jobTitle}.` : `${item.candidateName} is already in the pipeline for ${result.jobTitle}.`);
      },
      error: (err) => {
        this.release(key);
        this.toast.error(extractServerErrorMessage(err, 'Could not add the candidate to the pipeline. Try again.'));
      },
    });
  }

  private release(key: string): void {
    this.adding.update((s) => {
      const next = new Set(s);
      next.delete(key);
      return next;
    });
  }

  private patchMatch(assignmentId: string, jobId: string, change: Partial<RedeployMatchModel>): void {
    this.model.update((m) =>
      m ? { ...m, items: m.items.map((i) => (i.assignmentId === assignmentId ? { ...i, matches: i.matches.map((x) => (x.jobId === jobId ? { ...x, ...change } : x)) } : i)) } : m,
    );
  }

  // ---- the outcome menu

  isOutcomeOpen(item: EndingSoonAssignmentModel): boolean {
    return this.outcomeFor() === item.assignmentId;
  }

  toggleOutcome(item: EndingSoonAssignmentModel): void {
    if (this.isOutcomeOpen(item)) {
      this.closeOutcome();
      return;
    }
    this.outcomeFor.set(item.assignmentId);
    this.outcomeChoice.set(null);
    this.outcomeNote.set('');
    this.outcomeError.set(null);
  }

  closeOutcome(): void {
    this.outcomeFor.set(null);
    this.outcomeError.set(null);
  }

  saveOutcome(item: EndingSoonAssignmentModel): void {
    const outcome = this.outcomeChoice();
    if (!outcome) {
      this.outcomeError.set('Pick what came of it first.');
      return;
    }
    if (this.noteProblem() || this.outcomeSaving()) return;
    this.outcomeSaving.set(true);
    this.outcomeError.set(null);
    const note = this.outcomeNote().trim();
    this.api.recordOutcome(item.assignmentId, { outcome, note: note || null }).subscribe({
      next: (saved) => {
        this.outcomeSaving.set(false);
        this.outcomeFor.set(null);
        this.model.update((m) => (m ? { ...m, items: m.items.map((i) => (i.assignmentId === item.assignmentId ? { ...i, lastOutcome: saved } : i)) } : m));
        this.toast.success(`Logged: ${outcomeLabel(outcome)}.`);
        // "Extending" only logs; the person picks the new end date in the existing dialog and confirms it there.
        if (outcome === RedeployOutcomeConstants.Extending && this.canEdit()) {
          this.extendTarget.set({ ticketId: item.ticketId, candidateName: item.candidateName, jobTitle: item.jobTitle, endDate: item.endDate });
        }
      },
      error: (err) => {
        this.outcomeSaving.set(false);
        this.outcomeError.set(extractServerErrorMessage(err, 'The outcome could not be saved. Try again.'));
      },
    });
  }

  closeExtend(): void {
    this.extendTarget.set(null);
  }

  onExtended(): void {
    this.extendTarget.set(null);
    this.load();
  }
}
