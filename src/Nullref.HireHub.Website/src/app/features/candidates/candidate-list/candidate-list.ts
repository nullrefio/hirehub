import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink, RouterOutlet } from '@angular/router';
import { Subject, catchError, debounceTime, distinctUntilChanged, of } from 'rxjs';
import { ButtonComponent } from '../../../shared/components/button/button';
import { AddToHotlistDialogComponent } from '../../hotlists/add-to-hotlist-dialog';
import { SkeletonTableComponent } from '../../../shared/components/skeleton/skeleton-table';
import { CardComponent } from '../../../shared/components/card/card';
import { FileDropzoneComponent } from '../../../shared/components/file-dropzone/file-dropzone';
import { BulkActionResult, CsvImportRowResult } from '../../../shared/models/bulk-action';
import { Candidate } from '../../../shared/models/candidate';
import { PaginatedResult } from '../../../shared/models/ticket';
import { PaginatorComponent } from '../../../shared/components/paginator/paginator';
import { DEFAULT_PAGE_SIZE } from '../../../shared/utils/paging';
import { US_STATE_CODES } from '../../../shared/utils/job-filter';
import { US_TILE_GRID } from '../../../shared/components/us-state-map/us-state-map-model';
import { FacilityModel } from '../../../api/models/facility-model';
import { FacilityPickerComponent } from '../../../shared/components/facility-picker/facility-picker';
import { distanceText, isWellFormedZip, nearSearchErrorMessage } from '../../../shared/utils/home-distance';
import { CandidateBenchFilter, CandidateNearFilter, CandidateService } from '../../../shared/services/candidate.service';
import { ToastService } from '../../../shared/notifications/toast.service';
import { CANDIDATE_CSV_HEADER } from '../../../shared/utils/candidate-csv';
import { ExportParams } from '../../../shared/utils/csv-export';
import { ExportCsvButtonComponent } from '../../../shared/components/export-csv-button/export-csv-button';
import { extractServerErrorMessage } from '../../../shared/utils/http-error';
import { HintComponent } from '../../../shared/components/hint/hint';
import { usePageTour } from '../../../shared/tours';
import { CANDIDATES_TOUR } from './candidate-list.tour';
import { PageHelpComponent } from '../../../shared/components/page-help/page-help';

/** CandidateService.BulkActionMaxItems (backend constant, TIER0-CHUNK14-SPEC.md §0 Decision 6)
 * — pre-empted client-side here the same way board.ts's own bulk-move bar pre-empts
 * TicketService.BulkActionMaxItems, rather than only ever letting the server's 400 surface. */
const BULK_ACTION_MAX_ITEMS = 200;

/** CandidateService.CsvImportMaxRows (backend constant, TIER0-CHUNK14-SPEC.md §0 Decision 6) —
 * pre-empted client-side on a best-effort basis: the import dialog counts non-blank lines in
 * the chosen file (minus the header row) as soon as it's picked, so an obviously-too-big file
 * is flagged before upload rather than only after a 400 comes back. This is not a byte-for-byte
 * reproduction of the server's own CsvHelper-based row count (a field containing an embedded
 * newline inside quotes would be miscounted here), so the server's own rejection is still the
 * real backstop — this is a fast, good-enough early warning, not a guarantee. */
const CSV_IMPORT_MAX_ROWS = 500;

/** Chunk 68c: the radius choices of the "Near" filter; anything else is typed (1-500). */
export const NEAR_RADIUS_PRESETS: readonly number[] = [10, 25, 50, 100, 250];
const NEAR_DEFAULT_MILES = 50;
const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

type NearMode = 'off' | 'facility' | 'zip';

