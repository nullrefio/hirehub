import { HotlistBulkResultModel } from '../../api/models/hotlist-bulk-result-model';
import { HotlistItemKindConstants } from '../../api/models/hotlist-item-kind-constants';
import { HotlistItemModel } from '../../api/models/hotlist-item-model';
import { HotlistModel } from '../../api/models/hotlist-model';
import { SavedViewShareScopeConstants } from '../../api/models/saved-view-share-scope-constants';
import { IconName } from '../../shared/components/icon/icon';

/** Pure helpers behind the Hotlists pages (Chunk 59b): wording, links and the sentences a result shows. No Angular, so each rule is tested without a DOM. */

export interface KindView {
  label: string;
  plural: string;
  icon: IconName;
}

/** Every kind is a word plus an icon, never colour alone. */
export function kindView(kind: HotlistItemKindConstants): KindView {
  switch (kind) {
    case HotlistItemKindConstants.Job:
      return { label: 'Job', plural: 'jobs', icon: 'briefcase' };
    case HotlistItemKindConstants.ClientContact:
      return { label: 'Contact', plural: 'contacts', icon: 'building' };
    default:
      return { label: 'Candidate', plural: 'candidates', icon: 'id-card' };
  }
}

export const KIND_OPTIONS: readonly HotlistItemKindConstants[] = [HotlistItemKindConstants.Candidate, HotlistItemKindConstants.Job, HotlistItemKindConstants.ClientContact];

/** Where the entry's name goes: a candidate's profile, a job's scorecard, a contact's client page. Null when the entry cannot be opened. */
export function itemLink(item: HotlistItemModel): string[] | null {
  if (item.candidateId) return ['/candidates', item.candidateId];
  if (item.jobId) return ['/jobs', item.jobId, 'scorecard'];
  if (item.clientContactId && item.clientId) return ['/clients', item.clientId];
  return null;
}

export function scopeLabel(scope: SavedViewShareScopeConstants): string {
  return scope === SavedViewShareScopeConstants.Tenant ? 'Shared with the company' : 'Private';
}

/** "12 entries: 9 candidates, 2 jobs, 1 contact" (the zero kinds are left out). */
export function countsText(list: Pick<HotlistModel, 'candidateCount' | 'jobCount' | 'clientContactCount' | 'itemCount'>): string {
  if (list.itemCount === 0) return 'Empty';
  const parts: string[] = [];
  if (list.candidateCount > 0) parts.push(`${list.candidateCount} ${list.candidateCount === 1 ? 'candidate' : 'candidates'}`);
  if (list.jobCount > 0) parts.push(`${list.jobCount} ${list.jobCount === 1 ? 'job' : 'jobs'}`);
  if (list.clientContactCount > 0) parts.push(`${list.clientContactCount} ${list.clientContactCount === 1 ? 'contact' : 'contacts'}`);
  return `${list.itemCount} ${list.itemCount === 1 ? 'entry' : 'entries'}: ${parts.join(', ')}`;
}

/** The one-line outcome of a bulk call: "Added 3. 1 could not be added." */
export function resultText(verb: string, result: HotlistBulkResultModel): string {
  const done = `${verb} ${result.succeededCount}.`;
  return result.failedCount > 0 ? `${done} ${result.failedCount} could not be ${verb.toLowerCase()}.` : done;
}

export function describeSummary(total: number, filtered: boolean): string {
  if (total === 0) return filtered ? 'No entries match.' : 'This hotlist is empty.';
  return `${total} ${total === 1 ? 'entry' : 'entries'}${filtered ? ' match' : ''}`;
}
