import { DatePipe } from '@angular/common';
import { Component, inject, signal, computed } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Observable, catchError, finalize, of } from 'rxjs';
import { ButtonComponent } from '../../../shared/components/button/button';
import { CardComponent } from '../../../shared/components/card/card';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton';
import { SkeletonTableComponent } from '../../../shared/components/skeleton/skeleton-table';
import { FormFieldComponent } from '../../../shared/components/form-field/form-field';
import { ToastService } from '../../../shared/notifications/toast.service';
import { ConfirmService } from '../../../shared/services/confirm.service';
import { extractServerErrorMessage } from '../../../shared/utils/http-error';
import { AuthService } from '../../../core/auth/auth.service';
import { Permission } from '../../../core/auth/auth.models';
import {
  Scorecard,
  ScorecardAttribute,
  ScorecardCategory,
} from '../../../shared/models/scorecard';
import { ScorecardService } from '../../../shared/services/scorecard.service';
import { JobKickoff } from '../../../shared/models/job-kickoff';
import { JobKickoffService } from '../../../shared/services/job-kickoff.service';
import { JobPostingSnapshot } from '../../../shared/models/job-posting-snapshot';
import { JobRoleActor } from '../../../shared/models/job-role-actor';
import { JobRoleActorService } from '../../../shared/services/job-role-actor.service';
import { JobRoleConstants } from '../../../api/models/job-role-constants';
import { JobService } from '../../../shared/services/job.service';
import { TicketLookupService } from '../../../shared/services/ticket-lookup.service';
import { HintComponent } from '../../../shared/components/hint/hint';
import { usePageTour } from '../../../shared/tours';
import { JOB_SCORECARD_TOUR } from './job-scorecard.tour';
import { PageHelpComponent } from '../../../shared/components/page-help/page-help';

/** Server-enforced limits (ScorecardService.MaxCategories /
 * ScorecardService.MaxAttributesPerCategory) — pre-empted client-side here since the count is
 * already visible from the array length the last fetch returned. There is no equivalent
 * client-side pre-empt for the "can't delete a category/attribute a real rating already
 * references" rule below: the models carry no such flag, so that case is only ever caught by
 * attempting the delete and surfacing the server's rejection (see Website/AGENTS.md's Chunk 11
 * (scorecards half) design notes). */
const MAX_CATEGORIES = 4;
const MAX_ATTRIBUTES_PER_CATEGORY = 6;

/**
 * Per-job scorecard catalog editor, reached from features/jobs/job-list. Reads `:id` from the
 * route. On load: GET /jobs/{id}/scorecard — a 404 means the job has no scorecard yet (there is
 * no separate "has scorecard" flag on Job), so a "Create scorecard" form (name only) is shown
 * instead of the catalog. Once a scorecard exists, its categories (each holding its own
 * attributes) render with the same inline create/edit-form shape as
 * features/admin/custom-fields/custom-fields.ts, nested one level for attributes within a
 * category.
 *
 * Chunk 19 adds a kickoff panel (objectives/qualifications + three-role sign-off) above the
 * scorecard catalog, per Website/AGENTS.md's Chunk 19 design notes — its own independent
 * loading/load-error/absent signal triple (`kickoffLoading`/`kickoffLoadError`/`noKickoff`) so a
 * kickoff fetch failure never blocks the scorecard section (or vice versa); the two sections are
 * otherwise unrelated `app-card`s.
 *
 * Chunk 21's JobPostingSnapshot follow-up adds a third, similarly independent "Posting history"
 * panel (GET /jobs/{id}/posting-history) — a read-only, append-only list of the job posting as
 * it appeared each time it was posted, with its own signal triple
 * (`postingHistory`/`postingHistoryLoading`/`postingHistoryLoadError`) and no create/edit/delete
 * affordance of its own.
 */
