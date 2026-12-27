import { signal } from '@angular/core';
import { HelpPreferencesService } from '../../shared/tours/help-preferences.service';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, provideRouter } from '@angular/router';
import { NEVER, Observable, Subject, of, throwError } from 'rxjs';
import { ReportTypeConstants } from '../../api/models/report-type-constants';
import { StageKindConstants } from '../../api/models/stage-kind-constants';
import { AnalyticsService } from '../../api/services/analytics.service';
import { Job } from '../../shared/models/job';
import { JobService } from '../../shared/services/job.service';
import { PipelineService } from '../../shared/services/pipeline.service';
import { AuthService } from '../../core/auth/auth.service';
import { Permission } from '../../core/auth/auth.models';
import { provideUsAtlasStub } from '../../shared/components/us-map/us-map.testing';
import { AnalyticsComponent } from './analytics';

const REPORT_METHODS = [
  'apiV1AnalyticsFunnelGet',
  'apiV1AnalyticsTimeInStageGet',
  'apiV1AnalyticsTimeToFillHireGet',
  'apiV1AnalyticsSourceEffectivenessGet',
  'apiV1AnalyticsHiresOverTimeGet',
  'apiV1AnalyticsPipelineCountsGet',
  'apiV1AnalyticsTimeToFirstPostedGet',
  'apiV1AnalyticsOfferAcceptanceGet',
  'apiV1AnalyticsInterviewerLoadGet',
  'apiV1AnalyticsApplicationDropOffGet',
] as const;

const job = (id: string): Job => ({
  id,
  title: 'J' + id,
  isOpen: true,
  isConfidential: false,
  pipelineId: 'p',
  isPosted: false,
});

