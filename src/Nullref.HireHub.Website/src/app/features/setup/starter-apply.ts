import { WritableSignal } from '@angular/core';
import { Observable, catchError, concatMap, from, map, of, reduce, takeWhile, tap } from 'rxjs';
import { STARTER_APPLY_STEPS, StarterStepResult } from '../../shared/models/starter';
import { extractServerErrorMessage } from '../../shared/utils/http-error';

export type ApplyState = 'pending' | 'running' | 'done' | 'failed';

/** One line of the review step's live checklist. */
export interface ApplyRow {
  step: string;
  label: string;
  state: ApplyState;
  created: number;
  skipped: number;
  /** The server's note on success, or the error on failure. */
  message: string | null;
}

export function initialApplyRows(): ApplyRow[] {
  return STARTER_APPLY_STEPS.map((s) => ({ step: s.step, label: s.label, state: 'pending', created: 0, skipped: 0, message: null }));
}

/**
 * Runs the apply steps one after another in the fixed server order, updating `rows` as it goes. It stops at the first error
 * (the row shows the message) and emits false; it emits true when every step is done. Calling it again resumes: rows already
 * done are not called again, and the failed one is retried (each server step skips items that already exist, so a retry
 * after a half-finished step is safe).
 */
export function runStarterApply(apply: (step: string) => Observable<StarterStepResult>, rows: WritableSignal<ApplyRow[]>): Observable<boolean> {
  const patch = (step: string, change: Partial<ApplyRow>) =>
    rows.update((all) => all.map((r) => (r.step === step ? { ...r, ...change } : r)));

  const pending = rows()
    .filter((r) => r.state !== 'done')
    .map((r) => r.step);

  return from(pending).pipe(
    concatMap((step) => {
      patch(step, { state: 'running', message: null });
      return apply(step).pipe(
        tap((result) => patch(step, { state: 'done', created: result.created, skipped: result.skipped, message: result.message ?? null })),
        map(() => true),
        catchError((err: unknown) => {
          patch(step, { state: 'failed', message: extractServerErrorMessage(err, "This step didn't finish. Please try again.") });
          return of(false);
        }),
      );
    }),
    // inclusive: emit the failure, then stop, which cancels the steps that have not started
    takeWhile((ok) => ok, true),
    reduce((all, ok) => all && ok, true),
  );
}

export function allApplied(rows: readonly ApplyRow[]): boolean {
  return rows.every((r) => r.state === 'done');
}
