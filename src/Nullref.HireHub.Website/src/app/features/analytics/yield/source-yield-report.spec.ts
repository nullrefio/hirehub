import { signal } from '@angular/core';
import { HelpPreferencesService } from '../../../shared/tours/help-preferences.service';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Subject, of, throwError } from 'rxjs';
import { ReportTypeConstants } from '../../../api/models/report-type-constants';
import { SourceYieldReportModel } from '../../../api/models/source-yield-report-model';
import { SourceYieldSourceModel } from '../../../api/models/source-yield-source-model';
import { SourceYieldStageConstants as S } from '../../../api/models/source-yield-stage-constants';
import { AnalyticsService } from '../../../api/services/analytics.service';
import { addDays } from '../flow/date-range';
import { provideRouter } from '@angular/router';
import { AuthService } from '../../../core/auth/auth.service';
import { SourceYieldReportComponent } from './source-yield-report';

const stages = [S.RejectedEarly, S.AwaitingScreen, S.Screened, S.Submitted, S.Interviewed, S.Offered, S.Placed].map((stage) => ({
  stage,
  name: stage === S.RejectedEarly ? 'Rejected early' : stage === S.AwaitingScreen ? 'Awaiting screen' : stage,
  description: `About ${stage}`,
}));

const source = (name: string, counts: number[], over: Partial<SourceYieldSourceModel> = {}): SourceYieldSourceModel => {
  const tickets = counts.reduce((a, b) => a + b, 0);
  return { name, isIntegrationClient: false, ticketCount: tickets, isSuppressed: false, stageCounts: counts, placedCount: counts[6], placementRate: tickets ? counts[6] / tickets : 0, ...over };
};

const report = (over: Partial<SourceYieldReportModel> = {}): SourceYieldReportModel => {
  const sources = [
    source('Harborside Nursing', [20, 8, 12, 4, 6, 1, 1], { isIntegrationClient: true, integrationClientId: 'n' }),
    source('Northwind Therapy', [2, 1, 3, 2, 4, 2, 4], { isIntegrationClient: true, integrationClientId: 't' }),
    { name: 'Tiny board', isIntegrationClient: true, integrationClientId: 'x', ticketCount: 3, isSuppressed: true, stageCounts: [], placedCount: null, placementRate: null },
  ];
  return {
    reportType: ReportTypeConstants.Cohort,
    from: '2026-07-06',
    to: '2026-10-03',
    specialties: ['Med/Surg', 'Orthopedics'],
    ticketCount: 73,
    chartedTicketCount: 70,
    minimumSampleSize: 5,
    stages,
    sources,
    ...over,
  };
};

