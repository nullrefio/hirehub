import { signal } from '@angular/core';
import { provideUsAtlasStub } from '../../../shared/components/us-map/us-map.testing';
import { HelpPreferencesService } from '../../../shared/tours/help-preferences.service';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { NEVER, Subject, of, throwError } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import { DemandReportModel } from '../../../api/models/demand-report-model';
import { OpeningsFlowReportModel } from '../../../api/models/openings-flow-report-model';
import { ReportTypeConstants } from '../../../api/models/report-type-constants';
import { AnalyticsService } from '../../../api/services/analytics.service';
import { addDays } from '../flow/date-range';
import { mondayOf } from './demand-model';
import { DemandReportComponent } from './demand-report';

const demand = (over: Partial<DemandReportModel> = {}): DemandReportModel => ({
  reportType: ReportTypeConstants.Snapshot,
  groupBy: 'specialty,state',
  openOpeningCount: 9,
  openJobCount: 4,
  rows: [
    { key: 'Med/Surg', name: 'Med/Surg', isUnspecified: false, openOpenings: 6, jobCount: 3 },
    { key: '~none~', name: 'No specialty', isUnspecified: true, openOpenings: 3, jobCount: 1 },
  ],
  columns: [
    { key: 'OR', name: 'OR', isUnknown: false, openOpenings: 6, jobCount: 3 },
    { key: 'unknown', name: 'Unknown state', isUnknown: true, openOpenings: 3, jobCount: 1 },
  ],
  cells: [
    { rowKey: 'Med/Surg', columnKey: 'OR', openOpenings: 6, jobCount: 3 },
    { rowKey: '~none~', columnKey: 'unknown', openOpenings: 3, jobCount: 1 },
  ],
  ...over,
});

const flow = (over: Partial<OpeningsFlowReportModel> = {}): OpeningsFlowReportModel => ({
  reportType: ReportTypeConstants.Activity,
  from: '2026-09-14',
  to: '2026-10-03',
  startingBacklog: 5,
  totalOpened: 7,
  totalFilled: 2,
  totalClosedUnfilled: 0,
  reopenedCount: 0,
  weeks: [
    { weekStart: '2026-09-14', openedCount: 3, filledCount: 1, closedUnfilledCount: 0, openBacklog: 7, isPartial: false, meanOpenAgeDays: 5 },
    { weekStart: '2026-09-21', openedCount: 2, filledCount: 1, closedUnfilledCount: 0, openBacklog: 8, isPartial: false, meanOpenAgeDays: 6.5 },
    { weekStart: '2026-09-28', openedCount: 2, filledCount: 0, closedUnfilledCount: 0, openBacklog: 10, isPartial: true, meanOpenAgeDays: null },
  ],
  ...over,
});

const or = (root: HTMLElement) => root.querySelector('app-us-map [data-state="OR"]') as Element;

