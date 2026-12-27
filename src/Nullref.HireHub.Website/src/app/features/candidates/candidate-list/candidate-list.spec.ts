import { HttpErrorResponse } from '@angular/common/http';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { NEVER, Observable, of, throwError } from 'rxjs';
import { BulkActionResult, CsvImportRowResult } from '../../../shared/models/bulk-action';
import { Candidate } from '../../../shared/models/candidate';
import { ToastService } from '../../../shared/notifications/toast.service';
import { PaginatedResult } from '../../../shared/models/ticket';
import { CandidateService } from '../../../shared/services/candidate.service';
import { ClientService } from '../../../shared/services/client.service';
import { CandidateListComponent } from './candidate-list';

const cand = (id: string, first = 'F' + id, last = 'L' + id): Candidate => ({
  id,
  firstName: first,
  lastName: last,
  tags: [],
  hasHomePoint: false,
});

const page = (items: Candidate[], over: Partial<PaginatedResult<Candidate>> = {}): PaginatedResult<Candidate> => ({
  items,
  totalItems: items.length,
  pageNumber: 1,
  pageSize: 25,
  totalPages: 1,
  ...over,
});

const inputEvent = (over: object) => ({ target: over }) as unknown as Event;

describe('CandidateListComponent', () => {
  const list = vi.fn<(...a: unknown[]) => Observable<PaginatedResult<Candidate>>>();
  const bulkTag = vi.fn<(ids: string[], tag: string) => Observable<BulkActionResult[]>>();
  const importCsv = vi.fn<(f: File) => Observable<CsvImportRowResult[]>>();
  const toastError = vi.fn();
  const toastSuccess = vi.fn();
  const toastInfo = vi.fn();

  let lastFixture: ComponentFixture<CandidateListComponent>;

  function create() {
    TestBed.configureTestingModule({
      imports: [CandidateListComponent],
      providers: [
        provideRouter([]),
        { provide: CandidateService, useValue: { list, bulkTag, importCsv } },
        { provide: ToastService, useValue: { error: toastError, success: toastSuccess, info: toastInfo } },
      ],
    });
    const fixture = TestBed.createComponent(CandidateListComponent);
    fixture.detectChanges();
    lastFixture = fixture;
    return fixture.componentInstance;
  }

  beforeEach(() => {
    list.mockReset().mockReturnValue(of(page([cand('1'), cand('2')])));
    bulkTag.mockReset();
    importCsv.mockReset();
    toastError.mockReset();
    toastSuccess.mockReset();
    toastInfo.mockReset();
  });

  afterEach(() => vi.useRealTimers());

  describe('loading', () => {
    it('loads the first page on construction', () => {
      const c = create();
      expect(list).toHaveBeenCalledWith(undefined, 1, 10, false);
      expect(c.candidates().length).toBe(2);
      expect(c.totalItems()).toBe(2);
      expect(c.loading()).toBe(false);
      expect(c.loadError()).toBe(false);
    });

    it('sets loadError and shows an empty list when loading fails', () => {
      list.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 500 })));
      const c = create();
      expect(c.loadError()).toBe(true);
      expect(c.candidates()).toEqual([]);
      expect(c.totalPages()).toBe(0);
      expect(c.loading()).toBe(false);
    });
  });

  describe('licensed in (Chunk 53c)', () => {
    const select = () => lastFixture.nativeElement.querySelector('select[aria-label="Licensed in"]') as HTMLSelectElement;

    it('offers every state and DC by name, starts on "Any state" and does not send the filter', () => {
      create();
      expect(select().options.length).toBe(52);
      expect(select().options[0].textContent?.trim()).toBe('Any state');
      expect(Array.from(select().options).map((o) => o.value)).toContain('OR');
      expect(list).toHaveBeenCalledWith(undefined, 1, 10, false);
    });

    it('sends the chosen state, restarts at page 1 and reloads; choosing "Any state" drops it again', () => {
      const c = create();
      list.mockClear();
      select().value = 'OR';
      select().dispatchEvent(new Event('change'));
      expect(c.licensedIn()).toBe('OR');
      expect(list).toHaveBeenCalledWith(undefined, 1, 10, false, 'OR');

      list.mockClear();
      select().value = '';
      select().dispatchEvent(new Event('change'));
      expect(list).toHaveBeenCalledWith(undefined, 1, 10, false);
    });

    it('is part of the CSV export filter', () => {
      const c = create();
      c.licensedIn.set('TX');
      expect(c.exportParams()['LicensedIn']).toBe('TX');
    });

    it('starts from ?licensedIn= (case-insensitive) and ignores anything that is not a state', async () => {
      TestBed.configureTestingModule({
        imports: [CandidateListComponent],
        providers: [provideRouter([]), { provide: CandidateService, useValue: { list, bulkTag, importCsv } }, { provide: ToastService, useValue: { error: toastError, success: toastSuccess, info: toastInfo } }],
      });
      await TestBed.inject(Router).navigateByUrl('/?licensedIn=or');
      let fixture = TestBed.createComponent(CandidateListComponent);
      fixture.detectChanges();
      expect(fixture.componentInstance.licensedIn()).toBe('OR');
      expect(list).toHaveBeenCalledWith(undefined, 1, 10, false, 'OR');
      fixture.destroy();

      await TestBed.inject(Router).navigateByUrl('/?licensedIn=ZZ');
      fixture = TestBed.createComponent(CandidateListComponent);
      fixture.detectChanges();
      expect(fixture.componentInstance.licensedIn()).toBe('');
    });

  describe('bench filter from the query string (Chunk 66a)', () => {
    const configure = () =>
      TestBed.configureTestingModule({
        imports: [CandidateListComponent],
        providers: [provideRouter([]), { provide: CandidateService, useValue: { list, bulkTag, importCsv } }, { provide: ToastService, useValue: { error: toastError, success: toastSuccess, info: toastInfo } }],
      });

    it('reads availableWithinDays, specialty and benchState, passes them to the service and the CSV export, and says so in words', async () => {
      configure();
      await TestBed.inject(Router).navigateByUrl('/?availableWithinDays=30&specialty=ICU&benchState=tx');
      const fixture = TestBed.createComponent(CandidateListComponent);
      fixture.detectChanges();
      await fixture.whenStable();
      const c = fixture.componentInstance;

      expect(list).toHaveBeenCalledWith(undefined, 1, 10, false, undefined, { availableWithinDays: 30, specialty: 'ICU', benchState: 'TX' });
      expect(c.exportParams()).toMatchObject({ AvailableWithinDays: 30, Specialty: 'ICU', BenchState: 'TX' });
      const banner = (fixture.nativeElement as HTMLElement).querySelector('[data-testid="candidates-bench-banner"]');
      expect(banner?.textContent).toContain('Free to start within 30 days \u00b7 ICU \u00b7 TX');
    });

    it('describes No specialty and Unknown state in words, and "Show all candidates" removes the filter and reloads', async () => {
      configure();
      await TestBed.inject(Router).navigateByUrl('/?availableWithinDays=14&specialty=~none~&benchState=unknown');
      const fixture = TestBed.createComponent(CandidateListComponent);
      fixture.detectChanges();
      await fixture.whenStable();
      const root = fixture.nativeElement as HTMLElement;
      expect(root.querySelector('[data-testid="candidates-bench-banner"]')?.textContent).toContain('Free to start within 14 days \u00b7 no specialty \u00b7 no valid licence state');

      list.mockClear();
      (root.querySelector('[data-testid="candidates-bench-clear"]') as HTMLButtonElement).click();
      fixture.detectChanges();
      await fixture.whenStable();

      expect(root.querySelector('[data-testid="candidates-bench-banner"]')).toBeNull();
      expect(list).toHaveBeenCalledWith(undefined, 1, 10, false);
      expect(fixture.componentInstance.exportParams()['AvailableWithinDays']).toBeUndefined();
    });

    it('drops the whole filter when the day count is missing or out of range, and a bad state', async () => {
      configure();
      await TestBed.inject(Router).navigateByUrl('/?specialty=ICU&benchState=TX');
      let fixture = TestBed.createComponent(CandidateListComponent);
      fixture.detectChanges();
      expect(fixture.componentInstance.bench()).toBeNull();
      fixture.destroy();

      await TestBed.inject(Router).navigateByUrl('/?availableWithinDays=181&specialty=ICU');
      fixture = TestBed.createComponent(CandidateListComponent);
      fixture.detectChanges();
      expect(fixture.componentInstance.bench()).toBeNull();
      fixture.destroy();

      await TestBed.inject(Router).navigateByUrl('/?availableWithinDays=30&benchState=ZZ');
      fixture = TestBed.createComponent(CandidateListComponent);
      fixture.detectChanges();
      expect(fixture.componentInstance.bench()).toEqual({ availableWithinDays: 30, specialty: null, benchState: null });
    });
  });
  });

  describe('search', () => {
    it('debounces input by 300ms, resets to page 1 and skips repeated terms', () => {
      vi.useFakeTimers();
      const c = create();
      list.mockClear();
      c.onSearchInput(inputEvent({ value: 'al' }));
      c.onSearchInput(inputEvent({ value: 'alice' }));
      vi.advanceTimersByTime(299);
      expect(list).not.toHaveBeenCalled();
      vi.advanceTimersByTime(1);
      expect(list).toHaveBeenCalledTimes(1);
      expect(list).toHaveBeenCalledWith('alice', 1, 10, false);
      expect(c.search()).toBe('alice');

      c.onSearchInput(inputEvent({ value: 'alice' }));
      vi.advanceTimersByTime(500);
      expect(list).toHaveBeenCalledTimes(1);
    });

    it('sends no search term once the box is cleared', () => {
      vi.useFakeTimers();
      const c = create();
      c.onSearchInput(inputEvent({ value: 'x' }));
      vi.advanceTimersByTime(300);
      list.mockClear();
      c.onSearchInput(inputEvent({ value: '' }));
      vi.advanceTimersByTime(300);
      expect(list).toHaveBeenCalledWith(undefined, 1, 10, false);
    });
  });

  describe('filters and paging', () => {
    it('toggling talent pool reloads from page 1 with the flag', () => {
      list.mockReturnValue(of(page([cand('1')], { totalPages: 3 })));
      const c = create();
      c.goToPage(c.page() + 1);
      list.mockClear();
      c.onToggleTalentPool(inputEvent({ checked: true }));
      expect(c.page()).toBe(1);
      expect(list).toHaveBeenCalledWith(undefined, 1, 10, true);
    });

    it('goToPage stays within bounds', () => {
      list.mockReturnValue(of(page([cand('1')], { totalPages: 2 })));
      const c = create();
      list.mockClear();
      c.goToPage(c.page() - 1);
      expect(list).not.toHaveBeenCalled();
      c.goToPage(c.page() + 1);
      expect(c.page()).toBe(2);
      expect(list).toHaveBeenLastCalledWith(undefined, 2, 10, false);
      list.mockClear();
      c.goToPage(c.page() + 1);
      expect(c.page()).toBe(2);
      expect(list).not.toHaveBeenCalled();
      c.goToPage(c.page() - 1);
      expect(c.page()).toBe(1);
    });
  });

  describe('page size', () => {
    it('starts at 10 per page', () => {
      const c = create();
      expect(c.pageSize()).toBe(10);
    });

    it('changePageSize reloads from page 1 with the new size', () => {
      list.mockReturnValue(of(page([cand('1')], { totalPages: 3 })));
      const c = create();
      c.goToPage(3);
      expect(c.page()).toBe(3);
      list.mockClear();
      c.changePageSize(100);
      expect(c.pageSize()).toBe(100);
      expect(c.page()).toBe(1);
      expect(list).toHaveBeenCalledWith(undefined, 1, 100, false);
    });
  });

  describe('selection', () => {
    it('toggleSelect adds and removes ids', () => {
      const c = create();
      c.toggleSelect('1');
      expect(c.selectedCount()).toBe(1);
      c.toggleSelect('1');
      expect(c.selectedCount()).toBe(0);
    });

    it('offers Add to hotlist for the selected candidates and clears the selection when the dialog finishes (Chunk 59b)', () => {
      const c = create();
      const el = lastFixture.nativeElement as HTMLElement;
      expect(el.querySelector('[data-testid="candidates-add-hotlist"]')).toBeNull();

      c.toggleSelect('1');
      c.toggleSelect('2');
      lastFixture.detectChanges();
      expect(el.querySelector('[data-testid="candidates-add-hotlist"]')).not.toBeNull();
      expect(c.selectedIdList()).toEqual(['1', '2']);

      c.hotlistDialogOpen.set(true);
      lastFixture.detectChanges();
      expect(el.querySelector('app-add-to-hotlist-dialog')).not.toBeNull();

      c.hotlistDone();
      expect(c.hotlistDialogOpen()).toBe(false);
      expect(c.selectedCount()).toBe(0);
    });

    it('select-all on page selects and deselects every visible row', () => {
      const c = create();
      c.toggleSelectAllOnPage(inputEvent({ checked: true }));
      expect(c.allOnPageSelected()).toBe(true);
      expect(c.selectedCount()).toBe(2);
      c.toggleSelectAllOnPage(inputEvent({ checked: false }));
      expect(c.selectedCount()).toBe(0);
      expect(c.allOnPageSelected()).toBe(false);
    });

    it('allOnPageSelected is false for an empty page', () => {
      list.mockReturnValue(of(page([])));
      expect(create().allOnPageSelected()).toBe(false);
    });

    it('overBulkCap flips once more than 200 are selected', () => {
      const c = create();
      c.selectedIds.set(new Set(Array.from({ length: 200 }, (_, i) => String(i))));
      expect(c.overBulkCap()).toBe(false);
      c.selectedIds.set(new Set(Array.from({ length: 201 }, (_, i) => String(i))));
      expect(c.overBulkCap()).toBe(true);
    });

    it('clearSelection empties the selection', () => {
      const c = create();
      c.toggleSelect('1');
      c.clearSelection();
      expect(c.selectedCount()).toBe(0);
    });
  });

  describe('bulk tag', () => {
    it('does nothing without a tag, without a selection, or over the cap', () => {
      const c = create();
      c.toggleSelect('1');
      c.submitBulkTag();
      c.clearSelection();
      c.onTagInput(inputEvent({ value: 'vip' }));
      c.submitBulkTag();
      c.selectedIds.set(new Set(Array.from({ length: 201 }, (_, i) => String(i))));
      c.submitBulkTag();
      expect(bulkTag).not.toHaveBeenCalled();
    });

    it('trims the tag, records results, clears input/selection and refetches', () => {
      bulkTag.mockReturnValue(
        of([
          { itemId: '1', succeeded: true },
          { itemId: '2', succeeded: false, error: 'nope' },
        ]),
      );
      const c = create();
      c.toggleSelect('1');
      c.toggleSelect('2');
      c.onTagInput(inputEvent({ value: '  vip  ' }));
      list.mockClear();
      c.submitBulkTag();
      expect(bulkTag).toHaveBeenCalledWith(['1', '2'], 'vip');
      expect(c.bulkTagResults()?.length).toBe(2);
      expect(c.succeededCount(c.bulkTagResults()!)).toBe(1);
      expect(c.failedCount(c.bulkTagResults()!)).toBe(1);
      expect(c.tagInput()).toBe('');
      expect(c.selectedCount()).toBe(0);
      expect(c.tagging()).toBe(false);
      expect(list).toHaveBeenCalledTimes(1);
      expect(c.bulkTagResultName('1')).toBe('F1 L1');
      expect(c.bulkTagResultName('unknown')).toBe('unknown');
      c.dismissBulkTagResults();
      expect(c.bulkTagResults()).toBeNull();
    });

    it('toasts the server message and keeps the selection on failure', () => {
      bulkTag.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 400, error: { message: 'Too many' } })));
      const c = create();
      c.toggleSelect('1');
      c.onTagInput(inputEvent({ value: 'vip' }));
      c.submitBulkTag();
      expect(toastError).toHaveBeenCalledWith('Too many');
      expect(c.tagging()).toBe(false);
      expect(c.selectedCount()).toBe(1);
      expect(c.tagInput()).toBe('vip');
    });
  });

  describe('CSV import', () => {
    const csvFile = (text: string, name = 'people.csv') =>
      ({ name, size: text.length, text: () => Promise.resolve(text) }) as unknown as File;
    const flush = () => new Promise<void>((r) => setTimeout(r));

    it('openImportDialog resets state and shows the dialog', () => {
      const c = create();
      c.importResults.set([{ rowNumber: 1, succeeded: true }]);
      c.openImportDialog();
      expect(c.showImportDialog()).toBe(true);
      expect(c.importResults()).toBeNull();
      expect(c.importFile()).toBeNull();
      c.closeImportDialog();
      expect(c.showImportDialog()).toBe(false);
    });

    it('accepts a file within the row limit', async () => {
      const c = create();
      c.onImportFileChange(csvFile('h\n' + 'r\n'.repeat(500)));
      await flush();
      expect(c.importFile()).not.toBeNull();
      expect(c.importRowCountWarning()).toBeNull();
    });

    it('warns when the file has more than 500 data rows, ignoring blank lines', async () => {
      const c = create();
      c.onImportFileChange(csvFile('h\r\n' + 'r\r\n'.repeat(501) + '\r\n\r\n'));
      await flush();
      expect(c.importRowCountWarning()).toContain('about 501 data rows');
    });

    it('clears the file when the selection is emptied', () => {
      const c = create();
      c.onImportFileChange(null);
      expect(c.importFile()).toBeNull();
    });

    it('does not submit without a file, with a warning, or while importing', () => {
      const c = create();
      c.submitImport();
      c.importFile.set(csvFile('h\nr'));
      c.importRowCountWarning.set('too big');
      c.submitImport();
      c.importRowCountWarning.set(null);
      c.importing.set(true);
      c.submitImport();
      expect(importCsv).not.toHaveBeenCalled();
    });

    it('stores results and refreshes from page 1 when something succeeded', () => {
      importCsv.mockReturnValue(of([{ rowNumber: 1, succeeded: true }, { rowNumber: 2, succeeded: false, error: 'bad' }]));
      list.mockReturnValue(of(page([cand('1')], { totalPages: 3 })));
      const c = create();
      c.goToPage(c.page() + 1);
      c.importFile.set(csvFile('h\nr'));
      list.mockClear();
      c.submitImport();
      expect(c.importResults()?.length).toBe(2);
      expect(c.importing()).toBe(false);
      expect(c.page()).toBe(1);
      expect(list).toHaveBeenCalledTimes(1);
    });

    it('does not refetch when every row failed', () => {
      importCsv.mockReturnValue(of([{ rowNumber: 1, succeeded: false, error: 'bad' }]));
      const c = create();
      c.importFile.set(csvFile('h\nr'));
      list.mockClear();
      c.submitImport();
      expect(list).not.toHaveBeenCalled();
      expect(c.importResults()?.length).toBe(1);
    });

    it('toasts on upload failure', () => {
      importCsv.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 500 })));
      const c = create();
      c.importFile.set(csvFile('h\nr'));
      c.submitImport();
      expect(toastError).toHaveBeenCalledWith("Couldn't import this file. Please try again.");
      expect(c.importing()).toBe(false);
    });
  });

  describe('CSV import dropzone (shared app-file-dropzone; internals are covered by its own spec)', () => {
    const csvFile = (name = 'people.csv', size = 2048) =>
      ({ name, size, type: '', text: () => Promise.resolve('h\nr') }) as unknown as File;
    const dropEvent = (files: File[]) =>
      Object.assign(new Event('drop', { bubbles: true, cancelable: true }), { dataTransfer: { files } });
    const el = () => lastFixture.nativeElement as HTMLElement;
    const zone = () => el().querySelector('.dropzone') as HTMLElement;

    function openDialog() {
      const c = create();
      c.openImportDialog();
      lastFixture.detectChanges();
      return c;
    }

    it('renders the dropzone configured for CSV, with no file card yet', () => {
      openDialog();
      expect(zone().getAttribute('aria-label')).toContain('CSV');
      expect(zone().textContent).toContain('Drag and drop your CSV here, or browse');
      expect(zone().textContent).toContain('.csv files only');
      const input = el().querySelector('input[type="file"]') as HTMLInputElement;
      expect(input.hidden).toBe(true);
      expect(input.accept).toContain('.csv');
      expect(el().querySelector('[data-testid="dropzone-file"]')).toBeNull();
    });

    it('accepts a dropped .csv, showing its name and size, and enables Import', () => {
      const c = openDialog();
      zone().dispatchEvent(dropEvent([csvFile('candidates.CSV', 2048)]));
      lastFixture.detectChanges();
      expect(c.importFile()?.name).toBe('candidates.CSV');
      const card = el().querySelector('[data-testid="dropzone-file"]') as HTMLElement;
      expect(card.textContent).toContain('candidates.CSV');
      expect(card.textContent).toContain('2.0 KB');
      expect(el().querySelector('.dropzone')).toBeNull();
    });

    it('rejects a dropped non-csv file with the CSV-specific message', () => {
      const c = openDialog();
      zone().dispatchEvent(dropEvent([csvFile('cv.pdf')]));
      lastFixture.detectChanges();
      expect(c.importFile()).toBeNull();
      expect(el().querySelector('[role="alert"]')?.textContent).toContain('Only .csv files can be imported.');
    });

    it('removing the file clears import state and brings the dropzone back', () => {
      const c = openDialog();
      zone().dispatchEvent(dropEvent([csvFile()]));
      lastFixture.detectChanges();
      c.importResults.set([{ rowNumber: 1, succeeded: true }]);
      (el().querySelector('[data-testid="dropzone-file"] button') as HTMLButtonElement).click();
      lastFixture.detectChanges();
      expect(c.importFile()).toBeNull();
      expect(c.importResults()).toBeNull();
      expect(el().querySelector('.dropzone')).not.toBeNull();
    });

    it('locks the remove button while importing', () => {
      const c = openDialog();
      zone().dispatchEvent(dropEvent([csvFile()]));
      c.importing.set(true);
      lastFixture.detectChanges();
      expect((el().querySelector('[data-testid="dropzone-file"] button') as HTMLButtonElement).disabled).toBe(true);
    });

    it('a click inside the panel does not close the dialog, a click on the backdrop does', () => {
      const c = openDialog();
      (el().querySelector('.import-dialog__title') as HTMLElement).click();
      expect(c.showImportDialog()).toBe(true);
      (el().querySelector('.import-dialog__overlay') as HTMLElement).click();
      expect(c.showImportDialog()).toBe(false);
    });
  });

  describe('CSV export (Chunk 59c)', () => {
    const button = () => (lastFixture.nativeElement as HTMLElement).querySelector('app-export-csv-button');

    it('asks the server for every candidate matching the current search, talent-pool and licensed-in filters', () => {
      const c = create();
      c.search.set(' ann ');
      c.inTalentPoolOnly.set(true);
      c.licensedIn.set('TX');
      expect(c.exportParams()).toEqual({ Search: 'ann', InTalentPoolOnly: true, LicensedIn: 'TX' });
    });

    it('sends nothing for a filter that is not set', () => {
      const c = create();
      expect(c.exportParams()).toEqual({ Search: '', InTalentPoolOnly: false, LicensedIn: '' });
    });

    it('shows the export button, named for what it exports', () => {
      create();
      lastFixture.detectChanges();
      expect(button()).not.toBeNull();
      expect((button() as HTMLElement).textContent).toMatch(/Export\s+CSV/);
      expect((button() as HTMLElement).textContent).toContain('the candidates list');
    });

    it('disables the button when nothing matches', () => {
      list.mockReturnValue(of(page([])));
      create();
      lastFixture.detectChanges();
      expect((button()?.querySelector('button') as HTMLButtonElement).disabled).toBe(true);
    });
  });

  it('shows a skeleton table (not the empty state) while loading', () => {
    list.mockReturnValue(NEVER);
    create();
    const el = lastFixture.nativeElement as HTMLElement;
    expect(el.querySelector('app-skeleton-table[aria-busy="true"]')).not.toBeNull();
    expect(el.textContent).not.toContain('No candidates found.');
  });
  describe('Near filter (Chunk 68c)', () => {
    const FACILITY_ID = '11111111-2222-3333-4444-555555555555';
    const FACILITIES = [{ id: FACILITY_ID, clientId: 'c1', clientName: 'Cedar Grove', name: 'Riverside', isActive: true, clientIsActive: true, hasPoint: true }];
    const q = (testid: string) => lastFixture.nativeElement.querySelector(`[data-testid="${testid}"]`) as HTMLElement | null;
    const rows = (over: Partial<Candidate>[] = [{ distanceMiles: 12 }, { distanceMiles: 0 }]) => page(over.map((o, i) => ({ ...cand(String(i + 1)), ...o })));

    async function createAt(url: string) {
      TestBed.configureTestingModule({
        imports: [CandidateListComponent],
        providers: [
          provideRouter([]),
          { provide: CandidateService, useValue: { list, bulkTag, importCsv } },
          { provide: ClientService, useValue: { allFacilities: () => of(FACILITIES) } },
          { provide: ToastService, useValue: { error: toastError, success: toastSuccess, info: toastInfo } },
        ],
      });
      await TestBed.inject(Router).navigateByUrl(url);
      lastFixture = TestBed.createComponent(CandidateListComponent);
      lastFixture.detectChanges();
      return lastFixture.componentInstance;
    }

    const choose = (selector: string, value: string) => {
      const el = lastFixture.nativeElement.querySelector(selector) as HTMLSelectElement;
      el.value = value;
      el.dispatchEvent(new Event('change'));
      lastFixture.detectChanges();
    };

    it('is off by default: no Near controls beyond the mode, no Distance column, nothing sent', async () => {
      const c = await createAt('/');
      expect(c.nearFilter()).toBeNull();
      expect(q('near-filter')).not.toBeNull();
      expect(q('near-radius')).toBeNull();
      expect(q('near-distance-head')).toBeNull();
      expect(list).toHaveBeenCalledWith(undefined, 1, 10, false);
      expect(c.exportParams()['WithinMiles']).toBeUndefined();
    });

    it('starts from ?nearFacilityId=&withinMiles=, passes them on and to the CSV export, and shows the Distance column', async () => {
      list.mockReturnValue(of(rows()));
      const c = await createAt(`/?nearFacilityId=${FACILITY_ID}&withinMiles=100`);
      expect(c.nearMode()).toBe('facility');
      expect(list).toHaveBeenCalledWith(undefined, 1, 10, false, undefined, undefined, { nearFacilityId: FACILITY_ID, withinMiles: 100 });
      expect(c.exportParams()).toMatchObject({ NearFacilityId: FACILITY_ID, WithinMiles: 100 });
      expect(q('near-distance-head')?.textContent).toContain('Distance');
      expect(Array.from(lastFixture.nativeElement.querySelectorAll('[data-testid="near-distance"]')).map((e) => (e as HTMLElement).textContent?.trim())).toEqual(['about 12 mi', 'same ZIP']);
      expect(q('near-facility')).not.toBeNull();
    });

    it('starts from ?nearZip= with the default 50 miles when withinMiles is missing or invalid', async () => {
      list.mockReturnValue(of(rows()));
      const c = await createAt('/?nearZip=97201&withinMiles=9999');
      expect(c.nearMode()).toBe('zip');
      expect(c.withinMiles()).toBe(50);
      expect(list).toHaveBeenCalledWith(undefined, 1, 10, false, undefined, undefined, { nearZip: '97201', withinMiles: 50 });
    });

    it('ignores a malformed facility id or ZIP in the query string', async () => {
      const c = await createAt('/?nearFacilityId=nope&nearZip=12');
      expect(c.nearMode()).toBe('off');
      expect(c.nearFilter()).toBeNull();
    });

    it('applies a typed ZIP on Search, keeps the radius, goes back to page 1 and carries the note', async () => {
      list.mockReturnValue(of(rows()));
      const c = await createAt('/');
      choose('[data-testid="near-mode"]', 'zip');
      expect(list).toHaveBeenCalledTimes(2);
      const input = q('near-zip') as HTMLInputElement;
      input.value = '97201';
      input.dispatchEvent(new Event('input'));
      (q('near-zip-apply')?.querySelector('button') as HTMLButtonElement).click();
      expect(list).toHaveBeenLastCalledWith(undefined, 1, 10, false, undefined, undefined, { nearZip: '97201', withinMiles: 50 });
      expect(c.nearFilter()).toEqual({ nearZip: '97201', withinMiles: 50 });
      lastFixture.detectChanges();
      expect(q('near-filter')?.textContent).toContain('Candidates without a recognised home ZIP are not included.');
    });

    it('explains a malformed ZIP instead of sending it', async () => {
      const c = await createAt('/');
      choose('[data-testid="near-mode"]', 'zip');
      list.mockClear();
      const input = q('near-zip') as HTMLInputElement;
      input.value = '9720';
      input.dispatchEvent(new Event('input'));
      c.applyNearZip();
      lastFixture.detectChanges();
      expect(list).not.toHaveBeenCalled();
      expect(q('near-error')?.textContent).toContain('5-digit ZIP');
    });

    it('offers 10/25/50/100/250 and a free 1-500 box, rejecting anything else', async () => {
      list.mockReturnValue(of(rows()));
      const c = await createAt('/?nearZip=97201');
      const radius = q('near-radius') as HTMLSelectElement;
      expect(Array.from(radius.options).map((o) => o.value)).toEqual(['10', '25', '50', '100', '250', 'other']);
      choose('[data-testid="near-radius"]', '25');
      expect(list).toHaveBeenLastCalledWith(undefined, 1, 10, false, undefined, undefined, { nearZip: '97201', withinMiles: 25 });
      choose('[data-testid="near-radius"]', 'other');
      const custom = q('near-radius-custom') as HTMLInputElement;
      list.mockClear();
      custom.value = '600';
      custom.dispatchEvent(new Event('change'));
      lastFixture.detectChanges();
      expect(list).not.toHaveBeenCalled();
      expect(q('near-error')?.textContent).toContain('1 to 500');
      custom.value = '75';
      custom.dispatchEvent(new Event('change'));
      expect(c.withinMiles()).toBe(75);
      expect(list).toHaveBeenLastCalledWith(undefined, 1, 10, false, undefined, undefined, { nearZip: '97201', withinMiles: 75 });
    });

    it('puts the choice in the URL and takes it out again on Clear', async () => {
      list.mockReturnValue(of(rows()));
      const c = await createAt('/?nearZip=97201&withinMiles=25');
      const nav = vi.spyOn(TestBed.inject(Router), 'navigate');
      c.clearNear();
      expect(nav).toHaveBeenCalledWith([], expect.objectContaining({ queryParams: { nearFacilityId: null, nearZip: null, withinMiles: null } }));
      expect(c.nearFilter()).toBeNull();
      lastFixture.detectChanges();
      expect(q('near-distance-head')).toBeNull();
    });

    it.each([
      [404, 'facility_not_found', 'no longer exists'],
      [422, 'facility_zip_unknown', 'no ZIP we can place'],
      [422, 'zip_not_recognised', 'not one we can place'],
    ])('words the %s %s answer in the filter, not as a list failure', async (status, code, text) => {
      list.mockReturnValue(throwError(() => new HttpErrorResponse({ status, error: { code } })));
      const c = await createAt('/?nearZip=99999');
      lastFixture.detectChanges();
      expect(q('near-error')?.textContent).toContain(text);
      expect(c.loadError()).toBe(false);
    });

    it('still shows the generic failure for any other error', async () => {
      list.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 500 })));
      const c = await createAt('/?nearZip=97201');
      expect(c.loadError()).toBe(true);
      expect(c.nearError()).toBeNull();
    });
  });
});
