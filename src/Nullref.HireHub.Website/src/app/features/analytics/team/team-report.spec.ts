import { signal } from '@angular/core';
import { HelpPreferencesService } from '../../../shared/tours/help-preferences.service';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Subject, of, throwError } from 'rxjs';
import { DeskMetricConstants as M } from '../../../api/models/desk-metric-constants';
import { RecruiterConversionReportModel } from '../../../api/models/recruiter-conversion-report-model';
import { RecruiterConversionRowModel } from '../../../api/models/recruiter-conversion-row-model';
import { ReportTypeConstants } from '../../../api/models/report-type-constants';
import { AnalyticsService } from '../../../api/services/analytics.service';
import { addDays } from '../flow/date-range';
import { TeamReportComponent } from './team-report';

const steps = [M.Submittals, M.Interviews, M.Offers, M.Starts].map((step) => ({ step, name: step, description: `About ${step}` }));

const row = (name: string, counts: number[], speed: number | null = null, speedCount = 0): RecruiterConversionRowModel => ({
  recruiterUserId: `id-${name}`,
  name,
  isUnassigned: false,
  submittalCount: counts[0],
  isSuppressed: false,
  stepCounts: counts,
  placementCount: counts[3],
  submitToInterviewRatio: Math.round((counts[1] / counts[0]) * 1000) / 1000,
  targets: [],
  speedToSubmitDays: speed,
  speedToSubmitCount: speedCount,
});

const report = (over: Partial<RecruiterConversionReportModel> = {}): RecruiterConversionReportModel => ({
  reportType: ReportTypeConstants.Activity,
  from: '2026-07-06',
  to: '2026-10-03',
  minimumSampleSize: 5,
  steps,
  teamStepCounts: [34, 15, 6, 4],
  teamSubmitToInterviewRatio: 0.441,
  teamSpeedToSubmitDays: 1.46,
  hasTargets: false,
  recruiters: [
    row('Ann', [20, 12, 4, 3], 0.9, 12),
    row('Ben', [10, 2, 1, 1], null, 3),
    { recruiterUserId: 'id-Cy', name: 'Cy', isUnassigned: false, submittalCount: 4, isSuppressed: true, stepCounts: [], placementCount: null, submitToInterviewRatio: null, targets: [], speedToSubmitCount: 2 },
  ],
  ...over,
});