describe('DemandReportComponent', () => {
  let demandGet: ReturnType<typeof vi.fn>;
  let flowGet: ReturnType<typeof vi.fn>;
  let navigate: ReturnType<typeof vi.fn>;
  let fixture: ComponentFixture<DemandReportComponent>;
  const el = () => fixture.nativeElement as HTMLElement;
  const text = (selector: string) => el().querySelector(selector)?.textContent?.replace(/\s+/g, ' ').trim();
  const click = (testId: string) => {
    (el().querySelector(`[data-testid="${testId}"]`) as HTMLButtonElement).click();
    fixture.detectChanges();
  };

  function create(demandResult: unknown = of(demand()), flowResult: unknown = of(flow())) {
    demandGet = vi.fn(() => demandResult);
    flowGet = vi.fn(() => flowResult);
    navigate = vi.fn(() => Promise.resolve(true));
    TestBed.configureTestingModule({
      imports: [DemandReportComponent],
      providers: [
        { provide: HelpPreferencesService, useValue: { hintsEnabled: signal(true) } },
        { provide: AnalyticsService, useValue: { apiV1AnalyticsDemandGet: demandGet, apiV1AnalyticsOpeningsFlowGet: flowGet, apiV1AnalyticsSupplyDemandGet: vi.fn(() => NEVER) } },
        { provide: AuthService, useValue: { hasPermission: () => true } },
        { provide: Router, useValue: { navigate } },
        provideUsAtlasStub(),
      ],
    });
    fixture = TestBed.createComponent(DemandReportComponent);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  describe('Where is demand?', () => {
    it('asks for the grid grouped by specialty and state, and shows the summary and the heat grid', () => {
      create();

      expect(demandGet).toHaveBeenCalledWith({ groupBy: 'specialty,state' });
      expect(text('[data-testid="demand-summary"]')).toContain('There are 9 open openings across 4 open jobs');
      expect(el().querySelector('app-heat-grid')).not.toBeNull();
      expect(el().querySelector('[data-testid="hg-cell-0-0"]')?.textContent?.trim()).toBe('6');
      expect(el().querySelector('[data-testid="hg-col-unknown"]')?.textContent?.trim()).toBe('Unknown state');
    });

    it('opens the job list filtered to the cell that is clicked', () => {
      create();

      (el().querySelector('[data-testid="hg-cell-0-0"]') as HTMLButtonElement).click();

      expect(navigate).toHaveBeenCalledWith(['/jobs'], { queryParams: { open: '1', specialty: 'Med/Surg', state: 'OR' } });
    });

    it('turns the No specialty row and the Unknown state column into the job list\'s none and unknown filters', () => {
      create();

      (el().querySelector('[data-testid="hg-cell-1-1"]') as HTMLButtonElement).click();

      expect(navigate).toHaveBeenCalledWith(['/jobs'], { queryParams: { open: '1', specialty: '~none~', state: 'unknown' } });
    });

    it('does nothing for an empty cell', () => {
      create();

      (el().querySelector('[data-testid="hg-cell-0-1"]') as HTMLButtonElement).click();

      expect(navigate).not.toHaveBeenCalled();
    });

    it('switches to a table of the same numbers with a link per row, and back', () => {
      create();

      click('demand-view-table');

      expect(el().querySelector('app-heat-grid')).toBeNull();
      expect((el().querySelector('[data-testid="demand-view-table"]') as HTMLElement).getAttribute('aria-pressed')).toBe('true');
      const rows = Array.from(el().querySelectorAll('[data-testid="demand-table"] tbody tr')).map((r) => r.textContent?.replace(/\s+/g, ' ').trim());
      expect(rows).toEqual(['Med/Surg OR 6 3 View jobs', 'No specialty Unknown state 3 1 View jobs']);

      (el().querySelectorAll('[data-testid="demand-table"] .demand-link')[1] as HTMLButtonElement).click();
      expect(navigate).toHaveBeenCalledWith(['/jobs'], { queryParams: { open: '1', specialty: '~none~', state: 'unknown' } });

      click('demand-view-grid');
      expect(el().querySelector('app-heat-grid')).not.toBeNull();
    });

    it('keeps the grid as the default and offers a US map view of the same numbers (Chunk 53c)', () => {
      create();

      expect(el().querySelector('app-heat-grid')).not.toBeNull();
      expect(el().querySelector('app-us-map')).toBeNull();
      expect((el().querySelector('[data-testid="demand-view-map"]') as HTMLElement).getAttribute('aria-pressed')).toBe('false');

      click('demand-view-map');

      expect(el().querySelector('app-heat-grid')).toBeNull();
      expect((el().querySelector('[data-testid="demand-view-map"]') as HTMLElement).getAttribute('aria-pressed')).toBe('true');
      const or = el().querySelector('app-us-map [data-state="OR"]')!;
      expect(or.getAttribute('aria-label')).toBe('Oregon (OR): 6 open openings');
      expect(or.querySelector('.usm__mark')?.textContent?.trim()).toBe('6');
      expect(text('[data-testid="demand-map-hint"]')).toContain('Unknown state');

      click('demand-view-grid');
      expect(el().querySelector('app-heat-grid')).not.toBeNull();
    });

    it('opens the open jobs of a state when its tile is clicked, and does nothing for a state with no openings', () => {
      create();
      click('demand-view-map');

      or(el()).dispatchEvent(new MouseEvent('click', { bubbles: true }));
      expect(navigate).toHaveBeenCalledWith(['/jobs'], { queryParams: { open: '1', state: 'OR' } });

      navigate.mockClear();
      (el().querySelector('app-us-map [data-state="NY"]') as Element).dispatchEvent(new MouseEvent('click', { bubbles: true }));
      expect(navigate).not.toHaveBeenCalled();
    });

    it('says so when no job has an open opening', () => {
      create(of(demand({ openOpeningCount: 0, openJobCount: 0, rows: [], columns: [], cells: [] })));

      expect(el().querySelector('[data-testid="demand-empty"]')).not.toBeNull();
      expect(el().querySelector('app-heat-grid')).toBeNull();
      expect(text('[data-testid="demand-summary"]')).toBe('There are no open openings right now.');
    });

    it('shows a loading region while waiting and an alert when the call fails, leaving the other half alone', () => {
      const pending = new Subject<DemandReportModel>();
      create(pending.asObservable());
      expect(el().querySelector('[aria-busy="true"][aria-label="Loading demand"]')).not.toBeNull();
      expect(el().querySelector('[data-testid="flow-view-chart"]')).not.toBeNull();

      TestBed.resetTestingModule();
      create(throwError(() => new Error('nope')));
      expect(el().querySelector('[data-testid="demand-error"]')?.getAttribute('role')).toBe('alert');
      expect(el().querySelector('app-openings-flow-chart')).not.toBeNull();
    });
  });

  describe('Are we keeping up?', () => {
    it('asks for the last 26 weeks ending today, from a Monday, and the 26 weeks toggle is on', () => {
      create();

      expect(flowGet).toHaveBeenCalledTimes(1);
      const params = flowGet.mock.calls[0][0];
      expect(params.to).toBe(new Date().toISOString().slice(0, 10));
      expect(mondayOf(params.from)).toBe(params.from);
      expect(addDays(mondayOf(params.to), -25 * 7)).toBe(params.from);
      expect((el().querySelector('[data-testid="demand-weeks-26"]') as HTMLElement).getAttribute('aria-pressed')).toBe('true');
      expect((el().querySelector('[data-testid="demand-weeks-13"]') as HTMLElement).getAttribute('aria-pressed')).toBe('false');
    });

    it('asks again for 13 or 52 weeks when chosen, and not again for the range already showing', () => {
      create();

      click('demand-weeks-26');
      expect(flowGet).toHaveBeenCalledTimes(1);
      click('demand-weeks-52');
      expect(flowGet).toHaveBeenCalledTimes(2);
      expect(addDays(mondayOf(flowGet.mock.calls[1][0].to), -51 * 7)).toBe(flowGet.mock.calls[1][0].from);
      click('demand-weeks-13');
      expect(addDays(mondayOf(flowGet.mock.calls[2][0].to), -12 * 7)).toBe(flowGet.mock.calls[2][0].from);
    });

    it('draws the chart with a one-sentence summary, and notes the week that is not over', () => {
      create();

      expect(el().querySelector('app-openings-flow-chart')).not.toBeNull();
      expect(text('[data-testid="ofc-summary"]')).toContain('7 openings opened and 2 were filled, so the open backlog grew from 5 to 10');
      expect(text('[data-testid="flow-note"]')).toContain('not over');
    });

    it('notes reopened openings', () => {
      create(of(demand()), of(flow({ reopenedCount: 2 })));

      const notes = Array.from(el().querySelectorAll('[data-testid="flow-note"]')).map((n) => n.textContent);
      expect(notes.some((n) => n?.includes('2 openings were closed and opened again'))).toBe(true);
    });

    it('switches to a table with a row per week and the totals, marking the week that is not over', () => {
      create();

      click('flow-view-table');

      expect(el().querySelector('app-openings-flow-chart')).toBeNull();
      const rows = Array.from(el().querySelectorAll('[data-testid="flow-table"] tbody tr')).map((r) => r.textContent?.replace(/\s+/g, ' ').trim());
      const cells = Array.from(el().querySelectorAll('[data-testid="flow-table"] tbody tr:first-child td')).map((c) => c.textContent?.trim());
      expect(rows[0]).toContain('2026-09-14');
      expect(cells).toEqual(['3', '1', '0', '+2', '7', '5']);
      expect(rows[2]).toContain('2026-09-28 (week not over)');
      expect(rows[2]).toContain('None open');
      expect(text('[data-testid="flow-table"] tfoot')).toContain('+5');
    });

    it('shows an alert when the call fails, leaving the grid alone', () => {
      create(of(demand()), throwError(() => new Error('nope')));

      expect(el().querySelector('[data-testid="flow-error"]')?.getAttribute('role')).toBe('alert');
      expect(el().querySelector('app-heat-grid')).not.toBeNull();
    });

    it('ignores an answer that arrives after a newer request', () => {
      const first = new Subject<OpeningsFlowReportModel>();
      const second = new Subject<OpeningsFlowReportModel>();
      create(of(demand()), first.asObservable());
      flowGet.mockReturnValue(second.asObservable());

      click('demand-weeks-13');
      second.next(flow({ totalOpened: 99 }));
      first.next(flow({ totalOpened: 1 }));
      fixture.detectChanges();

      expect(fixture.componentInstance.flow()?.totalOpened).toBe(99);
    });
  });

  it('offers a CSV export of the demand grid and of the openings flow (Chunk 59c)', () => {
    const c = create();
    expect(c.demandExportParams()).toEqual({ Report: 'demand', GroupBy: 'specialty,state' });
    expect(c.flowExportParams()['Report']).toBe('openings-flow');
    expect(fixture.nativeElement.querySelectorAll('app-export-csv-button').length).toBe(3); // demand grid, openings flow and (Chunk 66a) supply vs demand
  });
});
