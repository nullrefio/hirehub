import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Subject, of, throwError } from 'rxjs';
import { MarginBandConstants } from '../../../api/models/margin-band-constants';
import { ReportTypeConstants } from '../../../api/models/report-type-constants';
import { SpreadReportModel } from '../../../api/models/spread-report-model';
import { AnalyticsService } from '../../../api/services/analytics.service';
import { HelpPreferencesService } from '../../../shared/tours/help-preferences.service';
import { SpreadReportComponent } from './spread-report';

const bands = [
  { band: MarginBandConstants.Thin, name: 'Thin', description: 'under 15% of the bill' },
  { band: MarginBandConstants.Healthy, name: 'Healthy', description: '15% to 25%' },
  { band: MarginBandConstants.Strong, name: 'Strong', description: '25% and over' },
];

const report = (over: Partial<SpreadReportModel> = {}): SpreadReportModel => ({
  reportType: ReportTypeConstants.Activity, from: '2026-07-06', to: '2026-10-03', groupBy: 'client', minimumSampleSize: 5, thinBelow: 0.15, strongFrom: 0.25, bands,
  assignmentCount: 9, assignmentsWithoutRates: 0, isSuppressed: false, totalSpread: 6000, totalSpreadPerWeek: 2000, totalMarginShare: 0.19, bandCounts: [2, 4, 3],
  rows: [
    { key: 'c1', name: 'Mercy', isUnassigned: false, assignmentCount: 6, isSuppressed: false, spread: 4200, spreadPerWeek: 1400, marginShare: 0.2, bandCounts: [1, 3, 2], bandSpreadPerWeek: [100, 900, 400] },
    { key: 'c2', name: 'St Luke', isUnassigned: false, assignmentCount: 3, isSuppressed: true, spread: null, spreadPerWeek: null, marginShare: null, bandCounts: [], bandSpreadPerWeek: [] },
    { key: 'none', name: 'No client', isUnassigned: true, assignmentCount: 0, isSuppressed: true, spread: null, spreadPerWeek: null, marginShare: null, bandCounts: [], bandSpreadPerWeek: [] },
  ],
  ...over,
});

describe('SpreadReportComponent', () => {
  let get: ReturnType<typeof vi.fn>;
  let fixture: ComponentFixture<SpreadReportComponent>;
  const el = () => fixture.nativeElement as HTMLElement;

  function create() {
    TestBed.configureTestingModule({
      imports: [SpreadReportComponent],
      providers: [
        { provide: HelpPreferencesService, useValue: { hintsEnabled: signal(true) } },
        { provide: AnalyticsService, useValue: { apiV1AnalyticsSpreadGet: get } },
      ],
    });
    fixture = TestBed.createComponent(SpreadReportComponent);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  beforeEach(() => {
    get = vi.fn(() => of(report()));
  });

  it('asks for the last 90 days by client, and draws the chart, the table and a withheld row with words', () => {
    create();

    expect(get).toHaveBeenCalledTimes(1);
    expect(get.mock.calls[0][0]).toMatchObject({ groupBy: 'client' });
    expect(el().querySelector('app-stacked-bar-chart')).not.toBeNull();
    expect(el().querySelector('[data-testid="spread-summary"]')?.textContent).toContain('$2,000 a week');
    const table = el().querySelector('[data-testid="spread-table"]') as HTMLElement;
    expect(table.textContent).toContain('$1,400');
    expect(table.textContent).toContain('Fewer than 5 assignments: results withheld');
    expect(el().querySelector('[data-testid="spread-suppressed-note"]')).not.toBeNull();
    expect(el().querySelector('[data-testid="spread-unassigned-note"]')).not.toBeNull();
    expect(el().querySelector('[data-testid="spread-legend"]')?.textContent).toContain('Thin (under 15% of the bill)');
  });

  it('reloads when the grouping or the range changes, and exports what is on screen', () => {
    const c = create();

    (el().querySelector('[data-testid="spread-group-recruiter"]') as HTMLButtonElement).click();
    fixture.detectChanges();
    (el().querySelector('[data-testid="spread-preset-30"]') as HTMLButtonElement).click();
    fixture.detectChanges();

    expect(get).toHaveBeenCalledTimes(3);
    expect(get.mock.calls[2][0]).toMatchObject({ groupBy: 'recruiter' });
    expect(c.exportParams()).toMatchObject({ Report: 'spread', GroupBy: 'recruiter' });
    expect(el().querySelector('[data-testid="spread-group-recruiter"]')?.getAttribute('aria-pressed')).toBe('true');
  });

  it('does not reload for the choice already made', () => {
    create();
    (el().querySelector('[data-testid="spread-group-client"]') as HTMLButtonElement).click();
    (el().querySelector('[data-testid="spread-preset-90"]') as HTMLButtonElement).click();
    expect(get).toHaveBeenCalledTimes(1);
  });

  it('shows only counts when the whole report is under the minimum', () => {
    get.mockReturnValue(of(report({ isSuppressed: true, assignmentCount: 3, totalSpread: null, totalSpreadPerWeek: null, totalMarginShare: null, rows: [report().rows[1]] })));
    create();

    expect(el().querySelector('app-stacked-bar-chart')).toBeNull();
    expect(el().querySelector('[data-testid="spread-summary"]')?.textContent).toContain('the money is withheld');
    expect(el().textContent).not.toContain('$2,000');
  });

  it('says so when there is nothing to show, and when the load fails', () => {
    get.mockReturnValue(of(report({ rows: [], assignmentCount: 0 })));
    create();
    expect(el().querySelector('[data-testid="spread-empty"]')).not.toBeNull();

    TestBed.resetTestingModule();
    get = vi.fn(() => throwError(() => new Error('x')));
    create();
    expect(el().querySelector('[data-testid="spread-error"]')?.textContent).toContain('could not be loaded');
  });

  it('ignores a late answer to an earlier request', () => {
    const first = new Subject<SpreadReportModel>();
    get = vi.fn().mockReturnValueOnce(first.asObservable()).mockReturnValue(of(report({ assignmentCount: 7 })));
    const c = create();

    c.setPreset(30);
    first.next(report({ assignmentCount: 99 }));

    expect(c.report()?.assignmentCount).toBe(7);
  });
});
