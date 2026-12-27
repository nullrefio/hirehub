import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Subject, of, throwError } from 'rxjs';
import { ReportTypeConstants } from '../../../api/models/report-type-constants';
import { SourceRoiReportModel } from '../../../api/models/source-roi-report-model';
import { SourceYieldReportModel } from '../../../api/models/source-yield-report-model';
import { AnalyticsService } from '../../../api/services/analytics.service';
import { Permission } from '../../../core/auth/auth.models';
import { AuthService } from '../../../core/auth/auth.service';
import { HelpPreferencesService } from '../../../shared/tours/help-preferences.service';
import { roiReport, roiRow } from './source-roi-fixtures';
import { SourceYieldReportComponent } from './source-yield-report';

const emptyYield: SourceYieldReportModel = {
  reportType: ReportTypeConstants.Cohort,
  from: '2026-07-06',
  to: '2026-10-03',
  specialties: [],
  ticketCount: 0,
  chartedTicketCount: 0,
  minimumSampleSize: 5,
  stages: [],
  sources: [],
};

const rows = [
  roiRow('Harborside Nursing'),
  roiRow('Northwind Therapy', { spend: 1640, startCount: 4, submittalCount: 12, costPerStart: 410, costPerSubmittal: 136.67, costPerApplication: 41, gpPerDollar: 3.2, monthsWithSpend: 1 }),
  roiRow('Indeed', { sourceKey: 'source:indeed', isIntegrationClient: false, spend: null, monthsWithSpend: 0, costPerStart: null, costPerApplication: null, costPerSubmittal: null, gpPerDollar: null, startCount: 0 }),
  roiRow('Tiny board', { isSuppressed: true, applicationCount: 4, submittalCount: null, startCount: null, costPerStart: null, costPerSubmittal: null, gpPerDollar: null, spend: 600, costPerApplication: null }),
];