describe('AnalyticsComponent', () => {
  // One controllable Subject per report call, so tests decide when/whether each one settles.
  let subjects: Record<string, Subject<unknown>>;
  let api: Record<string, ReturnType<typeof vi.fn>>;
  let catalog: Observable<unknown>;
  let jobs: Observable<Job[]>;
  let flowGet: ReturnType<typeof vi.fn>;
  let durationsGet: ReturnType<typeof vi.fn>;
  let yieldGet: ReturnType<typeof vi.fn>;
  let teamGet: ReturnType<typeof vi.fn>;
  let demandGet: ReturnType<typeof vi.fn>;
  let crossTabGet: ReturnType<typeof vi.fn>;
  let timeToFillGet: ReturnType<typeof vi.fn>;
  let openingsFlowGet: ReturnType<typeof vi.fn>;
  let spreadGet: ReturnType<typeof vi.fn>;
  let bookedGpGet: ReturnType<typeof vi.fn>;
  let headsGet: ReturnType<typeof vi.fn>;
  let viewRates = false;
  let routeTab: string | null = null;
  let navigateSpy: ReturnType<typeof vi.fn>;

  function create() {
    TestBed.configureTestingModule({
      imports: [AnalyticsComponent],
      providers: [
        { provide: HelpPreferencesService, useValue: { hintsEnabled: signal(true) } },
        provideRouter([]),
        ...(routeTab === null ? [] : [{ provide: ActivatedRoute, useValue: { snapshot: { queryParamMap: { get: (k: string) => (k === 'tab' ? routeTab : null) } } } }]),
        {
          provide: AnalyticsService,
          useValue: {
            ...api,
            apiV1AnalyticsReportCatalogGet: () => catalog,
            apiV1AnalyticsStageFlowGet: flowGet,
            apiV1AnalyticsStageDurationsGet: durationsGet,
            apiV1AnalyticsSourceYieldGet: yieldGet,
            apiV1AnalyticsSourceRoiGet: () => of(null),
            apiV1AnalyticsRecruiterConversionGet: teamGet,
            apiV1AnalyticsDemandGet: demandGet,
            apiV1AnalyticsCrossTabGet: crossTabGet,
            apiV1AnalyticsTimeToFillChartGet: timeToFillGet,
            apiV1AnalyticsOpeningsFlowGet: openingsFlowGet,
            apiV1AnalyticsSupplyDemandGet: () => NEVER,
            apiV1AnalyticsSpreadGet: spreadGet,
            apiV1AnalyticsBookedGpGet: bookedGpGet,
            apiV1AnalyticsHeadsOnBillingGet: headsGet,
            apiV1AnalyticsClientScorecardsGet: () => of({ reportType: 'Activity', from: '2026-08-01', to: '2026-10-29', minimumSampleSize: 5, canViewRates: true, agency: {}, clients: [] }),
            apiV1AnalyticsFallOffsGet: () => NEVER,
            apiV1AnalyticsEvaluationsGet: () => NEVER,
            apiV1AnalyticsRetentionCohortsGet: () => NEVER,
            apiV1AnalyticsClinicianLtvGet: () => NEVER,
            apiV1AnalyticsPlacementMapGet: () => NEVER,
            apiV1AnalyticsFileCompletenessGet: () => NEVER,
            apiV1AnalyticsGpConcentrationGet: () => of({ reportType: 'Activity', from: '2026-08-01', to: '2026-10-29', minimumSampleSize: 5, assignmentCount: 0, assignmentsWithoutRates: 0, isSuppressed: true, clients: [] }),
          },
        },
        { provide: AuthService, useValue: { hasPermission: (p: Permission) => viewRates && p === Permission.ViewRates } },
        { provide: JobService, useValue: { list: () => jobs } },
        { provide: PipelineService, useValue: { list: () => of([]) } },
        provideUsAtlasStub(),
      ],
    });
    // Chunk 64a: the address is written back on a tab change; the spy keeps the tests off the real navigation.
    navigateSpy = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true) as unknown as ReturnType<typeof vi.fn>;
    // The template is only rendered by the skeleton tests below; the rest cover component logic.
    lastFixture = TestBed.createComponent(AnalyticsComponent);
    return lastFixture.componentInstance;
  }

  let lastFixture: ComponentFixture<AnalyticsComponent>;

  beforeEach(() => {
    subjects = {};
    api = {};
    viewRates = false;
    routeTab = null;
    bookedGpGet = vi.fn(() => of({ reportType: 'Snapshot', today: '2026-10-29', weekCount: 13, minimumSampleSize: 5, assignmentCount: 0, assignmentsWithoutRates: 0, endingCount: 0, endedCount: 0, extendedCount: 0, isSuppressed: false, ratesHidden: false, weeks: [] }));
    headsGet = vi.fn(() => of({ reportType: 'Snapshot', from: '2026-05-04', to: '2027-01-31', today: '2026-10-29', minimumSampleSize: 5, candidateCount: 0, isSuppressed: false, weeks: [] }));
    spreadGet = vi.fn(() => of({ reportType: 'Activity', from: '2026-07-06', to: '2026-10-03', groupBy: 'client', minimumSampleSize: 5, thinBelow: 0.15, strongFrom: 0.25, bands: [], assignmentCount: 0, assignmentsWithoutRates: 0, isSuppressed: false, bandCounts: [0, 0, 0], rows: [] }));
    flowGet = vi.fn(() => of({ isSuppressed: true, ticketCount: 0, minimumSampleSize: 5, stages: [], days: [] }));
    durationsGet = vi.fn(() => of({ isSuppressed: true, stayCount: 0, minimumSampleSize: 5, points: [] }));
    teamGet = vi.fn(() => of({ reportType: 'Activity', from: '2026-07-06', to: '2026-10-03', minimumSampleSize: 5, steps: [], teamStepCounts: [0, 0, 0, 0], recruiters: [] }));
    crossTabGet = vi.fn(() => of({ reportType: 'Cohort', from: '2026-07-06', to: '2026-10-03', rowDimension: 'specialty', columnDimension: 'state', dimensions: [], ticketCount: 0, isSuppressed: true, minimumSampleSize: 5, withheldCellCount: 0, maxHeaders: 25, rows: [], columns: [], cells: [] }));
    timeToFillGet = vi.fn(() => of({ reportType: 'Activity', from: '2026-04-06', to: '2026-10-03', hireCount: 0, isSuppressed: true, minimumSampleSize: 5, rollingWindow: 10, outlierCount: 0, submittedBasisCount: 0, points: [] }));
    demandGet = vi.fn(() => of({ reportType: 'Snapshot', groupBy: 'specialty,state', openOpeningCount: 0, openJobCount: 0, rows: [], columns: [], cells: [] }));
    openingsFlowGet = vi.fn(() => of({ reportType: 'Activity', from: '2026-04-06', to: '2026-10-03', startingBacklog: 0, totalOpened: 0, totalFilled: 0, totalClosedUnfilled: 0, reopenedCount: 0, weeks: [] }));
    yieldGet = vi.fn(() => of({ ticketCount: 0, chartedTicketCount: 0, minimumSampleSize: 5, specialties: [], stages: [], sources: [], from: '2026-07-06', to: '2026-10-03' }));
    for (const m of REPORT_METHODS) {
      subjects[m] = new Subject<unknown>();
      api[m] = vi.fn(() => subjects[m].asObservable());
    }
    catalog = new Subject<unknown>();
    jobs = of([]);
  });

  describe('tabs (Chunks 52f, 55c, 55b and 55d)', () => {
    const tabButtons = () => Array.from((lastFixture.nativeElement as HTMLElement).querySelectorAll('[role="tab"]')) as HTMLButtonElement[];

    it('offers Reports, Flow, Stage time, Source yield, Team, Demand, Cross-tab, Time to fill and Owner, starting on Reports (the filter bar and report sections show, the other tabs do not)', () => {
      create();
      lastFixture.detectChanges();
      const el = lastFixture.nativeElement as HTMLElement;

      expect(tabButtons().map((b) => b.textContent!.trim())).toEqual(['Reports', 'Flow', 'Stage time', 'Source yield', 'Team', 'Demand', 'Cross-tab', 'Time to fill', 'Owner']);
      expect(tabButtons().map((b) => b.getAttribute('aria-selected'))).toEqual(['true', 'false', 'false', 'false', 'false', 'false', 'false', 'false', 'false']);
      expect(el.querySelector('.analytics-filters')).not.toBeNull();
      expect(el.querySelector('app-flow-report')).toBeNull();
      expect(el.querySelector('app-stage-time-report')).toBeNull();
      expect(el.querySelector('app-source-yield-report')).toBeNull();
      expect(el.querySelector('app-team-report')).toBeNull();
      expect(el.querySelector('app-demand-report')).toBeNull();
      expect(el.querySelector('app-cross-tab-report')).toBeNull();
      expect(crossTabGet).not.toHaveBeenCalled();
      expect(el.querySelector('app-time-to-fill-report')).toBeNull();
      expect(timeToFillGet).not.toHaveBeenCalled();
      expect(yieldGet).not.toHaveBeenCalled();
      expect(teamGet).not.toHaveBeenCalled();
      expect(demandGet).not.toHaveBeenCalled();
      expect(openingsFlowGet).not.toHaveBeenCalled();
    });

    it('switches to the Flow tab: shows the flow report with its own controls and hides the dashboard filter bar', () => {
      jobs = of([job('a')]);
      create();
      lastFixture.detectChanges();
      tabButtons()[1].click();
      lastFixture.detectChanges();
      const el = lastFixture.nativeElement as HTMLElement;

      expect(tabButtons().map((b) => b.getAttribute('aria-selected'))).toEqual(['false', 'true', 'false', 'false', 'false', 'false', 'false', 'false', 'false']);
      expect(el.querySelector('app-flow-report')).not.toBeNull();
      expect(el.querySelector('.analytics-filters')).toBeNull();
      expect(el.querySelector('[role="tabpanel"]')?.getAttribute('aria-labelledby')).toBe('analytics-tab-flow');
      expect(flowGet).toHaveBeenCalledTimes(1);
      expect(flowGet.mock.calls[0][0].jobId).toBe('a');
    });

    it('switches to the Stage time tab and back to Reports without reloading the dashboard', () => {
      jobs = of([job('a')]);
      const c = create();
      lastFixture.detectChanges();
      const callsBefore = api['apiV1AnalyticsFunnelGet'].mock.calls.length;

      tabButtons()[2].click();
      lastFixture.detectChanges();
      expect((lastFixture.nativeElement as HTMLElement).querySelector('app-stage-time-report')).not.toBeNull();

      c.selectTab('reports');
      lastFixture.detectChanges();
      expect((lastFixture.nativeElement as HTMLElement).querySelector('app-stage-time-report')).toBeNull();
      expect(api['apiV1AnalyticsFunnelGet'].mock.calls.length).toBe(callsBefore);
    });

    it('moves between tabs with the arrow keys and keeps only the selected tab in the tab order', () => {
      const c = create();
      lastFixture.detectChanges();

      tabButtons()[0].dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight', cancelable: true }));
      expect(c.tab()).toBe('flow');
      tabButtons()[1].dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowLeft', cancelable: true }));
      tabButtons()[0].dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowLeft', cancelable: true }));
      expect(c.tab()).toBe('owner'); // the arrow wraps round from the first tab to the last
      lastFixture.detectChanges();
      expect(tabButtons().map((b) => b.getAttribute('tabindex'))).toEqual(['-1', '-1', '-1', '-1', '-1', '-1', '-1', '-1', '0']);
    });

    it('opens the Source yield tab (and only then asks for its report), and the two source reports link to each other', () => {
      const c = create();
      lastFixture.detectChanges();
      const el = lastFixture.nativeElement as HTMLElement;

      // From the Source effectiveness card on the Reports tab (the cards show once the reports have settled).
      expect(el.querySelector('[data-testid="open-source-yield"]')).toBeNull();
      for (const m of REPORT_METHODS) {
        if (m !== 'apiV1AnalyticsApplicationDropOffGet') subjects[m].error(new Error('x'));
      }
      lastFixture.detectChanges();
      (el.querySelector('[data-testid="open-source-yield"]') as HTMLButtonElement | null)?.click();
      lastFixture.detectChanges();

      expect(c.tab()).toBe('source-yield');
      expect(tabButtons().map((b) => b.getAttribute('aria-selected'))).toEqual(['false', 'false', 'false', 'true', 'false', 'false', 'false', 'false', 'false']);
      expect(el.querySelector('[role="tabpanel"]')?.getAttribute('aria-labelledby')).toBe('analytics-tab-source-yield');
      expect(yieldGet).toHaveBeenCalledTimes(1);

      // ...and back again.
      (el.querySelector('[data-testid="yield-open-effectiveness"]') as HTMLButtonElement).click();
      lastFixture.detectChanges();
      expect(c.tab()).toBe('reports');
    });

    it('opens the Team tab, and only then asks for the recruiter conversion report', () => {
      const c = create();
      lastFixture.detectChanges();
      const el = lastFixture.nativeElement as HTMLElement;
      expect(teamGet).not.toHaveBeenCalled();

      tabButtons()[4].click();
      lastFixture.detectChanges();

      expect(c.tab()).toBe('team');
      expect(tabButtons().map((b) => b.getAttribute('aria-selected'))).toEqual(['false', 'false', 'false', 'false', 'true', 'false', 'false', 'false', 'false']);
      expect(el.querySelector('app-team-report')).not.toBeNull();
      expect(el.querySelector('[role="tabpanel"]')?.getAttribute('aria-labelledby')).toBe('analytics-tab-team');
      expect(teamGet).toHaveBeenCalledTimes(1);
      // The Reports tab's own filter bar does not show on this tab.
      expect(el.querySelector('.analytics-filters')).toBeNull();
    });

    it('offers the Spread tab only with ViewRates, and only then asks for the report', () => {
      create();
      lastFixture.detectChanges();
      expect(tabButtons().map((b) => b.id)).not.toContain('analytics-tab-spread');
      TestBed.resetTestingModule();

      viewRates = true;
      const c = create();
      lastFixture.detectChanges();
      const el = lastFixture.nativeElement as HTMLElement;
      expect(tabButtons().map((b) => b.id)).toContain('analytics-tab-spread');
      expect(spreadGet).not.toHaveBeenCalled();

      tabButtons()[9].click();
      lastFixture.detectChanges();

      expect(c.tab()).toBe('spread');
      expect(el.querySelector('app-spread-report')).not.toBeNull();
      expect(el.querySelector('[role="tabpanel"]')?.getAttribute('aria-labelledby')).toBe('analytics-tab-spread');
      expect(spreadGet).toHaveBeenCalledTimes(1);
    });

    it('keeps Spread last: Owner comes after Time to fill and before Spread (Chunk 64a)', () => {
      viewRates = true;
      create();
      lastFixture.detectChanges();
      expect(tabButtons().map((b) => b.id).slice(-3)).toEqual(['analytics-tab-time-to-fill', 'analytics-tab-owner', 'analytics-tab-spread']);
    });

    it('opens the Owner tab, and only then asks for heads on billing; revenue only with ViewRates (Chunk 64a)', () => {
      const c = create();
      lastFixture.detectChanges();
      const el = lastFixture.nativeElement as HTMLElement;
      expect(headsGet).not.toHaveBeenCalled();

      tabButtons()[8].click();
      lastFixture.detectChanges();

      expect(c.tab()).toBe('owner');
      expect(el.querySelector('app-owner-tab')).not.toBeNull();
      expect(el.querySelector('[role="tabpanel"]')?.getAttribute('aria-labelledby')).toBe('analytics-tab-owner');
      expect(headsGet).toHaveBeenCalledTimes(1);
      expect(bookedGpGet).not.toHaveBeenCalled();
      expect(el.querySelector('[data-testid="owner-gp-card"]')).toBeNull();
      TestBed.resetTestingModule();

      viewRates = true;
      create().selectTab('owner');
      lastFixture.detectChanges();
      expect(bookedGpGet).toHaveBeenCalledTimes(1);
      expect((lastFixture.nativeElement as HTMLElement).querySelector('[data-testid="owner-gp-card"]')).not.toBeNull();
    });

    it('writes the tab to the address with replaceUrl, and leaves the first tab out of it (Chunk 64a)', () => {
      const c = create();
      c.selectTab('owner');
      expect(navigateSpy).toHaveBeenLastCalledWith([], expect.objectContaining({ queryParams: { tab: 'owner' }, queryParamsHandling: 'merge', replaceUrl: true }));
      c.selectTab('reports');
      expect(navigateSpy).toHaveBeenLastCalledWith([], expect.objectContaining({ queryParams: { tab: null }, replaceUrl: true }));
    });

    it('opens on the tab named by ?tab= when the viewer is offered it (Chunk 64a)', () => {
      routeTab = 'owner';
      const c = create();
      lastFixture.detectChanges();
      expect(c.tab()).toBe('owner');
      expect(tabButtons()[8].getAttribute('aria-selected')).toBe('true');
      expect((lastFixture.nativeElement as HTMLElement).querySelector('app-owner-tab')).not.toBeNull();
      expect(navigateSpy).not.toHaveBeenCalled();
    });

    it('ignores ?tab= for an unknown tab and for Spread without ViewRates (Chunk 64a)', () => {
      routeTab = 'spread';
      expect(create().tab()).toBe('reports');
      TestBed.resetTestingModule();
      routeTab = 'nonsense';
      expect(create().tab()).toBe('reports');
      TestBed.resetTestingModule();
      viewRates = true;
      routeTab = 'spread';
      expect(create().tab()).toBe('spread');
    });

    it('never renders the Spread panel without ViewRates, even if the tab is forced', () => {
      const c = create();
      c.selectTab('spread');
      lastFixture.detectChanges();

      expect((lastFixture.nativeElement as HTMLElement).querySelector('app-spread-report')).toBeNull();
      expect(spreadGet).not.toHaveBeenCalled();
    });

    it('opens the Cross-tab tab, and only then asks for the report', () => {
      const c = create();
      lastFixture.detectChanges();
      const el = lastFixture.nativeElement as HTMLElement;
      expect(crossTabGet).not.toHaveBeenCalled();

      tabButtons()[6].click();
      lastFixture.detectChanges();

      expect(c.tab()).toBe('cross-tab');
      expect(el.querySelector('app-cross-tab-report')).not.toBeNull();
      expect(el.querySelector('[role="tabpanel"]')?.getAttribute('aria-labelledby')).toBe('analytics-tab-cross-tab');
      expect(crossTabGet).toHaveBeenCalledTimes(1);
      expect(el.querySelector('.analytics-filters')).toBeNull();
    });

    it('opens the Time to fill tab, and only then asks for the control chart', () => {
      const c = create();
      lastFixture.detectChanges();
      const el = lastFixture.nativeElement as HTMLElement;
      expect(timeToFillGet).not.toHaveBeenCalled();

      tabButtons()[7].click();
      lastFixture.detectChanges();

      expect(c.tab()).toBe('time-to-fill');
      expect(el.querySelector('app-time-to-fill-report')).not.toBeNull();
      expect(el.querySelector('[role="tabpanel"]')?.getAttribute('aria-labelledby')).toBe('analytics-tab-time-to-fill');
      expect(timeToFillGet).toHaveBeenCalledTimes(1);
      expect(el.querySelector('.analytics-filters')).toBeNull();
    });

    it('opens the Demand tab, and only then asks for the demand grid and the openings flow', () => {
      const c = create();
      lastFixture.detectChanges();
      const el = lastFixture.nativeElement as HTMLElement;
      expect(demandGet).not.toHaveBeenCalled();
      expect(openingsFlowGet).not.toHaveBeenCalled();

      tabButtons()[5].click();
      lastFixture.detectChanges();

      expect(c.tab()).toBe('demand');
      expect(tabButtons().map((b) => b.getAttribute('aria-selected'))).toEqual(['false', 'false', 'false', 'false', 'false', 'true', 'false', 'false', 'false']);
      expect(el.querySelector('app-demand-report')).not.toBeNull();
      expect(el.querySelector('[role="tabpanel"]')?.getAttribute('aria-labelledby')).toBe('analytics-tab-demand');
      expect(demandGet).toHaveBeenCalledTimes(1);
      expect(openingsFlowGet).toHaveBeenCalledTimes(1);
      expect(el.querySelector('.analytics-filters')).toBeNull();
    });
  });

  describe('loading skeleton', () => {
    it('renders labelled skeleton regions (and no report widgets) while reports load, then removes them', () => {
      const c = create();
      lastFixture.detectChanges();
      const el = lastFixture.nativeElement as HTMLElement;
      const labels = Array.from(el.querySelectorAll('[aria-busy="true"]')).map((n) => n.getAttribute('aria-label'));
      expect(labels).toEqual([
        'Loading cohort reports',
        'Loading key metrics',
        'Loading activity reports',
        'Loading snapshot reports',
      ]);
      expect(el.querySelector('h1')?.textContent).toContain('Recruiting Analytics');
      expect(el.querySelector('.widget-card__title')).toBeNull();

      for (const m of REPORT_METHODS) {
        if (m !== 'apiV1AnalyticsApplicationDropOffGet') subjects[m].error(new Error('x'));
      }
      expect(c.loading()).toBe(false);
      lastFixture.detectChanges();
      expect(el.querySelector('[aria-busy="true"]')).toBeNull();
    });
  });

  describe('loadAll', () => {
    it('kicks off nine reports and skips drop-off when there is no job to scope to', () => {
      const c = create();
      expect(c.loading()).toBe(true);
      for (const m of REPORT_METHODS) {
        expect(api[m]).toHaveBeenCalledTimes(m === 'apiV1AnalyticsApplicationDropOffGet' ? 0 : 1);
      }
      expect(c.dropOff()).toBeNull();
    });

    it('stays loading until every call has settled, then clears', () => {
      const c = create();
      const pending = REPORT_METHODS.filter((m) => m !== 'apiV1AnalyticsApplicationDropOffGet');
      pending.slice(0, -1).forEach((m) => subjects[m].next({}));
      expect(c.loading()).toBe(true);
      subjects[pending[pending.length - 1]].error(new Error('x'));
      expect(c.loading()).toBe(false);
    });

    it('stores each report and nulls it when its call fails', () => {
      const c = create();
      const funnel = { stages: [] };
      subjects['apiV1AnalyticsFunnelGet'].next(funnel);
      expect(c.funnel()).toBe(funnel);
      subjects['apiV1AnalyticsOfferAcceptanceGet'].error(new Error('boom'));
      expect(c.offerAcceptance()).toBeNull();
    });

    it('scopes drop-off to the first job when none is selected and waits for ten calls', () => {
      jobs = of([job('a'), job('b')]);
      const c = create();
      expect(api['apiV1AnalyticsApplicationDropOffGet']).toHaveBeenCalledWith({ jobId: 'a' });
      expect(c.jobs().length).toBe(2);
      expect(c.loading()).toBe(true);
    });

    it('fetches drop-off exactly once and keeps loading until all ten calls settle (jobs already available)', () => {
      jobs = of([job('a'), job('b')]);
      const c = create();
      const dropOff = 'apiV1AnalyticsApplicationDropOffGet';
      expect(api[dropOff]).toHaveBeenCalledTimes(1);
      const others = REPORT_METHODS.filter((m) => m !== dropOff);
      others.forEach((m) => subjects[m].next({}));
      // Nine of ten settled: the drop-off is still in flight.
      expect(c.loading()).toBe(true);
      subjects[dropOff].next({});
      expect(c.loading()).toBe(false);
    });

    it('tracks a drop-off requested after the job list arrives late as one more in-flight call', () => {
      const late = new Subject<Job[]>();
      jobs = late.asObservable();
      const c = create();
      const dropOff = 'apiV1AnalyticsApplicationDropOffGet';
      const others = REPORT_METHODS.filter((m) => m !== dropOff);
      others.forEach((m) => subjects[m].next({}));
      expect(c.loading()).toBe(false);
      late.next([job('a')]);
      expect(api[dropOff]).toHaveBeenCalledTimes(1);
      expect(c.loading()).toBe(true);
      subjects[dropOff].next({});
      expect(c.loading()).toBe(false);
    });

    it('passes the selected job and ISO dates through to filterable reports only', () => {
      const c = create();
      c.selectedJobId.set('j9');
      c.fromDate.set('2026-01-01');
      c.toDate.set('2026-02-01');
      c.onFilterChange();
      const from = new Date('2026-01-01').toISOString();
      const to = new Date('2026-02-01').toISOString();
      expect(api['apiV1AnalyticsFunnelGet']).toHaveBeenLastCalledWith({ jobId: 'j9', from, to });
      expect(api['apiV1AnalyticsTimeInStageGet']).toHaveBeenLastCalledWith({ jobId: 'j9' });
      expect(api['apiV1AnalyticsPipelineCountsGet']).toHaveBeenLastCalledWith({ jobId: 'j9' });
      expect(api['apiV1AnalyticsTimeToFirstPostedGet']).toHaveBeenLastCalledWith({ from, to });
      expect(api['apiV1AnalyticsApplicationDropOffGet']).toHaveBeenLastCalledWith({ jobId: 'j9' });
    });

    it('sends undefined filters when nothing is selected', () => {
      create();
      expect(api['apiV1AnalyticsFunnelGet']).toHaveBeenCalledWith({
        jobId: undefined,
        from: undefined,
        to: undefined,
      });
    });

    it('resetDateRange clears both dates and reloads', () => {
      const c = create();
      c.fromDate.set('2026-01-01');
      c.toDate.set('2026-02-01');
      api['apiV1AnalyticsFunnelGet'].mockClear();
      c.resetDateRange();
      expect(c.fromDate()).toBe('');
      expect(c.toDate()).toBe('');
      expect(api['apiV1AnalyticsFunnelGet']).toHaveBeenCalledWith({
        jobId: undefined,
        from: undefined,
        to: undefined,
      });
    });

    it('a failed job list is non-fatal', () => {
      jobs = throwError(() => ({ status: 500 }));
      const c = create();
      expect(c.jobs()).toEqual([]);
      expect(api['apiV1AnalyticsFunnelGet']).toHaveBeenCalledTimes(1);
    });
  });

  describe('exportParams (Chunk 59c)', () => {
    it('sends the job and dates the dated reports were loaded with', () => {
      const c = create();
      c.selectedJobId.set('job-1');
      c.fromDate.set('2026-10-01');
      c.toDate.set('2026-10-05');
      expect(c.exportParams('funnel')).toEqual({
        Report: 'funnel',
        JobId: 'job-1',
        From: new Date('2026-10-01').toISOString(),
        To: new Date('2026-10-05').toISOString(),
      });
    });

    it('sends no dates for the as-of-now and drop-off tables, and no job when none is chosen', () => {
      const c = create();
      c.fromDate.set('2026-10-01');
      for (const report of ['pipeline-counts', 'time-in-stage', 'stalled-tickets', 'application-drop-off']) {
        const p = c.exportParams(report);
        expect(p['From']).toBeUndefined();
        expect(p['To']).toBeUndefined();
      }
      expect(c.exportParams('funnel')['JobId']).toBeUndefined();
    });

    it('scopes drop-off to the first job like its card does', () => {
      jobs = of([{ id: 'first' } as Job, { id: 'second' } as Job]);
      const c = create();
      expect(c.exportParams('application-drop-off')['JobId']).toBe('first');
      c.selectedJobId.set('second');
      expect(c.exportParams('application-drop-off')['JobId']).toBe('second');
    });
  });

  describe('report catalog', () => {
    it('uses the fallback classification until the catalog resolves', () => {
      const c = create();
      expect(c.reportTypeOf('funnel')).toBe(ReportTypeConstants.Cohort);
      expect(c.reportTypeOf('time-in-stage')).toBe(ReportTypeConstants.Snapshot);
      expect(c.reportTypeOf('hires-over-time')).toBe(ReportTypeConstants.Activity);
      expect(c.reportTypeOf('unknown-report')).toBeNull();
    });

    it('prefers the fetched catalog entry over the fallback', () => {
      catalog = of({ items: [{ reportName: 'funnel', reportType: ReportTypeConstants.Snapshot }] });
      const c = create();
      expect(c.reportTypeOf('funnel')).toBe(ReportTypeConstants.Snapshot);
      expect(c.isReportType('funnel', ReportTypeConstants.Snapshot)).toBe(true);
      expect(c.isReportType('funnel', ReportTypeConstants.Cohort)).toBe(false);
      // Not in the fetched catalog -> still falls back.
      expect(c.reportTypeOf('time-in-stage')).toBe(ReportTypeConstants.Snapshot);
    });

    it('tolerates a catalog with no items and a failing catalog call', () => {
      catalog = of({});
      expect(create().reportCatalog()).toEqual([]);
      TestBed.resetTestingModule();
      catalog = throwError(() => ({ status: 500 }));
      expect(create().reportTypeOf('funnel')).toBe(ReportTypeConstants.Cohort);
    });
  });

  describe('formatters', () => {
    it('formatPercent', () => {
      const c = create();
      expect(c.formatPercent(0.1234)).toBe('12.3%');
      expect(c.formatPercent(0)).toBe('0.0%');
      expect(c.formatPercent(1)).toBe('100.0%');
      expect(c.formatPercent(null)).toBe('Insufficient data');
      expect(c.formatPercent(undefined)).toBe('Insufficient data');
    });

    it('formatDays', () => {
      const c = create();
      expect(c.formatDays(3.14159)).toBe('3.1 days');
      expect(c.formatDays(0)).toBe('0.0 days');
      expect(c.formatDays(null)).toBe('—');
      expect(c.formatDays(undefined)).toBe('—');
    });

    it('formatRating', () => {
      const c = create();
      expect(c.formatRating(4.25)).toBe('4.3');
      expect(c.formatRating(0)).toBe('0.0');
      expect(c.formatRating(null)).toBe('—');
    });

    it.each([
      [StageKindConstants.Active, 'Active', 'kind-badge--active'],
      [StageKindConstants.Hired, 'Hired', 'kind-badge--hired'],
      [StageKindConstants.Rejected, 'Rejected', 'kind-badge--rejected'],
      [StageKindConstants.Withdrawn, 'Withdrawn', 'kind-badge--withdrawn'],
      [StageKindConstants.OnHold, 'On Hold', 'kind-badge--on-hold'],
      [null, 'Stage', 'kind-badge--default'],
      [undefined, 'Stage', 'kind-badge--default'],
    ])('getStageKindBadge(%s)', (kind, label, className) => {
      expect(create().getStageKindBadge(kind)).toEqual({ label, className });
    });
  });
});
