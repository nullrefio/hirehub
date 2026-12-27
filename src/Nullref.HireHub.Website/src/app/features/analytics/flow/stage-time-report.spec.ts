import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { StageKindConstants } from '../../../api/models/stage-kind-constants';
import { StageDurationsReportModel } from '../../../api/models/stage-durations-report-model';
import { AnalyticsService } from '../../../api/services/analytics.service';
import { Job } from '../../../shared/models/job';
import { Pipeline } from '../../../shared/models/pipeline';
import { PipelineService } from '../../../shared/services/pipeline.service';
import { addDays } from './date-range';
import { StageTimeReportComponent } from './stage-time-report';

const job = (id: string, title = 'Staff Nurse', pipelineId = 'p'): Job => ({ id, title, isOpen: true, isConfidential: false, pipelineId, isPosted: false });

const stage = (id: string, name: string, ordinal: number) => ({
  id, pipelineId: 'p', name, ordinal, kind: StageKindConstants.Active, milestone: 'Applied', isSelectionProcedure: false, targetDays: 3,
});

const pipelines = [{ id: 'p', name: 'P', isDefault: true, isActive: true, stages: [stage('s2', 'Interview', 1), stage('s1', 'Screen', 0)] }] as unknown as Pipeline[];

const report = (over: Partial<StageDurationsReportModel> = {}): StageDurationsReportModel => ({
  jobId: 'a',
  stageId: 's1',
  stageName: 'Screen',
  from: '2026-03-01',
  to: '2026-03-31',
  targetDays: 3,
  stayCount: 5,
  isSuppressed: false,
  minimumSampleSize: 5,
  rollingWindow: 10,
  averageDays: 3.2,
  points: [
    { ticketId: 't1', exitDate: '2026-03-02', daysInStage: 1, rollingAverageDays: null },
    { ticketId: 't2', exitDate: '2026-03-05', daysInStage: 2, rollingAverageDays: null },
    { ticketId: 't3', exitDate: '2026-03-10', daysInStage: 3, rollingAverageDays: 2.5 },
    { ticketId: 't4', exitDate: '2026-03-20', daysInStage: 4, rollingAverageDays: 3.5 },
    { ticketId: 't5', exitDate: '2026-03-25', daysInStage: 6, rollingAverageDays: 4.5 },
  ],
  ...over,
});