describe('Cost per source card (Chunk 69)', () => {
  let roiGet: ReturnType<typeof vi.fn>;
  let fixture: ComponentFixture<SourceYieldReportComponent>;
  const el = () => fixture.nativeElement as HTMLElement;
  const q = (id: string) => el().querySelector(`[data-testid="${id}"]`) as HTMLElement | null;
  const text = (id: string) => q(id)?.textContent?.replace(/\s+/g, ' ').trim();

  function create(result: unknown = of(roiReport(rows)), perms: Permission[] = [Permission.ViewRates]) {
    roiGet = vi.fn(() => result);
    TestBed.configureTestingModule({
      imports: [SourceYieldReportComponent],
      providers: [
        provideRouter([]),
        { provide: AuthService, useValue: { hasPermission: (p: Permission) => perms.includes(p) } },
        { provide: HelpPreferencesService, useValue: { hintsEnabled: signal(true) } },
        { provide: AnalyticsService, useValue: { apiV1AnalyticsSourceYieldGet: vi.fn(() => of(emptyYield)), apiV1AnalyticsSourceRoiGet: roiGet } },
      ],
    });
    fixture = TestBed.createComponent(SourceYieldReportComponent);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  it('asks for the whole months covering the tab dates when it opens', () => {
    const c = create();

    expect(roiGet).toHaveBeenCalledTimes(1);
    const params = roiGet.mock.calls[0][0];
    expect(params.from).toBe(`${c.roiFrom()}-01`);
    expect(params.to).toMatch(/^\d{4}-\d{2}-(28|29|30|31)$/);
    expect(params.to.slice(0, 7)).toBe(c.roiTo());
    expect(text('roi-card')).toContain('Counts here use whole months, so they can differ from the diagram above.');
  });

  it('shows the summary, bars and a table with dashes for what cannot be worked out and <5 for withheld sources', () => {
    create();

    expect(text('roi-summary')).toBe('Northwind Therapy had the lowest cost per start ($410); Harborside Nursing spent $9,600 for 2 starts ($4,800 each).');
    expect(el().querySelectorAll('[data-testid="roi-bars"] [role="img"]').length).toBe(2);
    const head = Array.from(el().querySelectorAll('[data-testid="roi-table"] thead th')).map((c) => c.textContent?.trim());
    expect(head).toEqual(['Source', 'Spend', 'Applications', 'Submittals', 'Starts', 'Cost per application', 'Cost per submittal', 'Cost per start', 'GP per $1']);
    const body = Array.from(el().querySelectorAll('[data-testid="roi-table"] tbody tr')).map((r) => Array.from(r.querySelectorAll('th,td')).map((c) => c.textContent?.replace(/\s+/g, ' ').trim()));
    expect(body[1]).toEqual(['Northwind Therapy Job boardspend entered for 1 of 3 months', '$1,640', '40', '12', '4', '$41', '$136.67', '$410', '$3.20']);
    expect(body[2]).toEqual(['Indeed', '—', '40', '10', '0', '—', '—', '—', '—']);
    expect(body[3]).toEqual(['Tiny board Job board', '$600', '4', '<5', '<5', '—', '<5', '<5', '<5']);
    expect(text('roi-uncharted')).toContain('Indeed: no spend entered');
    expect(text('roi-uncharted')).toContain('Tiny board: fewer than 5 applications');
  });

  it('keeps the data table in the DOM in both views, and drops the bars in the table-only view', () => {
    create();
    (q('roi-view-table') as HTMLButtonElement).click();
    fixture.detectChanges();

    expect(q('roi-view-table')?.getAttribute('aria-pressed')).toBe('true');
    expect(q('roi-bars')).toBeNull();
    expect(q('roi-table')).not.toBeNull();
    expect(text('roi-summary')).toContain('Northwind Therapy had the lowest cost per start');
  });

  it('shows counts only, and the View Rates line, without ViewRates', () => {
    create(of(roiReport(rows.map((r) => roiRow(r.name, { ...r, spend: null, costPerStart: null, costPerApplication: null, costPerSubmittal: null, gpPerDollar: null })), { canViewMoney: false, currency: null, totalSpend: null })), []);

    expect(text('roi-no-rates')).toBe('Spend and cost need the View Rates permission.');
    expect(q('roi-bars')).toBeNull();
    expect(q('roi-enter-spend')).toBeNull();
    const head = Array.from(el().querySelectorAll('[data-testid="roi-table"] thead th')).map((c) => c.textContent?.trim());
    expect(head).toEqual(['Source', 'Applications', 'Submittals', 'Starts']);
    expect(el().querySelector('[data-testid="roi-table"]')?.textContent).not.toContain('$');
  });

  it('does not show money to a viewer without ViewRates even if the server sent it', () => {
    create(of(roiReport(rows)), []);
    expect(q('roi-no-rates')).not.toBeNull();
    expect(el().querySelector('[data-testid="roi-table"]')?.textContent).not.toContain('$');
  });

  it('offers Enter spend only with ManageSourceSpend and ViewRates', () => {
    create(of(roiReport(rows)), [Permission.ViewRates, Permission.ManageSourceSpend]);
    expect(q('roi-enter-spend')?.getAttribute('href')).toBe('/admin/source-spend');
    TestBed.resetTestingModule();
    create(of(roiReport(rows)), [Permission.ManageSourceSpend]);
    expect(q('roi-enter-spend')).toBeNull();
    TestBed.resetTestingModule();
    create(of(roiReport(rows)), [Permission.ViewRates]);
    expect(q('roi-enter-spend')).toBeNull();
  });

  it('exports the source-roi report for the months on screen', () => {
    const c = create();
    c.onRoiFromChange('2026-05');
    c.onRoiToChange('2026-07');

    expect(c.roiExportParams()).toEqual({ Report: 'source-roi', From: '2026-05-01', To: '2026-07-31' });
    expect(q('roi-card')?.querySelector('app-export-csv-button')).not.toBeNull();
  });

  it('follows the tab dates, and does not ask for more than twelve months', () => {
    const c = create();
    const calls = roiGet.mock.calls.length;

    c.roiFrom.set('2025-01');
    c.onRoiToChange('2026-10');
    expect(roiGet).toHaveBeenCalledTimes(calls);
    fixture.detectChanges();
    expect(text('roi-months-error')).toContain('at most 12');

    c.preset(365);
    expect(roiGet.mock.calls.length).toBeGreaterThan(calls);
    expect(c.roiMonthsError()).toBeNull();
  });

  it('shows an error sentence when the report cannot be loaded', () => {
    create(throwError(() => new Error('boom')));
    expect(text('roi-error')).toContain('could not be loaded');
    expect(q('roi-table')).toBeNull();
  });

  it('shows only the answer to the latest request when responses arrive out of order', () => {
    const first = new Subject<SourceRoiReportModel>();
    const second = new Subject<SourceRoiReportModel>();
    const c = create(first);
    roiGet.mockReturnValue(second);

    c.onRoiToChange('2026-09');
    second.next(roiReport([roiRow('Second')], { totalSpend: 1 }));
    first.next(roiReport([roiRow('First')], { totalSpend: 2 }));
    fixture.detectChanges();

    expect(c.roiReport()?.rows[0].name).toBe('Second');
    expect(c.roiLoading()).toBe(false);
  });

  it('shows an empty sentence when nothing came in', () => {
    create(of(roiReport([], { totalSpend: 0, applicationCount: 0 })));
    expect(text('roi-empty')).toContain('No applications or spend');
  });
});
