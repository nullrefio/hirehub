import { DatePipe } from '@angular/common';
import { Component, Input, OnChanges, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AssignmentModel } from '../../api/models/assignment-model';
import { CandidateEvaluationSummaryModel } from '../../api/models/candidate-evaluation-summary-model';
import { CandidateService } from '../../api/services/candidate.service';
import { Permission } from '../../core/auth/auth.models';
import { AuthService } from '../../core/auth/auth.service';
import { IconComponent } from '../../shared/components/icon/icon';
import { SkeletonListComponent } from '../../shared/components/skeleton/skeleton-list';
import { AssignmentService } from './assignment.service';
import { durationLabel, money, ratePeriodLabel, statusView } from './assignment-view';
import { dnrChipLabel, ratingSummaryLine } from './assignment-evaluation/assignment-evaluation-view';

/**
 * The "Assignments" tab of the candidate profile (Chunk 54a): every placement the candidate has had, newest first, on jobs the viewer may see. Read-only here: extending, ending and
 * editing happen from the ticket's drawer, where the whole application is in view. Rates and margin show only when the server sent them (the viewer holds ViewRates).
 */
@Component({
  selector: 'app-candidate-assignments',
  standalone: true,
  imports: [DatePipe, RouterLink, IconComponent, SkeletonListComponent],
  template: `
    <div class="candidate-assignments" data-testid="candidate-assignments">
      @if (ratingLine(); as line) {
        <p class="candidate-assignments__rating" data-testid="candidate-rating-summary">{{ line }}</p>
      }
      @if (dnrChips().length > 0) {
        <ul class="candidate-assignments__dnr" aria-label="Do Not Return" data-testid="candidate-dnr-chips">
          @for (chip of dnrChips(); track chip.id) {
            <li class="candidate-assignments__dnr-chip" [attr.title]="chip.title" data-testid="candidate-dnr-chip">
              <app-icon name="alert-triangle" [size]="14" />
              {{ chip.label }}
            </li>
          }
        </ul>
      }
      @if (loading()) {
        <app-skeleton-list [rows]="2" [lines]="2" [cards]="false" label="Loading assignments" />
      } @else if (failed()) {
        <p class="candidate-assignments__empty" role="alert">
          Couldn't load the assignments.
          <button type="button" class="candidate-assignments__link" (click)="load()">Try again</button>
        </p>
      } @else if (items().length === 0) {
        <p class="candidate-assignments__empty" data-testid="candidate-assignments-empty">No assignments yet. One is recorded when an application reaches a Hired stage.</p>
      } @else {
        <ul class="candidate-assignments__list">
          @for (a of items(); track a.id) {
            <li class="candidate-assignments__item" data-testid="candidate-assignment">
              <div class="candidate-assignments__head">
                <a class="candidate-assignments__job" [routerLink]="['/tickets', a.ticketId]">{{ a.jobTitle }}</a>
                <span class="candidate-assignments__chip" [attr.data-status]="a.status" [attr.title]="statusView(a.status).hint">
                  <app-icon [name]="statusView(a.status).icon" [size]="14" />
                  {{ statusView(a.status).label }}
                </span>
              </div>
              <p class="candidate-assignments__dates">
                {{ a.startDate | date: 'mediumDate' }} to {{ a.endDate | date: 'mediumDate' }}
                <span class="candidate-assignments__muted">({{ durationLabel(a.durationDays) }}@if (a.extensionCount > 0) {, extended {{ a.extensionCount === 1 ? 'once' : a.extensionCount + ' times' }}})</span>
              </p>
              @if (a.facility || a.shift) {
                <p class="candidate-assignments__muted">{{ [a.facility, a.shift].filter(x => !!x).join(' · ') }}</p>
              }
              @if (a.plannedEndDate) {
                <p class="candidate-assignments__muted" data-testid="candidate-assignment-planned-end">Planned to end {{ a.plannedEndDate | date: 'mediumDate' }}; last day worked {{ a.endDate | date: 'mediumDate' }}.</p>
              }
              @if (a.endReason) {
                <p class="candidate-assignments__muted">{{ a.status === 'Cancelled' ? 'Cancelled because' : 'Ended early because' }}: {{ a.endReason }}</p>
              }
              @if (a.canViewRates && a.payRate !== null && a.billRate !== null) {
                <p class="candidate-assignments__muted" data-testid="candidate-assignment-rates">
                  Pay {{ money(a.payRate) }}, bill {{ money(a.billRate) }} {{ ratePeriodLabel(a.ratePeriod) }}; margin {{ money(a.marginPerHour) }} per hour
                </p>
              }
            </li>
          }
        </ul>
      }
    </div>
  `,
  styles: [
    `
      .candidate-assignments__rating {
        margin: 0 0 var(--space-2, 0.5rem);
        font-weight: 600;
      }
      .candidate-assignments__dnr {
        display: flex;
        flex-wrap: wrap;
        gap: 0.4rem;
        margin: 0 0 var(--space-3, 0.75rem);
        padding: 0;
        list-style: none;
      }
      /* Red, and also words and an icon: never colour alone. */
      .candidate-assignments__dnr-chip {
        display: inline-flex;
        align-items: center;
        gap: 0.35rem;
        padding: 0.15rem 0.6rem;
        border: 1px solid var(--color-danger, #b42318);
        border-radius: 999px;
        background: var(--color-danger-soft, #fef3f2);
        color: var(--color-danger-text, #912018);
        font-size: 0.8125rem;
        font-weight: 600;
      }
      .candidate-assignments__list {
        margin: 0;
        padding: 0;
        list-style: none;
      }
      .candidate-assignments__item {
        margin-bottom: var(--space-3, 0.75rem);
        padding: var(--space-3, 0.75rem);
        border: 1px solid var(--color-border, #d0d5dd);
        border-radius: var(--radius-md, 6px);
      }
      .candidate-assignments__head {
        display: flex;
        flex-wrap: wrap;
        align-items: center;
        justify-content: space-between;
        gap: var(--space-2, 0.5rem);
      }
      .candidate-assignments__job {
        font-weight: 600;
      }
      .candidate-assignments__chip {
        display: inline-flex;
        align-items: center;
        gap: 0.35rem;
        padding: 0.15rem 0.6rem;
        border: 1px solid var(--color-border, #d0d5dd);
        border-radius: 999px;
        font-size: 0.8125rem;
        font-weight: 600;
      }
      .candidate-assignments__chip[data-status='EndedEarly'],
      .candidate-assignments__chip[data-status='Cancelled'] {
        border-style: dashed;
      }
      .candidate-assignments__dates {
        margin: var(--space-1, 0.25rem) 0;
      }
      .candidate-assignments__muted,
      .candidate-assignments__empty {
        margin: 0;
        color: var(--color-text-muted, #5b6472);
      }
      .candidate-assignments__link {
        padding: 0;
        border: 0;
        background: none;
        color: var(--color-link, #1d4ed8);
        text-decoration: underline;
        cursor: pointer;
      }
    `,
  ],
})
export class CandidateAssignmentsComponent implements OnChanges {
  @Input({ required: true }) candidateId!: string;

