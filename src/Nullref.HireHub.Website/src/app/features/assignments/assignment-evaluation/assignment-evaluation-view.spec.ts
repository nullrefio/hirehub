import { AssignmentStatusConstants } from '../../../api/models/assignment-status-constants';
import { DoNotReturnScopeConstants } from '../../../api/models/do-not-return-scope-constants';
import { canEvaluate, choiceToRehire, dnrChipLabel, emptyEvaluationMessage, ratingSummaryLine, rehireToChoice, scopeText } from './assignment-evaluation-view';

describe('assignment-evaluation-view (Chunk 67b)', () => {
  it('hides the card for a Scheduled or Cancelled placement only', () => {
    expect(Object.values(AssignmentStatusConstants).filter((status) => canEvaluate({ status }))).toEqual(['Active', 'Completed', 'EndedEarly']);
  });

  it('maps the Yes / No / Not asked answer both ways', () => {
    expect([true, false, null, undefined].map(rehireToChoice)).toEqual(['yes', 'no', 'unknown', 'unknown']);
    expect((['yes', 'no', 'unknown'] as const).map(choiceToRehire)).toEqual([true, false, null]);
  });

  it('writes the profile header: average, count and how many would rehire of those asked', () => {
    expect(ratingSummaryLine({ ratedCount: 6, averageRating: 4.3, wouldRehireCount: 5, wouldNotRehireCount: 1 })).toBe('Average facility rating 4.3 from 6 ratings · would rehire 5 of 6');
    expect(ratingSummaryLine({ ratedCount: 1, averageRating: 5, wouldRehireCount: 0, wouldNotRehireCount: 0 })).toBe('Average facility rating 5.0 from 1 rating');
    expect(ratingSummaryLine({ ratedCount: 0, averageRating: null, wouldRehireCount: 0, wouldNotRehireCount: 0 })).toBeNull();
  });

  it('labels a DNR chip by the facility, or by the client when it covers every facility', () => {
    const base = { evaluationId: 'e1', facilityName: "St. Mary's", clientName: 'Mercy Health', setAt: '2026-09-12T00:00:00Z', setByName: 'Ann', note: null };
    expect(dnrChipLabel({ ...base, scope: DoNotReturnScopeConstants.Facility }).label).toBe("DNR at St. Mary's");
    expect(dnrChipLabel({ ...base, scope: DoNotReturnScopeConstants.Client }).label).toBe('DNR at Mercy Health');
    expect(dnrChipLabel({ ...base, scope: DoNotReturnScopeConstants.Facility }).title).toBe("Do Not Return at St. Mary's, set 2026-09-12 by Ann");
  });

  it('describes the scope in words', () => {
    expect(scopeText(DoNotReturnScopeConstants.Client, "St. Mary's", 'Mercy Health')).toBe('every facility of Mercy Health');
    expect(scopeText(DoNotReturnScopeConstants.Facility, "St. Mary's", 'Mercy Health')).toBe("St. Mary's");
  });

  it('needs at least one answer', () => {
    expect(emptyEvaluationMessage({ rating: null, rehire: 'unknown', note: ' ', doNotReturn: false })).not.toBeNull();
    expect(emptyEvaluationMessage({ rating: 3, rehire: 'unknown', note: '', doNotReturn: false })).toBeNull();
    expect(emptyEvaluationMessage({ rating: null, rehire: 'no', note: '', doNotReturn: false })).toBeNull();
  });
});
