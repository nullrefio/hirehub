import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Subject, of, throwError } from 'rxjs';
import { FileCompletenessReportModel } from '../../../../api/models/file-completeness-report-model';
import { AnalyticsService } from '../../../../api/services/analytics.service';
import { CredentialTypeService } from '../../../../api/services/credential-type.service';
import { Permission } from '../../../../core/auth/auth.models';
import { AuthService } from '../../../../core/auth/auth.service';
import { CsvExportService } from '../../../../shared/services/csv-export.service';
import { HelpPreferencesService } from '../../../../shared/tours/help-preferences.service';
import { fileCompletenessReport } from '../owner-fixtures';
import { FileCompletenessCardComponent } from './file-completeness-card';

describe('FileCompletenessCardComponent (Chunk 70)', () => {
  let fixture: ComponentFixture<FileCompletenessCardComponent>;
  let get: ReturnType<typeof vi.fn>;
  let download: ReturnType<typeof vi.fn>;
  let manage = false;
  const el = () => fixture.nativeElement as HTMLElement;
  const q = (id: string) => el().querySelector(`[data-testid="${id}"]`) as HTMLElement | null;
  const qa = (id: string) => Array.from(el().querySelectorAll(`[data-testid="${id}"]`)) as HTMLElement[];
  const csvButtons = () => Array.from(el().querySelectorAll('app-export-csv-button button')) as HTMLButtonElement[];

  function create() {
    TestBed.configureTestingModule({
      imports: [FileCompletenessCardComponent],
      providers: [
        provideRouter([]),
        { provide: HelpPreferencesService, useValue: { hintsEnabled: signal(true) } },
        { provide: AnalyticsService, useValue: { apiV1AnalyticsFileCompletenessGet: get } },
        { provide: CredentialTypeService, useValue: { apiV1CredentialTypesGet: () => of({ items: [] }), apiV1CredentialTypesPost: vi.fn(), apiV1CredentialTypesIdRolePut: vi.fn() } },
        { provide: AuthService, useValue: { hasPermission: (p: Permission) => manage && p === Permission.ManageCompanySettings } },
        { provide: CsvExportService, useValue: { download } },
      ],
    });
    fixture = TestBed.createComponent(FileCompletenessCardComponent);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  beforeEach(() => {
    manage = false;
    get = vi.fn(() => of(fileCompletenessReport()));
    download = vi.fn(() => of('file.csv'));
  });

  it('loads itself without a month and shows the sentence, the tiles and the always-present table', () => {
    const c = create();
    expect(get).toHaveBeenCalledWith({});
    expect(c.month()).toBe('2026-09');
    expect(q('owner-file-summary')?.textContent).toContain('41 of 47 travel files (87%) and 18 of 21 per diem files (86%)');
    expect(q('owner-file-tile-Travel')?.textContent).toContain('87%');
    expect(q('owner-file-tile-Travel')?.textContent).toContain('41 of 47 placements');
    expect(q('owner-file-tile-PerDiem')?.textContent).toContain('86%');
    expect(el().querySelector('app-file-completeness-chart')).not.toBeNull();
    expect(qa('owner-file-row')).toHaveLength(12);
    expect(q('owner-file-table-wrap')?.hasAttribute('hidden')).toBe(true);
    expect(q('owner-file-chart-wrap')?.hasAttribute('hidden')).toBe(false);
  });

  it('toggles between the chart and the table without removing either', () => {
    create();
    q('owner-file-view-table')!.click();
    fixture.detectChanges();
    expect(q('owner-file-view-table')?.getAttribute('aria-pressed')).toBe('true');
    expect(q('owner-file-table-wrap')?.hasAttribute('hidden')).toBe(false);
    expect(q('owner-file-chart-wrap')?.hasAttribute('hidden')).toBe(true);
    expect(el().querySelector('app-file-completeness-chart')).not.toBeNull();
  });

  it('labels the tiles with the measure IDs only when the server sent them', () => {
    create();
    expect(el().textContent).not.toContain('HCSS-');
    TestBed.resetTestingModule();
    const on = fileCompletenessReport({ showMeasureIds: true });
    on.strata[0].measureId = 'HCSS-6';
    on.strata[1].measureId = 'HCSS-7';
    get = vi.fn(() => of(on));
    create();
    expect(q('owner-file-tile-Travel')?.textContent).toContain('HCSS-7 Travel');
    expect(q('owner-file-tile-PerDiem')?.textContent).toContain('HCSS-6 Per diem');
  });

  it('shows <5 for a withheld stratum', () => {
    const r = fileCompletenessReport();
    r.strata[1] = { ...r.strata[1], isSuppressed: true, numerator: null, rate: null, denominator: 3 };
    get = vi.fn(() => of(r));
    create();
    expect(q('owner-file-tile-Travel')?.textContent).toContain('<5');
    expect(q('owner-file-tile-Travel')?.textContent).not.toContain('0%');
  });

  it('lists the incomplete files with links and each gap in words', () => {
    create();
    const rows = qa('owner-file-file-row');
    expect(rows).toHaveLength(2);
    expect(rows[0].textContent).toContain('Maria Santos');
    expect(rows[0].textContent).toContain('Background check — missing');
    expect(rows[0].querySelector('a')?.getAttribute('href')).toBe('/tickets/t1');
    expect(rows[1].textContent).toContain('BLS — lapsed during the month');
  });

  it('shows no list and no list CSV without the right to see the files', () => {
    get = vi.fn(() => of(fileCompletenessReport({ canViewFiles: false, incompleteFiles: [] })));
    create();
    expect(q('owner-file-files')).toBeNull();
    expect(csvButtons()).toHaveLength(1);
  });

  it('says every counted file was complete when the list is empty', () => {
    get = vi.fn(() => of(fileCompletenessReport({ incompleteFiles: [] })));
    create();
    expect(q('owner-file-files-empty')?.textContent).toContain('Every counted file was complete in September 2026');
  });

  it('downloads both CSVs for the month on screen', () => {
    create();
    const buttons = csvButtons();
    expect(buttons).toHaveLength(2);
    buttons[0].click();
    expect(download).toHaveBeenLastCalledWith('/analytics/export', { Report: 'file-completeness', From: '2026-09-01' }, 'file-completeness');
    buttons[1].click();
    expect(download).toHaveBeenLastCalledWith('/analytics/export', { Report: 'incomplete-files', From: '2026-09-01' }, 'incomplete-files');
  });

  it('discloses the unclassified placements, the clinical assumption and the confidential tickets in words', () => {
    get = vi.fn(() => of(fileCompletenessReport({ unclassified: { count: 3, employmentTypes: ['Permanent (3)'] }, excludesConfidential: true })));
    create();
    const notes = qa('owner-file-note').map((n) => n.textContent);
    expect(notes[0]).toContain("3 placements have an employment type we can't classify: Permanent (3).");
    expect(notes[1]).toContain('clinical and in the US');
    expect(notes[2]).toContain('confidential');
  });

  it('asks for the chosen month and marks the current month "so far"', () => {
    const c = create();
    get.mockReturnValue(of(fileCompletenessReport({ month: '2026-08-01', isMonthComplete: false })));
    c.setMonth('2026-08');
    fixture.detectChanges();
    expect(get).toHaveBeenLastCalledWith({ month: '2026-08' });
    expect(c.month()).toBe('2026-08');
    expect(q('owner-file-partial')?.textContent).toContain('so far');
  });

  it('refuses a future month without calling the server', () => {
    const c = create();
    get.mockClear();
    c.setMonth('2999-01');
    fixture.detectChanges();
    expect(get).not.toHaveBeenCalled();
    expect(c.month()).toBe('2026-09');
    expect(q('owner-file-month-error')?.textContent).toContain('has not started');
    c.setMonth('2026-08');
    fixture.detectChanges();
    expect(q('owner-file-month-error')).toBeNull();
  });

  it('offers only this month and earlier in the picker', () => {
    create();
    const values = Array.from((q('owner-file-month') as HTMLSelectElement).options).map((o) => o.value);
    expect(values.length).toBeGreaterThanOrEqual(24);
    expect(values).toEqual([...values].sort().reverse());
    const now = new Date();
    expect(values[0]).toBe(`${now.getFullYear()}-${String(now.getMonth() + 1).padStart(2, '0')}`);
  });

  it('ignores a slow answer to an earlier request', () => {
    const first = new Subject<FileCompletenessReportModel>();
    const second = new Subject<FileCompletenessReportModel>();
    get = vi.fn().mockReturnValueOnce(first).mockReturnValueOnce(second);
    const c = create();
    c.setMonth('2026-08');
    second.next(fileCompletenessReport({ month: '2026-08-01' }));
    first.next(fileCompletenessReport({ month: '2026-03-01' }));
    fixture.detectChanges();
    expect(c.report()?.month).toBe('2026-08-01');
    expect(c.month()).toBe('2026-08');
  });

  it('shows an error with a retry', () => {
    get = vi.fn().mockReturnValueOnce(throwError(() => ({ status: 500 }))).mockReturnValue(of(fileCompletenessReport()));
    create();
    expect(q('owner-file-error')?.textContent).toContain('could not be loaded');
    q('owner-file-retry')!.click();
    fixture.detectChanges();
    expect(q('owner-file-error')).toBeNull();
    expect(q('owner-file-summary')).not.toBeNull();
  });

  describe('setup', () => {
    it('shows the setup panel only to someone who manages company settings, open when a role is empty', () => {
      manage = true;
      get = vi.fn(() => of(fileCompletenessReport({ backgroundCheckTypeNames: [] })));
      create();
      const panel = el().querySelector('app-file-completeness-setup details') as HTMLDetailsElement;
      expect(panel).not.toBeNull();
      expect(panel.open).toBe(true);
      expect(q('owner-file-banner-background')).toBeNull();
    });

    it('keeps the setup panel closed when both roles have a type', () => {
      manage = true;
      create();
      expect((el().querySelector('app-file-completeness-setup details') as HTMLDetailsElement).open).toBe(false);
    });

    it('shows everyone else a banner instead, and no panel', () => {
      get = vi.fn(() => of(fileCompletenessReport({ backgroundCheckTypeNames: [] })));
      create();
      expect(el().querySelector('app-file-completeness-setup')).toBeNull();
      expect(q('owner-file-banner-background')?.textContent).toContain('No document type is set up as a background check yet; ask an admin.');
      expect(q('owner-file-banner-competency')).toBeNull();
    });
  });
});
