import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Subject, of, throwError } from 'rxjs';
import { RetentionCohortReportModel } from '../../../../api/models/retention-cohort-report-model';
import { AnalyticsService } from '../../../../api/services/analytics.service';
import { CsvExportService } from '../../../../shared/services/csv-export.service';
import { HelpPreferencesService } from '../../../../shared/tours/help-preferences.service';
import { clinicianLtvReport, retentionReport } from '../owner-fixtures';
import { RetentionReportComponent } from './retention-report';

describe('RetentionReportComponent (Chunk 67c)', () => {
  let fixture: ComponentFixture<RetentionReportComponent>;
  let get: ReturnType<typeof vi.fn>;
  let ltvGet: ReturnType<typeof vi.fn>;
  let download: ReturnType<typeof vi.fn>;
  const el = () => fixture.nativeElement as HTMLElement;
  const q = (id: string) => el().querySelector(`[data-testid="${id}"]`) as HTMLElement | null;
  const qa = (id: string) => Array.from(el().querySelectorAll(`[data-testid="${id}"]`)) as HTMLElement[];

  function create() {
    TestBed.configureTestingModule({
      imports: [RetentionReportComponent],
      providers: [
        provideRouter([]),
        { provide: HelpPreferencesService, useValue: { hintsEnabled: signal(true) } },
        { provide: AnalyticsService, useValue: { apiV1AnalyticsRetentionCohortsGet: get, apiV1AnalyticsClinicianLtvGet: ltvGet } },
        { provide: CsvExportService, useValue: { download } },
      ],
    });
    fixture = TestBed.createComponent(RetentionReportComponent);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  beforeEach(() => {
    get = vi.fn(() => of(retentionReport()));
    ltvGet = vi.fn(() => of(clinicianLtvReport()));
    download = vi.fn(() => of('file.csv'));
  });

  it('loads itself and shows the summary, the grid, the always-present table and the redeploy tile', () => {
    create();
    expect(get).toHaveBeenCalledWith({ months: 12 });
    expect(ltvGet).toHaveBeenCalledTimes(1);
    expect(q('owner-retention-summary')?.textContent).toContain('74%');
    expect(el().querySelector('app-heat-grid')).not.toBeNull();
    expect(q('hg-row-2026-07-01')?.textContent).toContain('Jul 2026 · 23 clinicians');
    expect(q('hg-row-2026-09-01')?.textContent).toContain('<5');
    expect(q('hg-cell-0-3')?.getAttribute('aria-label')).toContain('to date');
    expect(q('hg-cell-1-3')?.textContent?.trim()).toBe('');
    expect(q('hg-cell-0-0')?.tagName).not.toBe('BUTTON');
    expect(qa('owner-retention-row')).toHaveLength(3);
    expect(qa('owner-retention-row')[2].textContent).toContain('<5');
    expect(q('owner-retention-tile')?.textContent).toContain('41.4%');
    expect(q('owner-retention-tile')?.textContent).toContain('29 ended assignments');
    expect(qa('owner-retention-redeploy-row')).toHaveLength(2);
    expect(qa('owner-retention-redeploy-row')[1].textContent).toContain('<5');
  });

  it('keeps both the table and the grid in the page; the toggle only changes which is visible', () => {
    create();
    const grid = q('owner-retention-grid')!;
    const table = q('owner-retention-table-wrap')!;
    expect(grid.hidden).toBe(false);
    expect(table.hidden).toBe(true);
    expect(q('owner-retention-view-grid')?.getAttribute('aria-pressed')).toBe('true');
    q('owner-retention-view-table')!.click();
    fixture.detectChanges();
    expect(grid.hidden).toBe(true);
    expect(table.hidden).toBe(false);
    expect(q('owner-retention-table')).not.toBeNull();
    expect(q('owner-retention-view-table')?.getAttribute('aria-pressed')).toBe('true');
  });

  it('switches the redeploy table between recruiters and specialties without another request', () => {
    create();
    q('owner-retention-group-specialty')!.click();
    fixture.detectChanges();
    expect(qa('owner-retention-redeploy-row')).toHaveLength(1);
    expect(qa('owner-retention-redeploy-row')[0].textContent).toContain('ICU');
    expect(get).toHaveBeenCalledTimes(1);
  });

  it('reloads with the months chosen, and every control is a real button', () => {
    create();
    q('owner-retention-months-24')!.click();
    fixture.detectChanges();
    expect(get).toHaveBeenLastCalledWith({ months: 24 });
    const controls = Array.from(el().querySelectorAll('[data-testid^="owner-retention-months-"], [data-testid^="owner-retention-view-"], [data-testid^="owner-retention-group-"]'));
    expect(controls.length).toBeGreaterThan(0);
    expect(controls.every((c) => c.tagName === 'BUTTON' && c.getAttribute('tabindex') !== '-1')).toBe(true);
  });

  it('lists the top clinicians with a profile link, GP and the unrated marker', () => {
    create();
    expect(q('owner-retention-ltv-title')?.textContent).toContain('Top clinicians by lifetime GP');
    expect(q('owner-retention-ltv-summary')?.textContent).toContain('Ana Rivera');
    const rows = qa('owner-retention-ltv-row');
    expect(rows).toHaveLength(2);
    expect(rows[0].querySelector('a')?.getAttribute('href')).toBe('/candidates/c1');
    expect(rows[0].textContent).toContain('$18,400');
    expect(rows[0].querySelector('[data-testid="owner-retention-unrated"]')).toBeNull();
    expect(rows[1].querySelector('[data-testid="owner-retention-unrated"]')?.textContent).toContain('Includes unrated assignments');
  });

  it('drops the GP column and renames the table without ViewRates', () => {
    ltvGet = vi.fn(() => of(clinicianLtvReport({ canViewRates: false, rows: clinicianLtvReport().rows.map((r) => ({ ...r, grossProfit: null })) })));
    create();
    expect(q('owner-retention-ltv-title')?.textContent).toContain('Top clinicians by weeks on assignment');
    expect(q('owner-retention-ltv')?.textContent).not.toContain('Lifetime GP');
    expect(q('owner-retention-ltv')?.textContent).not.toContain('$');
    expect(q('owner-retention-ltv')?.querySelectorAll('thead th')).toHaveLength(5);
  });

  it('has a CSV button for each of the three reports using the default parameters', () => {
    create();
    const buttons = Array.from(el().querySelectorAll('app-export-csv-button button')) as HTMLButtonElement[];
    expect(buttons).toHaveLength(3);
    buttons[0].click();
    expect(download).toHaveBeenLastCalledWith('/analytics/export', { Report: 'retention-cohorts' }, 'retention-cohorts');
    buttons[1].click();
    expect(download).toHaveBeenLastCalledWith('/analytics/export', { Report: 'redeploy-rate' }, 'redeploy-rate');
    buttons[2].click();
    expect(download).toHaveBeenLastCalledWith('/analytics/export', { Report: 'clinician-ltv' }, 'clinician-ltv');
  });

  it('ignores a slow answer to an earlier request', () => {
    const first = new Subject<RetentionCohortReportModel>();
    const second = new Subject<RetentionCohortReportModel>();
    get = vi.fn().mockReturnValueOnce(first).mockReturnValueOnce(second);
    const c = create();
    c.load();
    second.next(retentionReport({ summary: 'Newer answer.' }));
    first.next(retentionReport({ summary: 'Stale answer.' }));
    fixture.detectChanges();
    expect(q('owner-retention-summary')?.textContent).toBe('Newer answer.');
  });

  it('shows an error with a retry for each report', () => {
    get = vi.fn().mockReturnValueOnce(throwError(() => new Error('x'))).mockReturnValue(of(retentionReport()));
    ltvGet = vi.fn().mockReturnValueOnce(throwError(() => new Error('x'))).mockReturnValue(of(clinicianLtvReport()));
    create();
    expect(q('owner-retention-error')?.textContent).toContain('could not be loaded');
    expect(q('owner-retention-ltv-error')?.textContent).toContain('could not be loaded');
    (q('owner-retention-retry') as HTMLButtonElement).click();
    (q('owner-retention-ltv-retry') as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(q('owner-retention-error')).toBeNull();
    expect(q('owner-retention-ltv-error')).toBeNull();
    expect(q('owner-retention-summary')).not.toBeNull();
    expect(qa('owner-retention-ltv-row')).toHaveLength(2);
  });
});
