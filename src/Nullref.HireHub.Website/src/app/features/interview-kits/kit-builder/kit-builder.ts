import { Component, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { ButtonComponent } from '../../../shared/components/button/button';
import { CardComponent } from '../../../shared/components/card/card';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton';
import { FormFieldComponent } from '../../../shared/components/form-field/form-field';
import { ToastService } from '../../../shared/notifications/toast.service';
import { ConfirmService } from '../../../shared/services/confirm.service';
import { extractServerErrorMessage } from '../../../shared/utils/http-error';
import { Scorecard, ScorecardAttribute } from '../../../shared/models/scorecard';
import { ScorecardService } from '../../../shared/services/scorecard.service';
import {
  InterviewKit,
  SaveInterviewKitPayload,
  ScorecardAttributeCoverage,
} from '../../../shared/models/interview-kit';
import { InterviewKitService } from '../../../shared/services/interview-kit.service';
import { TicketService } from '../../board/ticket.service';
import { HintComponent } from '../../../shared/components/hint/hint';
import { usePageTour } from '../../../shared/tours';
import { KIT_BUILDER_TOUR } from './kit-builder.tour';
import { PageHelpComponent } from '../../../shared/components/page-help/page-help';

/** Server-enforced limit (SaveInterviewKitModel.MaxFocusAttributes) — pre-empted client-side
 * here the same way job-scorecard.ts pre-empts its own category/attribute caps. */
const MAX_FOCUS_ATTRIBUTES = 6;

/** In-flight edit state for one custom question row. scorecardAttributeId is '' for "no tag",
 * converted to undefined on save (matches SaveCustomQuestion's optional field). */
interface CustomQuestionDraft {
  text: string;
  scorecardAttributeId: string;
}

/**
 * Interview-kit builder for a single InterviewPanel — pick up to MAX_FOCUS_ATTRIBUTES focus
 * attributes from the job's scorecard catalog, plus free-text custom questions each optionally
 * tagged to one scorecard attribute (TIER0-CHUNK11-SPEC.md §0 Decision 5).
 *
 * Routed at `tickets/:ticketId/interview-panels/:panelId/kit` — a deviation from the design
 * note's own loose "reached from a panel" phrasing: InterviewKitController is keyed purely by
 * panelId (no ticketId in its route at all — it resolves panelId -> ticketId internally via
 * IInterviewKitService.GetTicketIdForPanel, a server-internal query with no client-reachable
 * equivalent), so this component needs ticketId from the route to fetch the ticket
 * (TicketService.get) and resolve its jobId (for the job's scorecard) and to call the
 * ticket-scoped coverage-count endpoint. Carrying both ids in the URL avoids any
 * navigation-state fragility versus a query param or router state.
 *
 * On load: GET /tickets/{ticketId} -> jobId, then GET /jobs/{jobId}/scorecard (a 404 here means
 * the job has no scorecard yet — same "doesn't exist yet" 404 treatment job-scorecard.ts uses,
 * shown as a dead-end message with a link to create one), then GET
 * /interview-panels/{panelId}/kit (a 404 here means no kit yet — this becomes a "Create kit"
 * form instead of an "Update kit" form, same create-vs-edit pattern), then the coverage-count
 * read (excludeInterviewKitId omitted for a new kit, passed for an existing one so it doesn't
 * count itself).
 */
@Component({
  selector: 'app-kit-builder',
  standalone: true,
  imports: [PageHelpComponent, HintComponent, RouterLink, ButtonComponent, CardComponent, FormFieldComponent, SkeletonComponent],
  templateUrl: './kit-builder.html',
  styleUrl: './kit-builder.scss',
})
export class KitBuilderComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly ticketService = inject(TicketService);
  private readonly scorecardService = inject(ScorecardService);
  private readonly interviewKitService = inject(InterviewKitService);
  private readonly toastService = inject(ToastService);
  private readonly confirmService = inject(ConfirmService);

  readonly ticketId = this.route.snapshot.paramMap.get('ticketId')!;
  readonly panelId = this.route.snapshot.paramMap.get('panelId')!;

  readonly maxFocusAttributes = MAX_FOCUS_ATTRIBUTES;

  readonly loading = signal(true);
  readonly loadError = signal(false);
  /** True once GET /jobs/{jobId}/scorecard has come back 404 — the job has no scorecard yet, so
   * there is nothing to build a kit against. */
  readonly noScorecard = signal(false);
  readonly jobId = signal<string | null>(null);
  readonly scorecard = signal<Scorecard | null>(null);
  /** True once GET /interview-panels/{panelId}/kit has come back 404 — no kit exists yet. */
  readonly noKit = signal(false);
  readonly kit = signal<InterviewKit | null>(null);
  readonly coverage = signal<ScorecardAttributeCoverage[]>([]);
  readonly saving = signal(false);

  // --- Form state ---
  readonly name = signal('');
  readonly focusAttributeIds = signal<string[]>([]);
  readonly customQuestions = signal<CustomQuestionDraft[]>([]);

  constructor() {
    usePageTour(KIT_BUILDER_TOUR);
    this.load();
  }

  private load(): void {
    this.loading.set(true);
    this.loadError.set(false);
    this.noScorecard.set(false);
    this.noKit.set(false);

    this.ticketService.get(this.ticketId).subscribe({
      next: (ticket) => {
        this.jobId.set(ticket.jobId);
        this.loadScorecard(ticket.jobId);
      },
      error: () => {
        this.loading.set(false);
        this.loadError.set(true);
      },
    });
  }

  private loadScorecard(jobId: string): void {
    this.scorecardService.get(jobId).subscribe({
      next: (scorecard) => {
        this.scorecard.set(scorecard);
        this.loadKit();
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

  private loadKit(): void {
    this.interviewKitService.get(this.panelId).subscribe({
      next: (kit) => {
        this.kit.set(kit);
        this.noKit.set(false);
        this.populateFormFromKit(kit);
        this.loadCoverage(kit.id);
      },
      error: (err) => {
        if (err.status === 404) {
          this.kit.set(null);
          this.noKit.set(true);
          this.resetForm();
          this.loadCoverage(undefined);
        } else {
          this.loading.set(false);
          this.loadError.set(true);
        }
      },
    });
  }

  private loadCoverage(excludeInterviewKitId: string | undefined): void {
    this.interviewKitService.getCoverage(this.ticketId, excludeInterviewKitId).subscribe({
      next: (coverage) => {
        this.coverage.set(coverage);
        this.loading.set(false);
      },
      error: () => {
        // Informational only — never blocks the rest of the builder.
        this.coverage.set([]);
        this.loading.set(false);
      },
    });
  }

  private populateFormFromKit(kit: InterviewKit): void {
    this.name.set(kit.name ?? '');
    this.focusAttributeIds.set([...kit.focusAttributeIds]);
    this.customQuestions.set(
      kit.customQuestions.map((q) => ({
        text: q.text,
        scorecardAttributeId: q.scorecardAttributeId ?? '',
      })),
    );
  }

  private resetForm(): void {
    this.name.set('');
    this.focusAttributeIds.set([]);
    this.customQuestions.set([]);
  }

  /** Every attribute in the job's scorecard, flattened with its owning category's name — the
   * source list both the focus-attribute picker and each custom question's attribute-tag
   * dropdown draw from. */
  allAttributes(): { attribute: ScorecardAttribute; categoryName: string }[] {
    const sc = this.scorecard();
    if (!sc) return [];
    return sc.categories.flatMap((c) =>
      c.attributes.map((attribute) => ({ attribute, categoryName: c.name })),
    );
  }

  coverageCountFor(attributeId: string): number {
    return this.coverage().find((c) => c.scorecardAttributeId === attributeId)?.coverageCount ?? 0;
  }

  isFocusAttribute(attributeId: string): boolean {
    return this.focusAttributeIds().includes(attributeId);
  }

  atFocusAttributeLimit(): boolean {
    return this.focusAttributeIds().length >= this.maxFocusAttributes;
  }

  toggleFocusAttribute(attributeId: string): void {
    const current = this.focusAttributeIds();
    if (current.includes(attributeId)) {
      this.focusAttributeIds.set(current.filter((id) => id !== attributeId));
      return;
    }
    if (current.length >= this.maxFocusAttributes) {
      this.toastService.error(`You can pick at most ${this.maxFocusAttributes} focus attributes.`);
      return;
    }
    this.focusAttributeIds.set([...current, attributeId]);
  }

  onNameInput(event: Event): void {
    this.name.set((event.target as HTMLInputElement).value);
  }

  addCustomQuestion(): void {
    this.customQuestions.update((qs) => [...qs, { text: '', scorecardAttributeId: '' }]);
  }

  async removeCustomQuestion(index: number): Promise<void> {
    if (!(await this.confirmService.confirmDelete('this custom question'))) {
      return;
    }
    this.customQuestions.update((qs) => qs.filter((_, i) => i !== index));
  }

  updateCustomQuestionText(index: number, event: Event): void {
    const value = (event.target as HTMLTextAreaElement).value;
    this.customQuestions.update((qs) => qs.map((q, i) => (i === index ? { ...q, text: value } : q)));
  }

  updateCustomQuestionAttribute(index: number, event: Event): void {
    const value = (event.target as HTMLSelectElement).value;
    this.customQuestions.update((qs) =>
      qs.map((q, i) => (i === index ? { ...q, scorecardAttributeId: value } : q)),
    );
  }

  submit(): void {
    const payload: SaveInterviewKitPayload = {
      name: this.name() || undefined,
      focusAttributeIds: this.focusAttributeIds(),
      customQuestions: this.customQuestions()
        .filter((q) => q.text.trim().length > 0)
        .map((q) => ({
          text: q.text,
          scorecardAttributeId: q.scorecardAttributeId || undefined,
        })),
    };

    const existing = this.kit();
    if (this.saving()) {
      return;
    }
    this.saving.set(true);
    const request = existing
      ? this.interviewKitService.update(this.panelId, payload)
      : this.interviewKitService.create(this.panelId, payload);

    request.subscribe({
      next: (saved) => {
        this.saving.set(false);
        this.kit.set(saved);
        this.noKit.set(false);
        this.populateFormFromKit(saved);
        this.loadCoverage(saved.id);
        this.toastService.success(existing ? 'Interview kit updated.' : 'Interview kit created.');
      },
      error: (err) => {
        this.saving.set(false);
        this.toastService.error(
          extractServerErrorMessage(err, "Couldn't save interview kit. Please try again."),
        );
      },
    });
  }
}
