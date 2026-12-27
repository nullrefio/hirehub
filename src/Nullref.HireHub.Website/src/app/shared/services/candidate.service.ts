import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { EMPTY, Observable, expand, map, reduce } from 'rxjs';
import { environment } from '../../../environments/environment';
import { Candidate, ReferCandidatePayload } from '../models/candidate';
import { PaginatedResult } from '../models/ticket';
import { DEFAULT_PAGE_SIZE } from '../utils/paging';
import { BulkActionResult, BulkActionResultWire, CsvImportRowResult } from '../models/bulk-action';

/** Chunk 66a: the "bench" filters of GET /candidates and /candidates/export: free to start within N days (1-180), optionally narrowed to a specialty (up to 80 characters, '~none~' = no specialty) and to a state a person counts in ('unknown' = no valid licence).
 * `benchState` needs `availableWithinDays` (the server rejects it otherwise). Only the set ones are sent. */
export interface CandidateBenchFilter {
  availableWithinDays?: number | null;
  specialty?: string | null;
  benchState?: string | null;
}

/** Chunk 68c: the radius search of GET /candidates and /candidates/export: candidates living within `withinMiles` (1-500) of a facility or of a ZIP (one origin, never both). The rows then come back nearest first, each with `distanceMiles`. */
export interface CandidateNearFilter {
  nearFacilityId?: string | null;
  nearZip?: string | null;
  withinMiles: number;
}

/** Real route: GET /candidates?Search=&PageNumber=&PageSize=&InTalentPoolOnly=&LicensedIn=
 * (CandidateController.List) → PaginatedResponseModel<CandidateModel> (CONVENTIONS.md
 * Amendment A10 — confirmed against swagger.json and CandidateListQueryModel directly; this
 * doc comment used to claim PagedResultModel/page/pageSize, which no longer matches the real
 * controller once TIER0-CHUNK14-SPEC.md's InTalentPoolOnly filter was added to it — see
 * PaginatedResult<T>'s own doc comment in shared/models/ticket.ts). Query-string keys are
 * matched case-insensitively by ASP.NET model binding, so the lowerCamelCase keys sent below
 * bind correctly to the PascalCase model properties (`pageNumber` → `PageNumber`, etc.) —
 * `inTalentPoolOnly` is only sent when true, mirroring how `search` is only sent when set. */
@Injectable({ providedIn: 'root' })
export class CandidateService {
  private readonly http = inject(HttpClient);

  list(
    search?: string,
    page = 1,
    pageSize = DEFAULT_PAGE_SIZE,
    inTalentPoolOnly?: boolean,
    licensedIn?: string,
    bench?: CandidateBenchFilter,
    near?: CandidateNearFilter | null,
  ): Observable<PaginatedResult<Candidate>> {
    const params: Record<string, string> = {
      pageNumber: String(page),
      pageSize: String(pageSize),
    };
    if (search) {
      params['search'] = search;
    }
    if (inTalentPoolOnly) {
      params['inTalentPoolOnly'] = 'true';
    }
    // Chunk 53c: state code(s), comma separated; the server keeps candidates with a VERIFIED, unexpired licence in any of them (a compact licence covers its member states).
    if (licensedIn) {
      params['licensedIn'] = licensedIn;
    }
    if (bench?.availableWithinDays) {
      params['availableWithinDays'] = String(bench.availableWithinDays);
    }
    if (bench?.specialty) {
      params['specialty'] = bench.specialty;
    }
    if (bench?.benchState) {
      params['benchState'] = bench.benchState;
    }
    if (near && (near.nearFacilityId || near.nearZip)) {
      if (near.nearFacilityId) params['nearFacilityId'] = near.nearFacilityId;
      else if (near.nearZip) params['nearZip'] = near.nearZip;
      params['withinMiles'] = String(near.withinMiles);
    }
    return this.http.get<PaginatedResult<Candidate>>(`${environment.apiBaseUrl}/candidates`, {
      params,
    });
  }

  get(id: string): Observable<Candidate> {
    return this.http.get<Candidate>(`${environment.apiBaseUrl}/candidates/${id}`);
  }

  /** Candidate has no "no paging" GET (unlike /tickets/board), so this pulls one large page —
   * good enough for resolving names on the kanban board without standing up a dedicated
   * bulk/lookup endpoint. Revisit if a tenant's candidate list grows past this page size.
   * Deliberately does not thread inTalentPoolOnly through — every caller of listAll() today
   * (TicketLookupService) needs every candidate for name resolution, talent-pool or not. */
  listAll(): Observable<PaginatedResult<Candidate>> {
    return this.list(undefined, 1, 1000);
  }