@Component({
  selector: 'app-job-scorecard',
  standalone: true,
  imports: [PageHelpComponent, 
    HintComponent,
    ReactiveFormsModule,
    RouterLink,
    DatePipe,
    ButtonComponent,
    CardComponent,
    FormFieldComponent,
    SkeletonComponent,
    SkeletonTableComponent,
  ],
  templateUrl: './job-scorecard.html',
  styleUrl: './job-scorecard.scss',
})
export class JobScorecardComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly scorecardService = inject(ScorecardService);
  private readonly fb = inject(FormBuilder);
  private readonly toastService = inject(ToastService);
  private readonly confirmService = inject(ConfirmService);
  private readonly jobKickoffService = inject(JobKickoffService);
  private readonly jobRoleActorService = inject(JobRoleActorService);
  private readonly lookup = inject(TicketLookupService);
  private readonly jobService = inject(JobService);
  /** Public (not `private`) — the template reads `auth.hasPermission(...)` directly, the same
   * established pattern core/layout/app-shell/app-shell.ts's own nav-gating already uses, rather
   * than wrapping it in a component method. */
  readonly auth = inject(AuthService);
  readonly Permission = Permission;
  readonly jobRoles = JobRoleConstants;

  readonly jobId = this.route.snapshot.paramMap.get('id')!;

  readonly scorecard = signal<Scorecard | null>(null);
  readonly loading = signal(true);
  /** True once GET /jobs/{id}/scorecard has come back 404 — no scorecard exists yet. */
  readonly noScorecard = signal(false);
  readonly loadError = signal(false);

  readonly maxCategories = MAX_CATEGORIES;
  readonly maxAttributesPerCategory = MAX_ATTRIBUTES_PER_CATEGORY;

  // --- Create-scorecard form (shown only while noScorecard()) ---
  readonly creatingScorecard = signal(false);
  readonly createForm = this.fb.nonNullable.group({
    name: ['', Validators.required],
  });

  // --- Category inline create/edit form (only one open at a time) ---
  readonly showCategoryForm = signal(false);
  readonly editingCategoryId = signal<string | null>(null);
  readonly categoryForm = this.fb.nonNullable.group({
    name: ['', Validators.required],
    displayOrder: [0],
  });

  // --- Attribute inline create/edit form (only one open at a time, scoped to one category) ---
  readonly activeAttributeCategoryId = signal<string | null>(null);
  readonly editingAttributeId = signal<string | null>(null);
  readonly attributeForm = this.fb.nonNullable.group({
    name: ['', Validators.required],
    displayOrder: [0],
  });

  // --- Kickoff (Chunk 19) — its own signal triple, independent of the scorecard's own above,
  // so a kickoff load failure/absence never blocks the scorecard section from rendering (and
  // vice versa). ---
  readonly kickoff = signal<JobKickoff | null>(null);
  readonly kickoffLoading = signal(true);
  /** True once GET /jobs/{id}/kickoff has come back 404 — no kickoff exists yet (there is no
   * separate "has kickoff" flag on Job, same shape `noScorecard` above already handles). */
  readonly noKickoff = signal(false);
  readonly kickoffLoadError = signal(false);

  /** This job's JobRoleActor rows (GET /jobs/{id}/actors), fetched best-effort the same way
   * ticket-detail.ts's own eligibleParticipants fetch is: a caller who can read the kickoff but
   * lacks the tenant-wide ManageJobs permission this endpoint requires degrades to an empty
   * list (every "Sign as X" button disabled) rather than an error blocking the rest of the
   * page. This is a client-side UX hint only — the real per-role authorization lives in the
   * sign-* service methods themselves, never checked only here. */
  readonly jobRoleActors = signal<JobRoleActor[]>([]);

  /** How many of the three sign-off slots are filled — purely informational (Decision 2: a
   * JobKickoff gates nothing else in this codebase), never used to enable/disable anything. */
  readonly signedOffCount = computed(() => {
    const k = this.kickoff();
    if (!k) return 0;
    return [k.hiringManagerApprovedAt, k.recruiterApprovedAt, k.coordinatorApprovedAt].filter(
      (approvedAt) => !!approvedAt,
    ).length;
  });

  // --- Posting history (JobPostingSnapshot, Chunk 21's own follow-up piece) -- its own signal
  // triple, independent of the kickoff/scorecard sections above, so a posting-history load
  // failure never blocks (or is blocked by) either of them; this section is a third, otherwise
  // unrelated `app-card`, matching the same shape Chunk 19's own kickoff panel established. ---
  readonly postingHistory = signal<JobPostingSnapshot[]>([]);
  readonly postingHistoryLoading = signal(true);
  readonly postingHistoryLoadError = signal(false);

  /** Sorted newest-first by capturedAt, defensively -- JobService.GetPostingHistory already
   * orders this way server-side (OrderByDescending(x => x.CapturedAt)), but this is cheap
   * insurance against relying on an unconfirmed ordering contract, the same precedent
   * features/admin/record-keeping/record-keeping.ts's own sortedPolicyHistory establishes. */
  readonly sortedPostingHistory = computed(() =>
    [...this.postingHistory()].sort(
      (a, b) => new Date(b.capturedAt).getTime() - new Date(a.capturedAt).getTime(),
    ),
  );

  // --- Create/edit-kickoff form (only one of the two shown at a time; both share the same
  // two-textarea shape) ---
  readonly creatingKickoff = signal(false);
  readonly editingKickoff = signal(false);
  readonly kickoffForm = this.fb.nonNullable.group({
    objectives: ['', Validators.required],
    qualifications: ['', Validators.required],
  });

  /** The role currently being signed for (disables that role's own "Sign as X" button while its
   * request is in flight), or null — same single-flight-per-action pattern
   * `movingToStageId`/`cancellingPanelId` use in ticket-detail.ts. */
  readonly signingRole = signal<JobRoleConstants | null>(null);

  /** True while this form's request is in flight; blocks double submit. */
  readonly savingScorecard = signal(false);
  /** True while this form's request is in flight; blocks double submit. */
  readonly savingCategory = signal(false);
  /** True while this form's request is in flight; blocks double submit. */
  readonly savingAttribute = signal(false);
  /** True while this form's request is in flight; blocks double submit. */
  readonly savingKickoff = signal(false);

  constructor() {
    usePageTour(JOB_SCORECARD_TOUR);
    this.load();
    this.loadKickoff();
    this.loadPostingHistory();

    this.jobRoleActorService
      .list(this.jobId)
      .pipe(catchError(() => of<JobRoleActor[]>([])))
      .subscribe((actors) => this.jobRoleActors.set(actors));

    // Resolves *ApprovedByUserId -> display name for the "Signed by {name} on {date}" rows.
    this.lookup.ensureLoaded().subscribe();
  }

  private load(): void {
    this.loading.set(true);
    this.noScorecard.set(false);
    this.loadError.set(false);

    this.scorecardService.get(this.jobId).subscribe({
      next: (scorecard) => {
        this.scorecard.set(scorecard);
        this.loading.set(false);
      },
      error: (err) => {
        this.loading.set(false);
        if (err.status === 404) {
          this.noScorecard.set(true);
        } else {
          this.loadError.set(true);
        }
      },
    });
  }

  private loadKickoff(): void {
    this.kickoffLoading.set(true);
    this.noKickoff.set(false);
    this.kickoffLoadError.set(false);

    this.jobKickoffService.get(this.jobId).subscribe({
      next: (kickoff) => {
        this.kickoff.set(kickoff);
        this.kickoffLoading.set(false);
      },
      error: (err) => {
        this.kickoffLoading.set(false);
        if (err.status === 404) {
          this.noKickoff.set(true);
        } else {
          this.kickoffLoadError.set(true);
        }
      },
    });
  }

  private loadPostingHistory(): void {
    this.postingHistoryLoading.set(true);
    this.postingHistoryLoadError.set(false);

    this.jobService.getPostingHistory(this.jobId).subscribe({
      next: (history) => {
        this.postingHistory.set(history);
        this.postingHistoryLoading.set(false);
      },
      error: () => {
        this.postingHistoryLoading.set(false);
        this.postingHistoryLoadError.set(true);
      },
    });
  }

  // --- Create scorecard ---

  startCreateScorecard(): void {
    this.createForm.reset({ name: '' });
    this.creatingScorecard.set(true);
  }

  cancelCreateScorecard(): void {
    this.creatingScorecard.set(false);
  }

  submitCreateScorecard(): void {
    if (this.createForm.invalid) {
      this.createForm.markAllAsTouched();
      return;
    }

    if (this.savingScorecard()) {
      return;
    }
    this.savingScorecard.set(true);

    const { name } = this.createForm.getRawValue();
    this.scorecardService.create(this.jobId, { name }).pipe(finalize(() => this.savingScorecard.set(false))).subscribe({
      next: (created) => {
        this.scorecard.set(created);
        this.noScorecard.set(false);
        this.creatingScorecard.set(false);
        this.toastService.success('Scorecard created.');
      },
      error: (err) =>
        this.toastService.error(
          extractServerErrorMessage(err, "Couldn't create scorecard. Please try again."),
        ),
    });
  }

  // --- Categories ---

  atCategoryLimit(): boolean {
    return (this.scorecard()?.categories.length ?? 0) >= this.maxCategories;
  }

  startCreateCategory(): void {
    this.editingCategoryId.set(null);
    this.categoryForm.reset({ name: '', displayOrder: this.scorecard()?.categories.length ?? 0 });
    this.showCategoryForm.set(true);
  }

  startEditCategory(category: ScorecardCategory): void {
    this.editingCategoryId.set(category.id);
    this.categoryForm.reset({ name: category.name, displayOrder: category.displayOrder });
    this.showCategoryForm.set(true);
  }

  cancelCategoryForm(): void {
    this.showCategoryForm.set(false);
    this.editingCategoryId.set(null);
  }

  submitCategory(): void {
    if (this.categoryForm.invalid) {
      this.categoryForm.markAllAsTouched();
      return;
    }

    if (this.savingCategory()) {
      return;
    }
    this.savingCategory.set(true);

    const value = this.categoryForm.getRawValue();
    const editingId = this.editingCategoryId();

    if (editingId) {
      this.scorecardService.updateCategory(this.jobId, editingId, value).pipe(finalize(() => this.savingCategory.set(false))).subscribe({
        next: (updated) => {
          this.scorecard.update((sc) =>
            sc
              ? {
                  ...sc,
                  categories: sc.categories.map((c) =>
                    c.id === updated.id ? { ...updated, attributes: c.attributes } : c,
                  ),
                }
              : sc,
          );
          this.toastService.success('Category updated.');
          this.cancelCategoryForm();
        },
        error: (err) =>
          this.toastService.error(
            extractServerErrorMessage(err, "Couldn't update category. Please try again."),
          ),
      });
      return;
    }

    this.scorecardService.addCategory(this.jobId, value).pipe(finalize(() => this.savingCategory.set(false))).subscribe({
      next: (created) => {
        this.scorecard.update((sc) =>
          sc ? { ...sc, categories: [...sc.categories, created] } : sc,
        );
        this.toastService.success('Category added.');
        this.cancelCategoryForm();
      },
      error: (err) =>
        this.toastService.error(
          extractServerErrorMessage(err, "Couldn't add category. Please try again."),
        ),
    });
  }

  async deleteCategory(category: ScorecardCategory): Promise<void> {
    if (!(await this.confirmService.confirmDelete(`category "${category.name}"`, 'Its attributes will be deleted too.'))) {
      return;
    }
    this.scorecardService.deleteCategory(this.jobId, category.id).subscribe({
      next: () => {
        this.scorecard.update((sc) =>
          sc ? { ...sc, categories: sc.categories.filter((c) => c.id !== category.id) } : sc,
        );
        this.toastService.success(`Deleted "${category.name}".`);
      },
      error: (err) =>
        this.toastService.error(
          extractServerErrorMessage(
            err,
            `Couldn't delete "${category.name}". It may already have interviewer ratings against it.`,
          ),
        ),
    });
  }

  // --- Attributes ---

  atAttributeLimit(category: ScorecardCategory): boolean {
    return category.attributes.length >= this.maxAttributesPerCategory;
  }

  startCreateAttribute(category: ScorecardCategory): void {
    this.activeAttributeCategoryId.set(category.id);
    this.editingAttributeId.set(null);
    this.attributeForm.reset({ name: '', displayOrder: category.attributes.length });
  }

  startEditAttribute(category: ScorecardCategory, attribute: ScorecardAttribute): void {
    this.activeAttributeCategoryId.set(category.id);
    this.editingAttributeId.set(attribute.id);
    this.attributeForm.reset({ name: attribute.name, displayOrder: attribute.displayOrder });
  }

  cancelAttributeForm(): void {
    this.activeAttributeCategoryId.set(null);
    this.editingAttributeId.set(null);
  }

  submitAttribute(category: ScorecardCategory): void {
    if (this.attributeForm.invalid) {
      this.attributeForm.markAllAsTouched();
      return;
    }

    if (this.savingAttribute()) {
      return;
    }
    this.savingAttribute.set(true);

    const value = this.attributeForm.getRawValue();
    const editingId = this.editingAttributeId();

    if (editingId) {
      this.scorecardService.updateAttribute(this.jobId, editingId, value).pipe(finalize(() => this.savingAttribute.set(false))).subscribe({
        next: (updated) => {
          this.replaceAttribute(category.id, updated);
          this.toastService.success('Attribute updated.');
          this.cancelAttributeForm();
        },
        error: (err) =>
          this.toastService.error(
            extractServerErrorMessage(err, "Couldn't update attribute. Please try again."),
          ),
      });
      return;
    }

    this.scorecardService.addAttribute(this.jobId, category.id, value).pipe(finalize(() => this.savingAttribute.set(false))).subscribe({
      next: (created) => {
        this.addAttribute(category.id, created);
        this.toastService.success('Attribute added.');
        this.cancelAttributeForm();
      },
      error: (err) =>
        this.toastService.error(
          extractServerErrorMessage(err, "Couldn't add attribute. Please try again."),
        ),
    });
  }

  async deleteAttribute(category: ScorecardCategory, attribute: ScorecardAttribute): Promise<void> {
    if (!(await this.confirmService.confirmDelete(`attribute "${attribute.name}"`))) {
      return;
    }
    this.scorecardService.deleteAttribute(this.jobId, attribute.id).subscribe({
      next: () => {
        this.removeAttribute(category.id, attribute.id);
        this.toastService.success(`Deleted "${attribute.name}".`);
      },
      error: (err) =>
        this.toastService.error(
          extractServerErrorMessage(
            err,
            `Couldn't delete "${attribute.name}". It may already have interviewer ratings against it.`,
          ),
        ),
    });
  }

  private replaceAttribute(categoryId: string, updated: ScorecardAttribute): void {
    this.scorecard.update((sc) =>
      sc
        ? {
            ...sc,
            categories: sc.categories.map((c) =>
              c.id === categoryId
                ? { ...c, attributes: c.attributes.map((a) => (a.id === updated.id ? updated : a)) }
                : c,
            ),
          }
        : sc,
    );
  }

  private addAttribute(categoryId: string, created: ScorecardAttribute): void {
    this.scorecard.update((sc) =>
      sc
        ? {
            ...sc,
            categories: sc.categories.map((c) =>
              c.id === categoryId ? { ...c, attributes: [...c.attributes, created] } : c,
            ),
          }
        : sc,
    );
  }

  private removeAttribute(categoryId: string, attributeId: string): void {
    this.scorecard.update((sc) =>
      sc
        ? {
            ...sc,
            categories: sc.categories.map((c) =>
              c.id === categoryId
                ? { ...c, attributes: c.attributes.filter((a) => a.id !== attributeId) }
                : c,
            ),
          }
        : sc,
    );
  }

  // --- Kickoff: create/edit ---

  startCreateKickoff(): void {
    this.kickoffForm.reset({ objectives: '', qualifications: '' });
    this.creatingKickoff.set(true);
  }

  cancelCreateKickoff(): void {
    this.creatingKickoff.set(false);
  }

  submitCreateKickoff(): void {
    if (this.kickoffForm.invalid) {
      this.kickoffForm.markAllAsTouched();
      return;
    }

    if (this.savingKickoff()) {
      return;
    }
    this.savingKickoff.set(true);

    const value = this.kickoffForm.getRawValue();
    this.jobKickoffService.create(this.jobId, value).pipe(finalize(() => this.savingKickoff.set(false))).subscribe({
      next: (created) => {
        this.kickoff.set(created);
        this.noKickoff.set(false);
        this.creatingKickoff.set(false);
        this.toastService.success('Kickoff created.');
      },
      error: (err) =>
        this.toastService.error(
          extractServerErrorMessage(err, "Couldn't create kickoff. Please try again."),
        ),
    });
  }

  startEditKickoff(): void {
    const k = this.kickoff();
    if (!k) return;
    this.kickoffForm.reset({ objectives: k.objectives, qualifications: k.qualifications });
    this.editingKickoff.set(true);
  }

  cancelEditKickoff(): void {
    this.editingKickoff.set(false);
  }

  submitEditKickoff(): void {
    if (this.kickoffForm.invalid) {
      this.kickoffForm.markAllAsTouched();
      return;
    }

    if (this.savingKickoff()) {
      return;
    }
    this.savingKickoff.set(true);

    const value = this.kickoffForm.getRawValue();
    this.jobKickoffService.update(this.jobId, value).pipe(finalize(() => this.savingKickoff.set(false))).subscribe({
      next: (updated) => {
        this.kickoff.set(updated);
        this.editingKickoff.set(false);
        this.toastService.success('Kickoff updated.');
      },
      error: (err) =>
        this.toastService.error(
          extractServerErrorMessage(err, "Couldn't update kickoff. Please try again."),
        ),
    });
  }

  // --- Kickoff: sign-off ---

  /** Display name for an *ApprovedByUserId — falls back to the raw id when the lookup hasn't
   * resolved it, same fallback `ticket-detail.ts`'s own `participantName()`/
   * `eligibleParticipants` use for `TicketLookupService.userName()`. */
  signerName(userId: string | null | undefined): string {
    if (!userId) return '';
    return this.lookup.userName(userId) ?? userId;
  }

  /** Whether the current caller holds the given JobRoleActor role on this job — the client-side
   * enable/disable hint for that role's "Sign as X" button. The real authorization is always the
   * sign-* endpoint's own server-side JobRoleActor membership check (see
   * shared/services/job-kickoff.service.ts's own doc comment); this never substitutes for it. */
  canSign(role: JobRoleConstants): boolean {
    const userId = this.auth.currentUser()?.userId;
    if (!userId) return false;
    return this.jobRoleActors().some((a) => a.jobRole === role && a.userId === userId);
  }

  /** Tooltip for a disabled "Sign as X" button — a short reason, not the multi-reason `<ul>`
   * treatment ticket-detail.html's "Move to stage" section uses, since this is a much
   * smaller/lower-stakes case (one fixed reason, not a list of server-computed ones). */
  signTooltip(role: JobRoleConstants): string {
    return this.canSign(role) ? '' : "You don't hold this role on this job";
  }

  signAsHiringManager(): void {
    this.performSign(
      JobRoleConstants.HiringManager,
      this.jobKickoffService.signAsHiringManager(this.jobId),
      'Hiring Manager',
    );
  }

  signAsRecruiter(): void {
    this.performSign(
      JobRoleConstants.Recruiter,
      this.jobKickoffService.signAsRecruiter(this.jobId),
      'Recruiter',
    );
  }

  signAsCoordinator(): void {
    this.performSign(
      JobRoleConstants.Coordinator,
      this.jobKickoffService.signAsCoordinator(this.jobId),
      'Coordinator',
    );
  }

  private performSign(role: JobRoleConstants, request: Observable<JobKickoff>, label: string): void {
    if (this.signingRole() !== null) return;

    this.signingRole.set(role);
    request.subscribe({
      next: (updated) => {
        this.signingRole.set(null);
        this.kickoff.set(updated);
        this.toastService.success(`Signed as ${label}.`);
      },
      error: (err) => {
        this.signingRole.set(null);
        this.toastService.error(
          extractServerErrorMessage(err, `Couldn't sign as ${label}. Please try again.`),
        );
      },
    });
  }

  // --- Posting history: display helpers ---

  /** "80,000\u2013100,000 USD / Annual" -- or "\u2014" when this snapshot carries no compensation
   * data at all. compensationMin/Max/Currency/Period were added to JobPostingSnapshotModel by a
   * later chunk than JobPostingSnapshot itself -- older snapshots, and jobs with no compensation
   * range configured at capture time, may have none of the four fields set. */
  formatCompensation(snapshot: JobPostingSnapshot): string {
    const { compensationMin, compensationMax, compensationCurrency, compensationPeriod } =
      snapshot;
    if (compensationMin == null && compensationMax == null) {
      return '\u2014';
    }

    let range: string;
    if (compensationMin != null && compensationMax != null) {
      range = `${compensationMin.toLocaleString()}\u2013${compensationMax.toLocaleString()}`;
    } else {
      range = (compensationMin ?? compensationMax)!.toLocaleString();
    }

    const currency = compensationCurrency ? ` ${compensationCurrency}` : '';
    const period = compensationPeriod ? ` / ${compensationPeriod}` : '';
    return `${range}${currency}${period}`;
  }
}
