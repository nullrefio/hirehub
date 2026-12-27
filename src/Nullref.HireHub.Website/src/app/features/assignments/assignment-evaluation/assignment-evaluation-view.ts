import { AssignmentEvaluationModel } from '../../../api/models/assignment-evaluation-model';
import { AssignmentEvaluationSourceConstants } from '../../../api/models/assignment-evaluation-source-constants';
import { AssignmentModel } from '../../../api/models/assignment-model';
import { AssignmentStatusConstants } from '../../../api/models/assignment-status-constants';
import { DoNotReturnScopeConstants } from '../../../api/models/do-not-return-scope-constants';

/** Chunk 67b: the pure side of the assignment evaluation card (no Angular, no DOM). */

/** The words of the 1 to 5 rating; the number is always shown with its word, never a colour or a star shape alone. */
export const RATING_CHOICES: { value: number; label: string }[] = [
  { value: 1, label: 'Poor' },
  { value: 2, label: 'Fair' },
  { value: 3, label: 'Good' },
  { value: 4, label: 'Very good' },
  { value: 5, label: 'Excellent' },
];

export type RehireChoice = 'yes' | 'no' | 'unknown';

export const REHIRE_CHOICES: { value: RehireChoice; label: string }[] = [
  { value: 'yes', label: 'Yes' },
  { value: 'no', label: 'No' },
  { value: 'unknown', label: 'Not asked' },
];

export function rehireToChoice(value: boolean | null | undefined): RehireChoice {
  return value === true ? 'yes' : value === false ? 'no' : 'unknown';
}

export function choiceToRehire(choice: RehireChoice): boolean | null {
  return choice === 'yes' ? true : choice === 'no' ? false : null;
}

/** A placement that has not started has nothing to evaluate yet (the server answers 422 `not_started`), and a cancelled one never ran, so the card is hidden for both. */
export function canEvaluate(a: Pick<AssignmentModel, 'status'>): boolean {
  return a.status !== AssignmentStatusConstants.Scheduled && a.status !== AssignmentStatusConstants.Cancelled;
}

/** The evaluation the recruiter edits: the Staff row. Answers from a facility contact (source ClientContact) are shown read-only. */
export function staffEvaluation(items: readonly AssignmentEvaluationModel[]): AssignmentEvaluationModel | null {
  return items.find((i) => i.source === AssignmentEvaluationSourceConstants.Staff) ?? null;
}

export function contactEvaluations(items: readonly AssignmentEvaluationModel[]): AssignmentEvaluationModel[] {
  return items.filter((i) => i.source !== AssignmentEvaluationSourceConstants.Staff);
}

export function ratingText(rating: number | null | undefined): string {
  const word = RATING_CHOICES.find((c) => c.value === rating)?.label;
  return word ? `${rating} of 5, ${word}` : 'No rating';
}

export function rehireText(value: boolean | null | undefined): string {
  return value === true ? 'Would take them back' : value === false ? 'Would not take them back' : 'Not asked whether they would take them back';
}

/** "this facility" or "every facility of Mercy Health" for a DNR row. */
export function scopeText(scope: DoNotReturnScopeConstants | null | undefined, facility?: string | null, client?: string | null): string {
  if (scope === DoNotReturnScopeConstants.Client) return `every facility of ${client || 'this client'}`;
  return facility || 'this facility';
}

/** Why a save would be refused before asking the server, or null. At least one of the four answers is needed (the server says the same). */
export function emptyEvaluationMessage(v: { rating: number | null; rehire: RehireChoice; note: string; doNotReturn: boolean }): string | null {
  return v.rating === null && v.rehire === 'unknown' && !v.note.trim() && !v.doNotReturn ? 'Give a rating, say whether they would be taken back, add a note or mark Do Not Return.' : null;
}

/** "Average facility rating 4.3 from 6 ratings · would rehire 5 of 6". Null when nobody has rated or answered anything. "Would rehire" counts only answered questions (Yes out of Yes + No). */
export function ratingSummaryLine(s: { ratedCount: number; averageRating?: number | null; wouldRehireCount: number; wouldNotRehireCount: number }): string | null {
  const parts: string[] = [];
  if (s.ratedCount > 0 && s.averageRating !== null && s.averageRating !== undefined) {
    parts.push(`Average facility rating ${s.averageRating.toFixed(1)} from ${s.ratedCount} ${s.ratedCount === 1 ? 'rating' : 'ratings'}`);
  }
  const answered = s.wouldRehireCount + s.wouldNotRehireCount;
  if (answered > 0) parts.push(`would rehire ${s.wouldRehireCount} of ${answered}`);
  return parts.length > 0 ? parts.join(' · ') : null;
}

/** "DNR at St. Mary's" (facility scope) or "DNR at Mercy Health" (every facility of the client), with the details for the tooltip. */
export function dnrChipLabel(d: { evaluationId: string; scope: DoNotReturnScopeConstants; facilityName: string; clientName?: string | null; setAt: string; setByName?: string | null; note?: string | null }): { id: string; label: string; title: string } {
  const where = d.scope === DoNotReturnScopeConstants.Client ? `${d.clientName || 'client'} (every facility)` : d.facilityName;
  const label = d.scope === DoNotReturnScopeConstants.Client ? `DNR at ${d.clientName || 'client'}` : `DNR at ${d.facilityName}`;
  const when = d.setAt.slice(0, 10);
  const title = `Do Not Return at ${where}, set ${when}${d.setByName ? ' by ' + d.setByName : ''}${d.note ? `: ${d.note}` : ''}`;
  return { id: d.evaluationId, label, title };
}
