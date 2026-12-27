import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';
import { SaveSpamBlocklistEntryPayload, SpamBlocklistEntry } from '../models/spam-blocklist';

/** Real routes (ApplicationIntegrityController, TIER0-CHUNK22-SPEC.md §10), all
 * [HasPermission(ManageApplicationIntegrity)]: GET/POST /application-integrity/blocklist,
 * DELETE /application-integrity/blocklist/{id}. AddBlocklistEntry returns 409 with a
 * `{ error: "..." }` body on a duplicate (Type, Value) (DuplicateSpamBlocklistEntryException),
 * confirmed directly against the real controller -- left for the caller to branch on
 * `err.status === 409` rather than trying to parse the message out of that body:
 * extractServerErrorMessage (shared/utils/http-error.ts) only recognizes `message`/`errors`/
 * `errorMessage`/`title` body keys, not this bare singular `error` key, so it cannot actually
 * pull ex.Message out of this particular shape -- ApplicationIntegrityComponent's own submit()
 * follows features/tenant/create-tenant/create-tenant.ts's own precedent instead, branching on
 * the status code and showing a fixed inline message for the 409 case.
 *
 * ListBlocklistEntries is wrapped server-side in a ListItemsModel ({ items: [...] }) --
 * confirmed against the real generated
 * api/models/spam-blocklist-entry-model-list-items-model.ts -- unwrapped here to a plain array,
 * the same `.pipe(map((r) => r.items))` pattern shared/services/record-keeping.service.ts's own
 * listHolds()/getRetentionPolicyHistory() cite from shared/services/workflow.service.ts. Not
 * paged -- ListBlocklistEntries takes no query parameters at all. */
@Injectable({ providedIn: 'root' })
export class ApplicationIntegrityService {
  private readonly http = inject(HttpClient);

  list(): Observable<SpamBlocklistEntry[]> {
    return this.http
      .get<{ items: SpamBlocklistEntry[] }>(
        `${environment.apiBaseUrl}/application-integrity/blocklist`,
      )
      .pipe(map((r) => r.items));
  }

  add(payload: SaveSpamBlocklistEntryPayload): Observable<SpamBlocklistEntry> {
    return this.http.post<SpamBlocklistEntry>(
      `${environment.apiBaseUrl}/application-integrity/blocklist`,
      payload,
    );
  }

  remove(id: string): Observable<void> {
    return this.http.delete<void>(`${environment.apiBaseUrl}/application-integrity/blocklist/${id}`);
  }
}
