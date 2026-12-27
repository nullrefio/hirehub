import { HotlistItemKindConstants } from '../../api/models/hotlist-item-kind-constants';
import { HotlistItemModel } from '../../api/models/hotlist-item-model';
import { SavedViewShareScopeConstants } from '../../api/models/saved-view-share-scope-constants';
import { KIND_OPTIONS, countsText, describeSummary, itemLink, kindView, resultText, scopeLabel } from './hotlist-view';

const item = (extra: Partial<HotlistItemModel>): HotlistItemModel => ({
  id: 'i1', kind: HotlistItemKindConstants.Candidate, ordinal: 0, name: 'Ada', addedByUserId: 'u1', addedAt: '2026-10-09T10:00:00Z', ...extra,
});

describe('hotlist view helpers', () => {
  it('names every kind with a word and an icon', () => {
    expect(KIND_OPTIONS.length).toBe(3);
    expect(kindView(HotlistItemKindConstants.Candidate)).toMatchObject({ label: 'Candidate', icon: 'id-card' });
    expect(kindView(HotlistItemKindConstants.Job)).toMatchObject({ label: 'Job', icon: 'briefcase' });
    expect(kindView(HotlistItemKindConstants.ClientContact)).toMatchObject({ label: 'Contact', icon: 'building' });
  });

  it('links a candidate to the profile, a job to the scorecard and a contact to the client', () => {
    expect(itemLink(item({ candidateId: 'c1' }))).toEqual(['/candidates', 'c1']);
    expect(itemLink(item({ kind: HotlistItemKindConstants.Job, jobId: 'j1' }))).toEqual(['/jobs', 'j1', 'scorecard']);
    expect(itemLink(item({ kind: HotlistItemKindConstants.ClientContact, clientContactId: 'k1', clientId: 'cl1' }))).toEqual(['/clients', 'cl1']);
    expect(itemLink(item({ kind: HotlistItemKindConstants.ClientContact, clientContactId: 'k1' }))).toBeNull();
  });

  it('says who can see a list in words', () => {
    expect(scopeLabel(SavedViewShareScopeConstants.Private)).toBe('Private');
    expect(scopeLabel(SavedViewShareScopeConstants.Tenant)).toBe('Shared with the company');
  });

  it('counts the kinds that are present', () => {
    expect(countsText({ itemCount: 0, candidateCount: 0, jobCount: 0, clientContactCount: 0 })).toBe('Empty');
    expect(countsText({ itemCount: 1, candidateCount: 1, jobCount: 0, clientContactCount: 0 })).toBe('1 entry: 1 candidate');
    expect(countsText({ itemCount: 12, candidateCount: 9, jobCount: 2, clientContactCount: 1 })).toBe('12 entries: 9 candidates, 2 jobs, 1 contact');
  });

  it('summarises a bulk result and a page', () => {
    expect(resultText('Added', { succeededCount: 3, failedCount: 0, items: [] })).toBe('Added 3.');
    expect(resultText('Removed', { succeededCount: 2, failedCount: 1, items: [] })).toBe('Removed 2. 1 could not be removed.');
    expect(describeSummary(0, false)).toBe('This hotlist is empty.');
    expect(describeSummary(0, true)).toBe('No entries match.');
    expect(describeSummary(1, false)).toBe('1 entry');
    expect(describeSummary(5, true)).toBe('5 entries match');
  });
});