describe('StageTimeReportComponent', () => {
  let durationsGet: ReturnType<typeof vi.fn>;
  let fixture: ComponentFixture<StageTimeReportComponent>;

  function create(jobs: Job[], result: unknown = of(report())) {
    durationsGet = vi.fn(() => result);
    TestBed.configureTestingModule({
      imports: [StageTimeReportComponent],
      providers: [
        provideRouter([]),
        { provide: AnalyticsService, useValue: { apiV1AnalyticsStageDurationsGet: durationsGet } },
        { provide: PipelineService, useValue: { list: () => of(pipelines) } },
      ],
    });
    fixture = TestBed.createComponent(StageTimeReportComponent);
    fixture.componentRef.setInput('jobs', jobs);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  const el = () => fixture.nativeElement as HTMLElement;

  it('picks the first job and the first stage of its pipeline (by ordinal), then requests the durations', () => {
    const c = create([job('a')]);

    expect(c.stages().map((s) => s.name)).toEqual(['Screen', 'Interview']);
    expect(c.stageId()).toBe('s1');
    const params = durationsGet.mock.calls[0][0];
    expect(params).toMatchObject({ jobId: 'a', stageId: 's1', from: c.from(), to: c.to() });
  });

  it('re-requests for a chosen stage and for changed dates; refuses a range over 180 days', () => {
    const c = create([job('a')]);

    c.onStageChange('s2');
    expect(durationsGet.mock.calls.at(-1)?.[0].stageId).toBe('s2');
    const earlier = addDays(c.to(), -10);
    c.onFromChange(earlier);
    expect(durationsGet.mock.calls.at(-1)?.[0].from).toBe(earlier);

    durationsGet.mockClear();
    c.onFromChange('2025-01-01');
    c.onToChange('2026-03-01');
    fixture.detectChanges();
    expect(durationsGet).not.toHaveBeenCalled();
    expect(el().querySelector('[role="alert"]')?.textContent).toContain('180');
  });

  it('draws a dot per stay, diamonds for stays over the target, and the average, rolling and dashed target lines', () => {
    create([job('a')]);
    fixture.detectChanges();

    expect(el().querySelectorAll('[data-testid="st-dot"]')).toHaveLength(3);      // 1, 2, 3 days: within target 3
    expect(el().querySelectorAll('[data-testid="st-dot-over"]')).toHaveLength(2); // 4 and 6 days
    expect(el().querySelector('[data-testid="st-average-line"]')).not.toBeNull();
    expect(el().querySelector('[data-testid="st-rolling-line"]')).not.toBeNull();
    expect(el().querySelector('[data-testid="st-target-line"]')).not.toBeNull();
    const svgText = el().querySelector('svg.flow-svg')!.textContent!;
    expect(svgText).toContain('Target 3 d');
    expect(el().querySelector('[data-testid="st-target-line-label"]')?.textContent?.trim()).toBe('Target 3 d');
    expect(el().querySelector('[data-testid="st-target-line"]')?.classList.contains('goal-line')).toBe(true);
    expect(svgText).toContain('Average 3.2 d');
  });

  it('names every line and marker in the key, so colour is never the only signal', () => {
    create([job('a')]);
    fixture.detectChanges();

    const legend = el().querySelector('[data-testid="st-legend"]')!.textContent!.replace(/\s+/g, ' ');
    expect(legend).toContain('Stay over target (2)');
    expect(legend).toContain('Average (solid line)');
    expect(legend).toContain('Rolling average of 10 stays');
    expect(legend).toContain('Target (dashed line)');
  });

  it('leaves the target line and its key out for a stage without a target', () => {
    create([job('a')], of(report({ targetDays: null })));
    fixture.detectChanges();

    expect(el().querySelector('[data-testid="st-target-line"]')).toBeNull();
    expect(el().querySelector('[data-testid="st-legend"]')!.textContent).not.toContain('Target');
    expect(el().querySelector('[data-testid="st-n"]')?.textContent).toContain('no target');
  });

  it('says why there is no rolling line when fewer than 10 stays have ended', () => {
    create([job('a')], of(report({ points: report().points!.map((p) => ({ ...p, rollingAverageDays: null })) })));
    fixture.detectChanges();

    expect(el().querySelector('[data-testid="st-rolling-line"]')).toBeNull();
    expect(el().querySelector('[data-testid="st-rolling-note"]')?.textContent).toContain('10 stays');
  });

  it('selects a stay with the keyboard and links to its ticket by id only', () => {
    create([job('a')]);
    fixture.detectChanges();
    const svg = el().querySelector('svg.flow-svg')!;

    svg.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight' }));
    svg.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight' }));
    fixture.detectChanges();

    const selected = el().querySelector('[data-testid="st-selected"]')!;
    expect(selected.textContent).toContain('2.0 days');
    expect(selected.querySelector('a')?.getAttribute('href')).toBe('/tickets/t2');
  });

  it('lists every stay in a data table with a link per ticket and the target comparison in words', () => {
    create([job('a')]);
    fixture.detectChanges();
    (el().querySelector('[data-testid="st-table-toggle"]') as HTMLButtonElement).click();
    fixture.detectChanges();

    const rows = el().querySelectorAll('[data-testid="st-table"] tbody tr');
    expect(rows).toHaveLength(5);
    expect(rows[4].textContent).toContain('Over target');
    expect(rows[0].textContent).toContain('Within target');
    expect(Array.from(rows).map((r) => r.querySelector('a')?.getAttribute('href'))).toEqual(['/tickets/t1', '/tickets/t2', '/tickets/t3', '/tickets/t4', '/tickets/t5']);
  });

  it('explains a suppressed report with N and the threshold, and draws no chart', () => {
    create([job('a')], of(report({ isSuppressed: true, stayCount: 2, points: [], averageDays: null })));

    const text = el().querySelector('[data-testid="st-suppressed"]')!.textContent!.replace(/\s+/g, ' ');
    expect(text).toContain('2 tickets left this stage');
    expect(text).toContain('at least 5');
    expect(el().querySelector('svg.flow-svg')).toBeNull();
  });

  it('explains an empty range, and shows errors', () => {
    create([job('a')], of(report({ isSuppressed: true, stayCount: 0, points: [], averageDays: null })));
    expect(el().querySelector('[data-testid="st-suppressed"]')?.textContent).toContain('No ticket left');

    durationsGet.mockReturnValue(throwError(() => ({ status: 404 })));
    fixture.componentInstance.load();
    fixture.detectChanges();
    expect(el().querySelector('[data-testid="st-error"]')?.textContent).toContain('do not have access');
  });

  it('renders no candidate names anywhere (the payload has none)', () => {
    create([job('a')]);
    fixture.detectChanges();
    (el().querySelector('[data-testid="st-table-toggle"]') as HTMLButtonElement).click();
    fixture.detectChanges();

    expect(el().textContent).not.toMatch(/candidate/i);
  });

  it('shows an empty state without jobs', () => {
    create([]);

    expect(durationsGet).not.toHaveBeenCalled();
    expect(el().querySelector('[data-testid="st-no-jobs"]')).not.toBeNull();
  });

  it('offers a CSV export of the job, stage and dates on screen (Chunk 59c)', () => {
    const c = create([job('a')]);
    expect(c.exportParams()).toEqual({ Report: 'stage-durations', JobId: c.jobId(), StageId: c.stageId(), From: c.from(), To: c.to() });
    expect(fixture.nativeElement.querySelector('app-export-csv-button')).not.toBeNull();
  });
});