  private readonly service = inject(AssignmentService);
  private readonly candidates = inject(CandidateService);
  private readonly auth = inject(AuthService);

  readonly items = signal<AssignmentModel[]>([]);
  readonly loading = signal(true);
  readonly failed = signal(false);
  /** Chunk 67b: the facility ratings and active Do Not Returns of this clinician (staff only; null when not loaded or not allowed). */
  readonly summary = signal<CandidateEvaluationSummaryModel | null>(null);
  readonly ratingLine = computed(() => {
    const s = this.summary();
    return s ? ratingSummaryLine(s) : null;
  });
  readonly dnrChips = computed(() => (this.summary()?.doNotReturns ?? []).map(dnrChipLabel));

  readonly statusView = statusView;
  readonly durationLabel = durationLabel;
  readonly money = money;
  readonly ratePeriodLabel = ratePeriodLabel;

  ngOnChanges(): void {
    this.load();
    this.loadSummary();
  }

  /** The route needs ViewCandidates, so nobody without it asks. A failure just leaves the line out: the list below does not depend on it. */
  private loadSummary(): void {
    this.summary.set(null);
    if (!this.auth.hasPermission(Permission.ViewCandidates)) return;
    this.candidates.apiV1CandidatesIdEvaluationSummaryGet({ id: this.candidateId }).subscribe({
      next: (s) => this.summary.set(s),
      error: () => this.summary.set(null),
    });
  }

  load(): void {
    this.loading.set(true);
    this.failed.set(false);
    this.service.listForCandidate(this.candidateId).subscribe({
      next: (rows) => {
        this.items.set(rows);
        this.loading.set(false);
      },
      error: () => {
        this.failed.set(true);
        this.loading.set(false);
      },
    });
  }
}