describe('SourceYieldReportComponent', () => {
  let yieldGet: ReturnType<typeof vi.fn>;
  let fixture: ComponentFixture<SourceYieldReportComponent>;
  const el = () => fixture.nativeElement as HTMLElement;
  const text = (selector: string) => el().querySelector(selector)?.textContent?.replace(/\s+/g, ' ').trim();

  function create(result: unknown = of(report())) {
    yieldGet = vi.fn(() => result);
    TestBed.configureTestingModule({
      imports: [SourceYieldReportComponent],
      providers: [
        provideRouter([]),
        { provide: AuthService, useValue: { hasPermission: () => false } },
        { provide: HelpPreferencesService, useValue: { hintsEnabled: signal(true) } },
        { provide: AnalyticsService, useValue: { apiV1AnalyticsSourceYieldGet: yieldGet, apiV1AnalyticsSourceRoiGet: vi.fn(() => of(null)) } },
      ],
    });
    fixture = TestBed.createComponent(SourceYieldReportComponent);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  it('requests the trailing 90 days for all specialties when it opens', () => {
    const c = create();

    expect(yieldGet).toHaveBeenCalledTimes(1);
    const params = yieldGet.mock.calls[0][0];
    expect(params.from).toBe(c.from());
    expect(params.to).toBe(c.to());
    expect(params.specialty).toBeUndefined();
    expect(c.to()).toBe(new Date().toISOString().slice(0, 10));
    expect(addDays(c.to(), -89)).toBe(c.from());
  });

  it('shows the Sankey, the N line and the one-sentence summary', () => {
    create();

    expect(el().querySelector('app-sankey-chart')).not.toBeNull();
    expect(text('[data-testid="yield-n"]')).toBe('73 tickets applied in this range; 70 of them from sources big enough to chart.');
    expect(text('[data-testid="sankey-summary"]')).toContain('Northwind Therapy has the highest placement rate (4 of 18 placed, 22.2%)');
    // One ribbon for every source and outcome that has tickets: 7 + 7 outcomes, 2 charted sources, minus the zero cells (none here).
    expect(el().querySelectorAll('.sankey__ribbon').length).toBe(14);
  });

  it('lists placements and placement rate per source beside the diagram, and only the N of a source that is too small', () => {
    create();

    const rows = Array.from(el().querySelectorAll('[data-testid="yield-side-table"] tbody tr')).map((r) =>
      Array.from(r.querySelectorAll('th,td')).map((c) => c.textContent?.replace(/\s+/g, ' ').trim()),
    );
    expect(rows).toEqual([
      ['Harborside Nursing', '52', '1', '1.9%'],
      ['Northwind Therapy', '18', '4', '22.2%'],
      ['Tiny board', '3', 'Fewer than 5'],
    ]);
    expect(text('[data-testid="yield-suppressed-note"]')).toContain('fewer than 5 tickets show only how many');
  });

  it('switches to a table of the same numbers and back, saying which view is on', () => {
    create();
    const diagram = () => el().querySelector('[data-testid="yield-view-diagram"]') as HTMLButtonElement;
    const table = () => el().querySelector('[data-testid="yield-view-table"]') as HTMLButtonElement;
    expect(diagram().getAttribute('aria-pressed')).toBe('true');
    expect(table().getAttribute('aria-pressed')).toBe('false');

    table().click();
    fixture.detectChanges();

    expect(table().getAttribute('aria-pressed')).toBe('true');
    expect(el().querySelector('app-sankey-chart')).toBeNull();
    expect(text('[data-testid="yield-summary"]')).toContain('Harborside Nursing sends the most tickets (52');
    const head = Array.from(el().querySelectorAll('[data-testid="yield-table"] thead th')).map((c) => c.textContent?.trim());
    expect(head).toEqual(['Source', 'Tickets', 'Rejected early', 'Awaiting screen', 'Screened', 'Submitted', 'Interviewed', 'Offered', 'Placed', 'Placement rate']);
    const rows = Array.from(el().querySelectorAll('[data-testid="yield-table"] tbody tr')).map((r) =>
      Array.from(r.querySelectorAll('th,td')).map((c) => c.textContent?.replace(/\s+/g, ' ').trim()),
    );
    expect(rows[0]).toEqual(['Harborside Nursing Job board', '52', '20', '8', '12', '4', '6', '1', '1', '1.9%']);
    expect(rows[2]).toEqual(['Tiny board Job board', '3', 'Fewer than 5 tickets: results withheld']);

    diagram().click();
    fixture.detectChanges();
    expect(el().querySelector('app-sankey-chart')).not.toBeNull();
    expect(el().querySelector('[data-testid="yield-table"]')).toBeNull();
  });

  it('offers the specialties the server listed, and asks again for the one chosen', () => {
    const c = create();
    const options = Array.from(el().querySelectorAll('[data-testid="yield-specialty"] option')).map((o) => o.textContent?.trim());
    expect(options).toEqual(['All specialties', 'Med/Surg', 'Orthopedics']);

    c.onSpecialtyChange('Med/Surg');

    expect(yieldGet).toHaveBeenCalledTimes(2);
    expect(yieldGet.mock.calls[1][0].specialty).toBe('Med/Surg');
    c.onSpecialtyChange('');
    expect(yieldGet.mock.calls[2][0].specialty).toBeUndefined();
  });

  it('asks again when the dates change or a preset is used, and not at all for a range the server would refuse', () => {
    const c = create();
    const earlier = addDays(c.to(), -20);

    c.onFromChange(earlier);
    expect(yieldGet.mock.calls.at(-1)?.[0].from).toBe(earlier);

    c.preset(365);
    expect(yieldGet).toHaveBeenCalledTimes(3);
    expect(yieldGet.mock.calls.at(-1)?.[0].from).toBe(addDays(c.to(), -364));

    c.onFromChange(addDays(c.to(), -400));
    expect(c.rangeError()).toContain('at most 366');
    expect(yieldGet).toHaveBeenCalledTimes(3);
    fixture.detectChanges();
    expect(el().querySelector('.flow-error')?.textContent).toContain('at most 366');

    c.onFromChange(addDays(c.to(), 1));
    expect(c.rangeError()).toContain('must not be after');
    expect(yieldGet).toHaveBeenCalledTimes(3);
  });

  it('says so when nothing applied in the range', () => {
    create(of(report({ ticketCount: 0, chartedTicketCount: 0, sources: [] })));

    expect(text('[data-testid="yield-empty"]')).toContain('No tickets applied between');
    expect(el().querySelector('app-sankey-chart')).toBeNull();
  });

  it('explains when every source is too small to chart, listing them with their N', () => {
    create(of(report({ chartedTicketCount: 0, ticketCount: 7, sources: [{ name: 'A', isIntegrationClient: false, ticketCount: 4, isSuppressed: true, stageCounts: [] }, { name: 'B', isIntegrationClient: false, ticketCount: 3, isSuppressed: true, stageCounts: [] }] })));

    expect(text('[data-testid="sankey-empty"]')).toContain('No source has enough tickets');
    expect(el().querySelectorAll('[data-testid="yield-side-table"] tbody tr').length).toBe(2);
  });

  it('shows an error sentence when the report cannot be loaded', () => {
    create(throwError(() => new Error('boom')));

    expect(text('[data-testid="yield-error"]')).toContain('could not be loaded');
    expect(el().querySelector('app-sankey-chart')).toBeNull();
  });

  it('shows only the answer to the latest request when responses arrive out of order', () => {
    const first = new Subject<SourceYieldReportModel>();
    const second = new Subject<SourceYieldReportModel>();
    const c = create(first);
    yieldGet.mockReturnValue(second);

    c.onSpecialtyChange('Med/Surg');
    second.next(report({ ticketCount: 9, chartedTicketCount: 9, specialty: 'Med/Surg' }));
    first.next(report({ ticketCount: 1000 }));
    fixture.detectChanges();

    expect(c.report()?.ticketCount).toBe(9);
    expect(c.loading()).toBe(false);
  });

  it('tells the parent when the user wants the Source effectiveness report', () => {
    const c = create();
    let opened = 0;
    c.openSourceEffectiveness.subscribe(() => opened++);

    (el().querySelector('[data-testid="yield-open-effectiveness"]') as HTMLButtonElement).click();

    expect(opened).toBe(1);
  });

  it('explains how stages are counted, from the server descriptions', () => {
    create();

    const how = el().querySelector('.yield-how')!;
    expect(how.textContent).toContain('About Placed');
    expect(how.textContent).toContain('rejected or withdrawn stage is not a step forward');
  });

  it('offers a CSV export of the dates and specialty on screen (Chunk 59c)', () => {
    const c = create();
    c.specialty.set('RN');
    expect(c.exportParams()).toEqual({ Report: 'source-yield', From: c.from(), To: c.to(), Specialty: 'RN' });
    c.specialty.set('');
    expect(c.exportParams()['Specialty']).toBeUndefined();
    expect(fixture.nativeElement.querySelector('app-export-csv-button')).not.toBeNull();
  });
});