describe('TeamReportComponent', () => {
  let teamGet: ReturnType<typeof vi.fn>;
  let fixture: ComponentFixture<TeamReportComponent>;
  const el = () => fixture.nativeElement as HTMLElement;
  const text = (selector: string) => el().querySelector(selector)?.textContent?.replace(/\s+/g, ' ').trim();
  const click = (testId: string) => {
    (el().querySelector(`[data-testid="${testId}"]`) as HTMLButtonElement).click();
    fixture.detectChanges();
  };

  function create(result: unknown = of(report())) {
    teamGet = vi.fn(() => result);
    TestBed.configureTestingModule({
      imports: [TeamReportComponent],
      providers: [{ provide: HelpPreferencesService, useValue: { hintsEnabled: signal(true) } }, { provide: AnalyticsService, useValue: { apiV1AnalyticsRecruiterConversionGet: teamGet } }],
    });
    fixture = TestBed.createComponent(TeamReportComponent);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  it('requests the trailing 90 days when it opens, and the 90 days toggle is on', () => {
    create();

    expect(teamGet).toHaveBeenCalledTimes(1);
    const params = teamGet.mock.calls[0][0];
    expect(params.to).toBe(new Date().toISOString().slice(0, 10));
    expect(addDays(params.to, -89)).toBe(params.from);
    expect((el().querySelector('[data-testid="team-preset-90"]') as HTMLElement).getAttribute('aria-pressed')).toBe('true');
    expect((el().querySelector('[data-testid="team-preset-30"]') as HTMLElement).getAttribute('aria-pressed')).toBe('false');
  });

  it('asks again for the last 30 days when that is chosen, and not again when the same range is clicked', () => {
    create();

    click('team-preset-30');

    expect(teamGet).toHaveBeenCalledTimes(2);
    const params = teamGet.mock.calls[1][0];
    expect(addDays(params.to, -29)).toBe(params.from);
    expect((el().querySelector('[data-testid="team-preset-30"]') as HTMLElement).getAttribute('aria-pressed')).toBe('true');
    expect(text('.flow-subtitle')).toContain('in the last 30 days');

    click('team-preset-30');
    expect(teamGet).toHaveBeenCalledTimes(2);
  });

  it('shows the funnel chart with a row per recruiter, the ratio at the end of each row and the one-sentence summary', () => {
    create();

    expect(el().querySelector('app-funnel-bars-chart')).not.toBeNull();
    expect(el().querySelectorAll('.fbc__row').length).toBe(3);
    expect(Array.from(el().querySelectorAll('.fbc__end')).map((t) => t.textContent?.trim())).toEqual(['60% to interview', '20% to interview', 'withheld']);
    expect(text('[data-testid="fbc-summary"]')).toContain('Ann has the highest submit-to-interview ratio (60%) and Ben the lowest (20%)');
  });

  it('says what the chart does not measure and that it is not a ranking', () => {
    create();

    const caution = text('[data-testid="team-caution"]')!;
    expect(caution).toContain('not a ranking');
    expect(caution).toContain('how hard a job is to fill');
    expect(caution).toContain('mix of specialties');
  });

  it('explains the withheld recruiters under the chart', () => {
    create();

    expect(text('[data-testid="team-suppressed-note"]')).toContain('fewer than 5 submittals show only that number');
  });

  it('switches to a table of the same numbers and back, saying which view is on', () => {
    create();
    const diagram = () => el().querySelector('[data-testid="team-view-diagram"]') as HTMLButtonElement;
    const table = () => el().querySelector('[data-testid="team-view-table"]') as HTMLButtonElement;
    expect(diagram().getAttribute('aria-pressed')).toBe('true');

    table().click();
    fixture.detectChanges();

    expect(table().getAttribute('aria-pressed')).toBe('true');
    expect(el().querySelector('app-funnel-bars-chart')).toBeNull();
    expect(text('[data-testid="team-summary"]')).toContain('34 submittals between');
    const head = Array.from(el().querySelectorAll('[data-testid="team-table"] thead th')).map((c) => c.textContent?.trim());
    expect(head).toEqual(['Recruiter', 'Submittals', 'Interviews', 'Offers', 'Starts', 'Submit to interview', 'Speed to submit']);
    const rows = Array.from(el().querySelectorAll('[data-testid="team-table"] tbody tr')).map((r) =>
      Array.from(r.querySelectorAll('th,td')).map((c) => c.textContent?.replace(/\s+/g, ' ').trim()),
    );
    expect(rows[0]).toEqual(['Ann', '20', '12', '4', '3', '60%', '0.9 days']);
    expect(rows[1][6]).toBe('<5');
    expect(el().querySelector('[data-testid="team-speed-header"]')?.getAttribute('title')).toContain('first submittal');
    expect(rows[2]).toEqual(['Cy', '4', 'Fewer than 5 submittals: results withheld']);
    const foot = Array.from(el().querySelectorAll('[data-testid="team-table"] tfoot th, [data-testid="team-table"] tfoot td')).map((c) => c.textContent?.trim());
    expect(foot).toEqual(['Whole team', '34', '15', '6', '4', '44%', '1.5 days']);

    diagram().click();
    fixture.detectChanges();
    expect(el().querySelector('app-funnel-bars-chart')).not.toBeNull();
    expect(el().querySelector('[data-testid="team-table"]')).toBeNull();
  });

  it('keeps the chart when only the dates change: a stale chart stays until the new report arrives', () => {
    const second = new Subject<RecruiterConversionReportModel>();
    teamGet = vi.fn().mockReturnValueOnce(of(report())).mockReturnValueOnce(second);
    TestBed.configureTestingModule({
      imports: [TeamReportComponent],
      providers: [{ provide: HelpPreferencesService, useValue: { hintsEnabled: signal(true) } }, { provide: AnalyticsService, useValue: { apiV1AnalyticsRecruiterConversionGet: teamGet } }],
    });
    fixture = TestBed.createComponent(TeamReportComponent);
    fixture.detectChanges();

    click('team-preset-30');
    expect(el().querySelector('app-funnel-bars-chart')).not.toBeNull();
    expect(el().querySelector('.flow-frame--stale')).not.toBeNull();

    second.next(report({ recruiters: [row('Dee', [9, 3, 1, 1])], teamStepCounts: [9, 3, 1, 1], teamSubmitToInterviewRatio: 0.333 }));
    fixture.detectChanges();
    expect(el().querySelectorAll('.fbc__row').length).toBe(1);
    expect(el().querySelector('.flow-frame--stale')).toBeNull();
  });

  it('shows the unassigned row with its own note', () => {
    create(of(report({ recruiters: [row('Ann', [20, 12, 4, 3]), { ...row('Unassigned', [6, 3, 1, 0]), recruiterUserId: null, isUnassigned: true }] })));

    expect(el().querySelector('[data-testid="fbc-row-unassigned"]')).not.toBeNull();
    expect(text('[data-testid="team-unassigned-note"]')).toContain('no recruiter on record');
  });

  it('says so when nobody has any movement in the range, and still shows the caution', () => {
    create(of(report({ recruiters: [], teamStepCounts: [0, 0, 0, 0], teamSubmitToInterviewRatio: null })));

    expect(text('[data-testid="team-empty"]')).toContain('No submittals, interviews, offers or starts');
    expect(el().querySelector('app-funnel-bars-chart')).toBeNull();
    expect(el().querySelector('[data-testid="team-caution"]')).not.toBeNull();
  });

  it('shows an error with a role of alert when the report cannot be loaded', () => {
    create(throwError(() => new Error('boom')));

    const error = el().querySelector('[data-testid="team-error"]');
    expect(error?.getAttribute('role')).toBe('alert');
    expect(error?.textContent).toContain('could not be loaded');
    expect(el().querySelector('app-funnel-bars-chart')).toBeNull();
  });

  it('shows a loading skeleton while the first report is on its way', () => {
    create(new Subject());

    expect(el().querySelector('[aria-busy="true"]')).not.toBeNull();
    expect(el().querySelector('app-funnel-bars-chart')).toBeNull();
  });

  it('ignores a slow answer for a range that is no longer the chosen one', () => {
    const first = new Subject<RecruiterConversionReportModel>();
    const secondResult = report({ recruiters: [row('Dee', [9, 3, 1, 1])] });
    teamGet = vi.fn().mockReturnValueOnce(first).mockReturnValueOnce(of(secondResult));
    TestBed.configureTestingModule({
      imports: [TeamReportComponent],
      providers: [{ provide: HelpPreferencesService, useValue: { hintsEnabled: signal(true) } }, { provide: AnalyticsService, useValue: { apiV1AnalyticsRecruiterConversionGet: teamGet } }],
    });
    fixture = TestBed.createComponent(TeamReportComponent);
    fixture.detectChanges();
    click('team-preset-30');

    first.next(report());
    fixture.detectChanges();

    expect(Array.from(el().querySelectorAll('.fbc__name')).map((t) => t.textContent?.trim())).toEqual(['Dee']);
  });

  it('offers a CSV export of the trailing range on screen (Chunk 59c)', () => {
    const c = create();
    const p = c.exportParams();
    expect(p['Report']).toBe('recruiter-conversion');
    expect(p['From']).toBe(addDays(p['To'] as string, -89));
    expect(el().querySelector('app-export-csv-button')).not.toBeNull();
  });

  it('draws no "against target" table when no target is set (Chunk 62b)', () => {
    create();
    expect(el().querySelector('[data-testid="team-targets"]')).toBeNull();
  });

  it('draws the "against target" table with result / target and the percent in words, in both views (Chunk 62b)', () => {
    const progress = (metric: M, target: number, actual: number | null, percentOfTarget: number | null) => ({ metric, perWeek: 14, target, isPersonal: false, actual, percentOfTarget });
    const ann = { ...row('Ann', [20, 12, 4, 3]), targets: [progress(M.Submittals, 42.86, 20, 47), progress(M.Starts, 2, 3, 150)] };
    const cy = { recruiterUserId: 'id-Cy', name: 'Cy', isUnassigned: false, submittalCount: 4, isSuppressed: true, stepCounts: [], placementCount: null, submitToInterviewRatio: null, targets: [progress(M.Submittals, 42.86, null, null)], speedToSubmitCount: 0 };
    create(of(report({ hasTargets: true, recruiters: [ann, cy] })));

    expect(el().querySelector('[data-testid="team-targets"]')).not.toBeNull();
    const head = Array.from(el().querySelectorAll('[data-testid="team-targets-table"] thead th')).map((c) => c.textContent?.trim());
    expect(head).toEqual(['Recruiter', 'Submittals: result / target', 'Interviews: result / target', 'Offers: result / target', 'Starts: result / target']);
    const rows = Array.from(el().querySelectorAll('[data-testid="team-targets-table"] tbody tr')).map((r) => Array.from(r.querySelectorAll('th,td')));
    const visible = (cell: Element) => (cell.querySelector('.font-mono')?.textContent ?? '') + '|' + (cell.querySelector('.team-targets__percent')?.textContent?.replace(/\s+/g, ' ').trim() ?? '');
    expect(visible(rows[0][1])).toBe('20 / 42.86|47% of target');
    expect(visible(rows[0][2])).toBe('—|');
    expect(visible(rows[0][4])).toBe('3 / 2|✓ 150% of target');
    expect(visible(rows[1][1])).toBe('target 42.86|');

    click('team-view-table');
    expect(el().querySelector('[data-testid="team-targets-table"]')).not.toBeNull();
  });

  it('draws a dashed tick on each step with a target and says so in the summary and the legend (Chunk 62c)', () => {
    const progress = (metric: M, target: number) => ({ metric, perWeek: 14, target, isPersonal: false, actual: 20, percentOfTarget: 47 });
    const ann = { ...row('Ann', [20, 12, 4, 3]), targets: [progress(M.Submittals, 42.86), progress(M.Starts, 2)] };
    create(of(report({ hasTargets: true, recruiters: [ann] })));

    expect(el().querySelectorAll('[data-testid="fbc-goal"]')).toHaveLength(2);
    expect(Array.from(el().querySelectorAll('.fbc__count')).map((t) => t.textContent?.trim())).toContain('20, target 42.86');
    expect(el().querySelector('[data-testid="fbc-goal-key"]')).not.toBeNull();
    expect(el().querySelector('[data-testid="fbc-summary"]')?.textContent).toContain('Dashed ticks on the bars');
    expect(el().querySelector('[data-testid="fbc-row-id-Ann"]')?.getAttribute('aria-label')).toContain('Targets for the range: submittals 42.86, starts 2.');
  });

  it('draws no tick without targets (Chunk 62c)', () => {
    create();
    expect(el().querySelector('[data-testid="fbc-goal"]')).toBeNull();
  });
});
