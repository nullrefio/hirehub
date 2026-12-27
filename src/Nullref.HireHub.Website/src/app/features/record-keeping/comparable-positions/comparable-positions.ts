import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { EMPTY, catchError } from 'rxjs';
import { ButtonComponent } from '../../../shared/components/button/button';
import { SkeletonTableComponent } from '../../../shared/components/skeleton/skeleton-table';
import { CardComponent } from '../../../shared/components/card/card';
import { FormFieldComponent } from '../../../shared/components/form-field/form-field';
import { extractServerErrorMessage } from '../../../shared/utils/http-error';
import { ComparablePosition } from '../../../shared/models/record-keeping';
import { RecordKeepingService } from '../../../shared/services/record-keeping.service';
import { HintComponent } from '../../../shared/components/hint/hint';
import { PageHelpComponent } from '../../../shared/components/page-help/page-help';

/**
 * "Comparable positions" compliance lookup (TIER0-CHUNK21-SPEC.md §0 Decision 15/16, §10,
 * Website/AGENTS.md's Chunk 21 design notes). Reconstructs every candidate's pipeline stage on
 * a job as of a past date, alongside their current stage -- the "someone is answering a
 * discrimination charge" tool this app's compliance/legal audience uses, gated by
 * Permission.ViewAuditLog (the same permission AuditController.Search already uses for that
 * audience's other tooling).
 *
 * Deliberately its own top-level route (app.routes.ts), NOT nested under `/admin` alongside
 * features/admin/record-keeping: `/admin`'s child routes carry no permission gate of their own
 * today (only the top-level `/admin` route itself is OR-permission-gated), so nesting this here
 * would let anyone who can reach `/admin` for any unrelated reason (ManageUsers, ManagePipelines,
 * etc.) navigate to it via the shared admin sidebar -- exactly what this tool's narrower,
 * possibly non-overlapping ViewAuditLog audience should not get for free. A compliance officer
 * who holds ViewAuditLog may hold no ManageRecordRetention-gated admin permission at all, and the
 * reverse is equally true.
 *
 * Read-only, ad-hoc lookup by job id + as-of date -- no persisted list, no history, nothing
 * cached between visits. jobId is a raw GUID text input, the same reasoning
 * features/admin/record-keeping/record-keeping.ts's own legal-hold scope-id field documents:
 * there is no job-picker widget in this codebase for arbitrary cross-entity id entry.
 */
@Component({
  selector: 'app-comparable-positions',
  standalone: true,
  imports: [PageHelpComponent, HintComponent, ReactiveFormsModule, ButtonComponent, CardComponent, FormFieldComponent, SkeletonTableComponent],
  templateUrl: './comparable-positions.html',
  styleUrl: './comparable-positions.scss',
})
export class ComparablePositionsComponent {
  private readonly fb = inject(FormBuilder);
  private readonly recordKeepingService = inject(RecordKeepingService);

  readonly form = this.fb.nonNullable.group({
    jobId: ['', Validators.required],
    asOfDate: ['', Validators.required],
  });

  readonly results = signal<ComparablePosition[]>([]);
  readonly loading = signal(false);
  readonly loadError = signal(false);
  /** Distinguishes "hasn't searched yet" from "searched, nothing found" -- both render `results()`
   * as an empty array, so the template needs this to choose the right empty-state message. */
  readonly searched = signal(false);
  /** Set alongside loadError() so the template can show the real server message. */
  readonly errorMessage = signal<string | null>(null);

  search(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    const raw = this.form.getRawValue();
    // Same `type="date"` -> ISO conversion features/analytics/analytics.ts's own date-range
    // filters already use.
    const asOfDate = new Date(raw.asOfDate).toISOString();

    this.loading.set(true);
    this.loadError.set(false);
    this.recordKeepingService
      .getComparablePositions(raw.jobId, asOfDate)
      .pipe(
        catchError((err) => {
          this.loadError.set(true);
          this.loading.set(false);
          this.errorMessage.set(
            extractServerErrorMessage(err, "Couldn't load comparable positions for that job."),
          );
          // A failed search is not "searched, nothing found": keep searched() false and
          // clear stale rows, then complete without emitting to the subscriber below.
          this.results.set([]);
          this.searched.set(false);
          return EMPTY;
        }),
      )
      .subscribe((results) => {
        this.results.set(results);
        this.loading.set(false);
        this.searched.set(true);
      });
  }

  stageChanged(row: ComparablePosition): boolean {
    return row.stageIdAsOfDate !== row.currentStageId;
  }
}