  /** Every candidate matching the given filters, ignoring the screen's pagination: fetches page 1
   * and then keeps requesting the following pages (driven by the server's own `totalPages`, so a
   * server-side page-size clamp cannot truncate the result) until the last one. Used by the
   * candidate list's CSV export; there is no dedicated non-paginated endpoint. */
  listAllMatching(
    search?: string,
    inTalentPoolOnly?: boolean,
    pageSize = 200,
    licensedIn?: string,
    bench?: CandidateBenchFilter,
    near?: CandidateNearFilter | null,
  ): Observable<Candidate[]> {
    return this.list(search, 1, pageSize, inTalentPoolOnly, licensedIn, bench, near).pipe(
      // `index` is the 0-based count of pages already emitted, so the next page is index + 2.
      expand((result, index) =>
        index + 2 <= result.totalPages
          ? this.list(search, index + 2, pageSize, inTalentPoolOnly, licensedIn, bench, near)
          : EMPTY,
      ),
      reduce((all, result) => all.concat(result.items), [] as Candidate[]),
    );
  }

  /** POST /candidates/bulk/tag -- body = BulkTagModel (TIER0-CHUNK14-SPEC.md §0
   * Decisions 3/5/6/10, Chunk 14 Part B). [HasPermission(EditCandidates)] server-side, a
   * single tenant-wide check up front -- no job-scoping exists for candidates today, so
   * (unlike TicketService.bulkMoveStage) this needs no per-item authorization check.
   * Partial-success, never all-or-nothing: ALWAYS read every item's succeeded/error, never
   * assume the whole batch succeeded just because the HTTP call itself returned 200 -- see
   * candidate-list.ts's bulk-select action bar. Response is wrapped server-side in a
   * ListItemsModel ({ items: [...] }), unwrapped here the same way; each item's wire field
   * is `ticketId` (BulkActionResultModel's own shared shape, reused from
   * TicketService.bulkMoveStage), remapped to `itemId` -- see shared/models/bulk-action.ts's
   * own doc comment for why. */
  bulkTag(candidateIds: string[], tag: string): Observable<BulkActionResult[]> {
    return this.http
      .post<{ items: BulkActionResultWire[] }>(`${environment.apiBaseUrl}/candidates/bulk/tag`, {
        candidateIds,
        tag,
      })
      .pipe(
        map((r) =>
          r.items.map((item) => ({
            itemId: item.ticketId,
            succeeded: item.succeeded,
            error: item.error,
          })),
        ),
      );
  }

  /** POST /candidates/import -- multipart/form-data, field name "file" (mirroring
   * features/candidates/candidate.service.ts's uploadResume() pattern exactly, per the
   * brief -- confirmed directly against CandidateController.Import's own
   * `[Required] IFormFile file` parameter, same default-binds-by-parameter-name convention
   * every other multipart upload in this app already relies on). Imported candidates land
   * in the talent pool only -- never a Ticket/pipeline (TIER0-CHUNK14-SPEC.md §0
   * Decision 2) -- candidate-list.ts's import dialog says so plainly. Response is wrapped
   * server-side in a ListItemsModel, unwrapped here the same way every other list-endpoint
   * service in this app already does; each row's own RowNumber/succeeded/error is a
   * separate, differently-shaped partial-success report from BulkActionResult above (see
   * CsvImportRowResult's own doc comment) -- never collapse it into a single pass/fail
   * summary (Decision 5's same per-item principle). */
  importCsv(file: File): Observable<CsvImportRowResult[]> {
    const formData = new FormData();
    formData.append('file', file);
    return this.http
      .post<{ items: CsvImportRowResult[] }>(`${environment.apiBaseUrl}/candidates/import`, formData)
      .pipe(map((r) => r.items));
  }

  /** POST /candidates/refer -- deliberately callable by ANY authenticated user, no
   * permission required at all (TIER0-CHUNK14-SPEC.md §0 Decision 7 --
   * CandidateController.Refer is [Authorize] + [HasPermissionSkipValidate], not
   * [HasPermission(...)], confirmed directly by reading the controller). This is the ONE
   * method on this service that is not gated behind ViewCandidates/EditCandidates like
   * every other method here -- do not add a permission check to the route
   * (app.routes.ts's `refer` route) or a guard around the page that calls this
   * (features/referrals/refer-candidate/), that would defeat the entire point of an
   * employee referral program (any authenticated employee, not just recruiters, can vouch
   * for someone). */
  refer(payload: ReferCandidatePayload): Observable<Candidate> {
    return this.http.post<Candidate>(`${environment.apiBaseUrl}/candidates/refer`, payload);
  }
}