/**
 * Staff-facing candidate list page (TIER0-CHUNK14-SPEC.md Part A; Website/AGENTS.md's Chunk 14
 * design note claimed this could "reuse the existing candidate list/grid" — that turned out to
 * be false, confirmed by direct investigation: the only prior candidate-related UI was
 * candidate-profile (single-candidate detail, requires already knowing an id) and the kanban
 * board (lists Tickets, not raw Candidates — a talent-pool candidate has zero Tickets and would
 * never appear there). This is that missing page, built minimal on purpose: search, an
 * "in talent pool only" toggle (GET /candidates?inTalentPoolOnly=true), and paging via the shared `app-paginator`.
 *
 * Part B (this update, TIER0-CHUNK14-SPEC.md, Chunk 14 Part B) adds: a per-row checkbox column
 * + a bulk "Tag" action bar (POST /candidates/bulk/tag), and a CSV import dialog
 * (POST /candidates/import) reached from the page header.
 *
 * No debounce pattern existed anywhere else in this app to copy (board.ts's own search box
 * filters an already-fetched in-memory list, no debounce needed there) — this is the first
 * server-querying debounced search box in the app, a plain Subject + debounceTime(300) +
 * distinctUntilChanged(), nothing fancier.
 */
@Component({
  selector: 'app-candidate-list',
  standalone: true,
  imports: [PageHelpComponent, ExportCsvButtonComponent, 
    HintComponent,
    RouterLink,
    RouterOutlet,
    CardComponent,
    ButtonComponent,
    AddToHotlistDialogComponent,
    FileDropzoneComponent,
    SkeletonTableComponent,
    PaginatorComponent,
    FacilityPickerComponent,
  ],
  templateUrl: './candidate-list.html',
  styleUrl: './candidate-list.scss',
})
export class CandidateListComponent {
  private readonly candidateService = inject(CandidateService);
  private readonly toastService = inject(ToastService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  readonly candidates = signal<Candidate[]>([]);
  readonly loading = signal(true);
  readonly loadError = signal(false);

  readonly search = signal('');
  readonly inTalentPoolOnly = signal(false);
  /** Chunk 53c: "Licensed in" filter, one state code or '' for any. Starts from `?licensedIn=XX` (the job list links here); anything that is not a state code is ignored. */
  readonly licensedIn = signal(CandidateListComponent.initialLicensedIn(this.route.snapshot?.queryParamMap?.get('licensedIn')));
  /**
   * Chunk 66a: the bench filter from `?availableWithinDays=30&specialty=ICU&benchState=TX` (the "See the N candidates" link of Analytics > Demand > Supply vs demand). Read once, like `licensedIn`. There are no controls for it: it
   * shows as a notice in words with "Show all candidates". A missing or out-of-range day count drops all three (the server needs the days for a state); a specialty is cut to 80 characters; a state must be a code or 'unknown'.
   */
  readonly bench = signal<CandidateBenchFilter | null>(CandidateListComponent.initialBench(this.route.snapshot?.queryParamMap));
  readonly benchText = computed(() => CandidateListComponent.describeBench(this.bench()));

  // --- Chunk 68c: the "Near" radius filter. Starts from `?nearFacilityId=&withinMiles=` or `?nearZip=&withinMiles=`; the URL follows the controls. ---
  private readonly initialNear = CandidateListComponent.initialNear(this.route.snapshot?.queryParamMap);
  readonly nearPresets = NEAR_RADIUS_PRESETS;
  readonly nearMode = signal<NearMode>(this.initialNear.mode);
  readonly nearFacilityId = signal<string | null>(this.initialNear.facilityId);
  /** What is typed in the ZIP box, and the ZIP that was applied from it. */
  readonly nearZipText = signal(this.initialNear.zip);
  readonly nearZip = signal(this.initialNear.zip);
  readonly withinMiles = signal(this.initialNear.miles);
  /** True when the radius is a typed number rather than one of the presets. */
  readonly nearCustomRadius = signal(!NEAR_RADIUS_PRESETS.includes(this.initialNear.miles));
  /** A message in words when the radius search cannot run (unknown facility, unrecognised ZIP, a bad box entry). */
  readonly nearError = signal<string | null>(null);
  /** The filter sent to the server, or null while it is off or incomplete. */
  readonly nearFilter = computed<CandidateNearFilter | null>(() => {
    const mode = this.nearMode();
    const miles = this.withinMiles();
    if (mode === 'facility' && this.nearFacilityId()) return { nearFacilityId: this.nearFacilityId(), withinMiles: miles };
    if (mode === 'zip' && this.nearZip()) return { nearZip: this.nearZip(), withinMiles: miles };
    return null;
  });
  /** Every state and DC by name, for the filter's dropdown. */
  readonly stateOptions = [...US_TILE_GRID].sort((a, b) => a.name.localeCompare(b.name));
  readonly page = signal(1);
  readonly pageSize = signal(DEFAULT_PAGE_SIZE);
  readonly totalItems = signal(0);
  readonly totalPages = signal(0);

  private readonly searchInput$ = new Subject<string>();

  // --- Bulk select + "Tag" (TIER0-CHUNK14-SPEC.md §0 Decisions 3/5/6/10, Chunk 14 Part B) ---
  readonly selectedIds = signal<Set<string>>(new Set());
  readonly selectedCount = computed(() => this.selectedIds().size);
  readonly selectedIdList = computed(() => [...this.selectedIds()]);
  /** Chunk 59b: the hotlist dialog is open for the selected candidates. */
  readonly hotlistDialogOpen = signal(false);

  /** The dialog finished: the selection is on a list now, so start clean. */
  hotlistDone(): void {
    this.hotlistDialogOpen.set(false);
    this.selectedIds.set(new Set());
  }
  readonly bulkActionMaxItems = BULK_ACTION_MAX_ITEMS;
  readonly overBulkCap = computed(() => this.selectedCount() > BULK_ACTION_MAX_ITEMS);
  readonly allOnPageSelected = computed(() => {
    const rows = this.candidates();
    return rows.length > 0 && rows.every((c) => this.selectedIds().has(c.id));
  });

  readonly tagInput = signal('');
  readonly tagging = signal(false);
  readonly bulkTagResults = signal<BulkActionResult[] | null>(null);
  /** Candidate names for whatever was just tagged, captured right before the call (selection
   * is cleared once it comes back), purely so the results list can show a name instead of a
   * bare candidate guid. */
  private bulkTagNames: Record<string, string> = {};

  // --- CSV import dialog (TIER0-CHUNK14-SPEC.md §0 Decisions 2/5/6, Chunk 14 Part B) ---
  readonly showImportDialog = signal(false);
  readonly importFile = signal<File | null>(null);
  readonly importing = signal(false);
  readonly importResults = signal<CsvImportRowResult[] | null>(null);
  readonly importRowCountWarning = signal<string | null>(null);
  readonly csvImportMaxRows = CSV_IMPORT_MAX_ROWS;
  /** Header row shown in the dialog's hint; shared with the export so the two cannot drift. */
  readonly csvHeader = CANDIDATE_CSV_HEADER;

  // --- CSV export (Chunk 59c: built and audited by the server, GET /candidates/export) ---
  /** The filters the visible list was loaded with; the export is every candidate matching them, ignoring the page. */
  readonly exportParams = computed<ExportParams>(() => ({
    Search: this.search().trim(),
    InTalentPoolOnly: this.inTalentPoolOnly(),
    LicensedIn: this.licensedIn(),
    AvailableWithinDays: this.bench()?.availableWithinDays,
    Specialty: this.bench()?.specialty,
    BenchState: this.bench()?.benchState,
    NearFacilityId: this.nearFilter()?.nearFacilityId,
    NearZip: this.nearFilter()?.nearZip,
    WithinMiles: this.nearFilter()?.withinMiles,
  }));

  constructor() {
    usePageTour(CANDIDATES_TOUR);
    this.searchInput$
      .pipe(debounceTime(300), distinctUntilChanged(), takeUntilDestroyed(this.destroyRef))
      .subscribe((term) => {
        this.search.set(term);
        this.page.set(1);
        this.load();
      });

    this.load();
  }

  onSearchInput(event: Event): void {
    this.searchInput$.next((event.target as HTMLInputElement).value);
  }

  private static initialLicensedIn(raw: string | null | undefined): string {
    const code = raw?.trim().toUpperCase() ?? '';
    return US_STATE_CODES.has(code) ? code : '';
  }

  private static initialNear(params: { get(name: string): string | null } | null | undefined): { mode: NearMode; facilityId: string | null; zip: string; miles: number } {
    const rawMiles = Number(params?.get('withinMiles'));
    const miles = Number.isInteger(rawMiles) && rawMiles >= 1 && rawMiles <= 500 ? rawMiles : NEAR_DEFAULT_MILES;
    const facility = params?.get('nearFacilityId')?.trim() ?? '';
    if (GUID.test(facility)) return { mode: 'facility', facilityId: facility.toLowerCase(), zip: '', miles };
    const zip = params?.get('nearZip')?.trim() ?? '';
    if (isWellFormedZip(zip)) return { mode: 'zip', facilityId: null, zip, miles };
    return { mode: 'off', facilityId: null, zip: '', miles: NEAR_DEFAULT_MILES };
  }

  private static initialBench(params: { get(name: string): string | null } | null | undefined): CandidateBenchFilter | null {
    const days = Number(params?.get('availableWithinDays'));
    if (!Number.isInteger(days) || days < 1 || days > 180) return null;
    const specialty = params?.get('specialty')?.trim().slice(0, 80) ?? '';
    const rawState = params?.get('benchState')?.trim() ?? '';
    const state = rawState.toLowerCase() === 'unknown' ? 'unknown' : US_STATE_CODES.has(rawState.toUpperCase()) ? rawState.toUpperCase() : '';
    return { availableWithinDays: days, specialty: specialty || null, benchState: state || null };
  }

  /** "Free to start within 30 days · ICU · TX", in words. */
  private static describeBench(bench: CandidateBenchFilter | null): string {
    if (!bench?.availableWithinDays) return '';
    const parts = [`Free to start within ${bench.availableWithinDays} ${bench.availableWithinDays === 1 ? 'day' : 'days'}`];
    if (bench.specialty) parts.push(bench.specialty === '~none~' ? 'no specialty' : bench.specialty);
    if (bench.benchState) parts.push(bench.benchState === 'unknown' ? 'no valid licence state' : bench.benchState);
    return parts.join(' \u00b7 ');
  }

  /** Remove the bench filter: the query parameters go too, so a reload does not bring it back. */
  clearBench(): void {
    this.bench.set(null);
    this.page.set(1);
    void this.router.navigate([], { relativeTo: this.route, queryParams: { availableWithinDays: null, specialty: null, benchState: null }, queryParamsHandling: 'merge', replaceUrl: true });
    this.load();
  }

  onNearModeChange(event: Event): void {
    this.nearMode.set((event.target as HTMLSelectElement).value as NearMode);
    this.nearError.set(null);
    this.afterNearChange();
  }

  onNearFacility(facility: FacilityModel | null): void {
    this.nearFacilityId.set(facility?.id ?? null);
    this.afterNearChange();
  }

  onNearZipInput(event: Event): void {
    this.nearZipText.set((event.target as HTMLInputElement).value);
  }

  /** Applies the typed ZIP (Enter or the Search button). A malformed ZIP is explained here instead of being sent. */
  applyNearZip(): void {
    const zip = this.nearZipText().trim();
    if (zip === '') {
      this.nearZip.set('');
      this.nearError.set(null);
    } else if (!isWellFormedZip(zip)) {
      this.nearError.set('Enter a 5-digit ZIP (or ZIP+4).');
      return;
    } else {
      this.nearZip.set(zip);
    }
    this.afterNearChange();
  }

  onNearRadiusSelect(event: Event): void {
    const value = (event.target as HTMLSelectElement).value;
    if (value === 'other') {
      this.nearCustomRadius.set(true);
      return;
    }
    this.nearCustomRadius.set(false);
    this.withinMiles.set(Number(value));
    this.afterNearChange();
  }

  onNearRadiusInput(event: Event): void {
    const n = Number((event.target as HTMLInputElement).value);
    if (!Number.isInteger(n) || n < 1 || n > 500) {
      this.nearError.set('The radius must be a whole number of miles from 1 to 500.');
      return;
    }
    this.nearError.set(null);
    this.withinMiles.set(n);
    this.afterNearChange();
  }

  /** Back to every candidate: the controls, the query parameters and the Distance column all go. */
  clearNear(): void {
    this.nearMode.set('off');
    this.nearFacilityId.set(null);
    this.nearZip.set('');
    this.nearZipText.set('');
    this.nearError.set(null);
    this.afterNearChange();
  }

  private afterNearChange(): void {
    const near = this.nearFilter();
    void this.router.navigate([], {
      relativeTo: this.route,
      queryParams: { nearFacilityId: near?.nearFacilityId ?? null, nearZip: near?.nearZip ?? null, withinMiles: near ? near.withinMiles : null },
      queryParamsHandling: 'merge',
      replaceUrl: true,
    });
    this.page.set(1);
    this.nearError.set(null);
    this.load();
  }

  /** "about 12 mi" / "same ZIP" for a row of a radius search. */
  distanceOf(c: Candidate): string {
    return c.distanceMiles === null || c.distanceMiles === undefined ? '—' : distanceText(c.distanceMiles);
  }

  onLicensedInChange(event: Event): void {
    this.licensedIn.set((event.target as HTMLSelectElement).value);
    this.page.set(1);
    this.load();
  }

  onToggleTalentPool(event: Event): void {
    this.inTalentPoolOnly.set((event.target as HTMLInputElement).checked);
    this.page.set(1);
    this.load();
  }

  /** `app-paginator`'s (pageChange): jump to a page, bounds-checked against the server's own totalPages. */
  goToPage(page: number): void {
    if (page < 1 || page > this.totalPages() || page === this.page()) {
      return;
    }
    this.page.set(page);
    this.load();
  }

  /** `app-paginator`'s (pageSizeChange): a new size always restarts at page 1. */
  changePageSize(size: number): void {
    this.pageSize.set(size);
    this.page.set(1);
    this.load();
  }

  private load(): void {
    this.loading.set(true);
    this.loadError.set(false);

    const currentPage = this.page();

    const licensed = this.licensedIn();
    const bench = this.bench();
    const near = this.nearFilter();
    const request = near
      ? this.candidateService.list(this.search() || undefined, currentPage, this.pageSize(), this.inTalentPoolOnly(), licensed || undefined, bench ?? undefined, near)
      : bench
        ? this.candidateService.list(this.search() || undefined, currentPage, this.pageSize(), this.inTalentPoolOnly(), licensed || undefined, bench)
        : licensed
          ? this.candidateService.list(this.search() || undefined, currentPage, this.pageSize(), this.inTalentPoolOnly(), licensed)
          : this.candidateService.list(this.search() || undefined, currentPage, this.pageSize(), this.inTalentPoolOnly());
    request
      .pipe(
        catchError((err) => {
          const nearMessage = near ? nearSearchErrorMessage(err) : null;
          if (nearMessage) this.nearError.set(nearMessage);
          else this.loadError.set(true);
          return of<PaginatedResult<Candidate>>({
            items: [],
            totalItems: 0,
            pageNumber: currentPage,
            pageSize: this.pageSize(),
            totalPages: 0,
          });
        }),
      )
      .subscribe((result) => {
        this.candidates.set(result.items);
        this.totalItems.set(result.totalItems);
        this.totalPages.set(result.totalPages);
        this.loading.set(false);
      });
  }

  // --- Bulk select + "Tag" ---

  toggleSelect(id: string): void {
    this.selectedIds.update((ids) => {
      const next = new Set(ids);
      if (next.has(id)) {
        next.delete(id);
      } else {
        next.add(id);
      }
      return next;
    });
  }

  toggleSelectAllOnPage(event: Event): void {
    const checked = (event.target as HTMLInputElement).checked;
    this.selectedIds.update((ids) => {
      const next = new Set(ids);
      for (const c of this.candidates()) {
        if (checked) {
          next.add(c.id);
        } else {
          next.delete(c.id);
        }
      }
      return next;
    });
  }

  clearSelection(): void {
    this.selectedIds.set(new Set());
  }

  onTagInput(event: Event): void {
    this.tagInput.set((event.target as HTMLInputElement).value);
  }

  submitBulkTag(): void {
    const tag = this.tagInput().trim();
    const ids = [...this.selectedIds()];
    if (!tag || ids.length === 0 || this.overBulkCap() || this.tagging()) {
      return;
    }

    const names: Record<string, string> = {};
    for (const c of this.candidates()) {
      if (this.selectedIds().has(c.id)) {
        names[c.id] = `${c.firstName} ${c.lastName}`;
      }
    }
    this.bulkTagNames = names;

    this.tagging.set(true);
    this.bulkTagResults.set(null);

    this.candidateService.bulkTag(ids, tag).subscribe({
      next: (results) => {
        this.tagging.set(false);
        // Decision 5: partial success is never collapsed into a single toast — the results
        // list below shows every candidate's own outcome.
        this.bulkTagResults.set(results);
        this.tagInput.set('');
        this.selectedIds.set(new Set());
        // Refetch rather than optimistically merge the new tag in: simplest correct behavior,
        // matches how single-item CRUD screens elsewhere in this app already refetch after a
        // write, and avoids showing a tag on a row whose own bulk-tag result was actually a
        // per-item failure.
        this.load();
      },
      error: (err) => {
        this.tagging.set(false);
        this.toastService.error(
          extractServerErrorMessage(err, "Couldn't tag the selected candidates. Please try again."),
        );
      },
    });
  }

  bulkTagResultName(itemId: string): string {
    return this.bulkTagNames[itemId] ?? itemId;
  }

  dismissBulkTagResults(): void {
    this.bulkTagResults.set(null);
  }

  succeededCount(results: { succeeded: boolean }[]): number {
    return results.filter((r) => r.succeeded).length;
  }

  failedCount(results: { succeeded: boolean }[]): number {
    return results.filter((r) => !r.succeeded).length;
  }

  // --- CSV import dialog ---

  openImportDialog(): void {
    this.importFile.set(null);
    this.importResults.set(null);
    this.importRowCountWarning.set(null);
    this.showImportDialog.set(true);
  }

  closeImportDialog(): void {
    this.showImportDialog.set(false);
  }

  /** Backdrop click closes the dialog, but a click that bubbles up from inside the panel
   * (dropzone, remove button, Import...) must not: only a click directly on the overlay counts. */
  onImportOverlayClick(event: Event): void {
    if (event.target === event.currentTarget) {
      this.closeImportDialog();
    }
  }

  /** The dropzone emits the accepted .csv (its own type check already rejected anything else,
   * showing its message), or null when the file is removed or rejected. */
  onImportFileChange(file: File | null): void {
    this.importRowCountWarning.set(null);
    this.importResults.set(null);
    this.importFile.set(file);

    if (!file) {
      return;
    }

    file
      .text()
      .then((text) => {
        const rowCount =
          text.split(/\r\n|\r|\n/).filter((line) => line.trim().length > 0).length - 1;
        if (rowCount > CSV_IMPORT_MAX_ROWS) {
          this.importRowCountWarning.set(
            `This file looks like it has about ${rowCount} data rows, more than the ` +
              `${CSV_IMPORT_MAX_ROWS}-row limit per import. Split it into smaller files.`,
          );
        }
      })
      .catch(() => {
        // Best-effort only — if the file can't be read as text client-side (unlikely for a
        // .csv), fall back to letting the server's own row-count rejection surface as a 400
        // via extractServerErrorMessage on submit.
      });
  }

  submitImport(): void {
    const file = this.importFile();
    if (!file || this.importRowCountWarning() || this.importing()) {
      return;
    }

    this.importing.set(true);
    this.importResults.set(null);

    this.candidateService.importCsv(file).subscribe({
      next: (results) => {
        this.importing.set(false);
        this.importResults.set(results);
        // Only refresh the underlying list if something actually landed — an all-failed import
        // has nothing new for the current page/filter to show.
        if (results.some((r) => r.succeeded)) {
          this.page.set(1);
          this.load();
        }
      },
      error: (err) => {
        this.importing.set(false);
        this.toastService.error(
          extractServerErrorMessage(err, "Couldn't import this file. Please try again."),
        );
      },
    });
  }
}
