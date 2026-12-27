import { ComponentFixture, TestBed } from '@angular/core/testing';
import { of, throwError } from 'rxjs';
import { StageKindConstants } from '../../../api/models/stage-kind-constants';
import { StageFlowReportModel } from '../../../api/models/stage-flow-report-model';
import { AnalyticsService } from '../../../api/services/analytics.service';
import { Job } from '../../../shared/models/job';
import { addDays } from './date-range';
import { FlowReportComponent } from './flow-report';

const job = (id: string, title = 'Staff Nurse'): Job => ({ id, title, isOpen: true, isConfidential: false, pipelineId: 'p', isPosted: false });

const report = (over: Partial<StageFlowReportModel> = {}): StageFlowReportModel => ({
  jobId: 'a',
  from: '2026-03-01',
  to: '2026-03-03',
  ticketCount: 8,
  isSuppressed: false,
  minimumSampleSize: 5,
  stages: [
    { stageId: 's1', stageName: 'Applied', ordinal: 0, kind: StageKindConstants.Active },
    { stageId: 's2', stageName: 'Interview', ordinal: 1, kind: StageKindConstants.Active },
  ],
  days: [
    { date: '2026-03-01', counts: [5, 0] },
    { date: '2026-03-02', counts: [4, 2] },
    { date: '2026-03-03', counts: [3, 5] },
  ],
  ...over,
});

describe('FlowReportComponent', () => {
  let flowGet: ReturnType<typeof vi.fn>;
  let fixture: ComponentFixture<FlowReportComponent>;

  function create(jobs: Job[], result: unknown = of(report())) {
    flowGet = vi.fn(() => result);
    TestBed.configureTestingModule({
      imports: [FlowReportComponent],
      providers: [{ provide: AnalyticsService, useValue: { apiV1AnalyticsStageFlowGet: flowGet } }],
    });
    fixture = TestBed.createComponent(FlowReportComponent);
    fixture.componentRef.setInput('jobs', jobs);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  const el = () => fixture.nativeElement as HTMLElement;

  it('selects the first job and requests its flow for the trailing 90 days', () => {
    const c = create([job('a'), job('b', 'Other')]);

    expect(c.jobId()).toBe('a');
    expect(flowGet).toHaveBeenCalledTimes(1);
    const params = flowGet.mock.calls[0][0];
    expect(params.jobId).toBe('a');
    expect(params.to).toBe(c.to());
    expect(params.from).toBe(c.from());
  });

  it('shows an explanatory empty state when there are no jobs, and does not call the API', () => {
    create([]);

    expect(flowGet).not.toHaveBeenCalled();
    expect(el().querySelector('[data-testid="flow-no-jobs"]')?.textContent).toContain('no jobs');
  });

  it('re-requests when the job, either date or a preset changes', () => {
    const c = create([job('a'), job('b')]);

    c.onJobChange('b');
    expect(flowGet.mock.calls.at(-1)?.[0].jobId).toBe('b');
    const earlier = addDays(c.to(), -10);
    c.onFromChange(earlier);
    expect(flowGet.mock.calls.at(-1)?.[0].from).toBe(earlier);
    const end = addDays(c.to(), -1);
    c.onToChange(end);
    expect(flowGet.mock.calls.at(-1)?.[0].to).toBe(end);
    c.preset(30);
    expect(c.to()).toBe(new Date().toISOString().slice(0, 10));
    expect(flowGet).toHaveBeenCalledTimes(5);
  });

  it('refuses a range over 180 days with a message and no request', () => {
    const c = create([job('a')]);
    flowGet.mockClear();

    c.onFromChange('2025-01-01');
    c.onToChange('2026-03-01');
    fixture.detectChanges();

    expect(flowGet).not.toHaveBeenCalled();
    expect(el().querySelector('[role="alert"]')?.textContent).toContain('180');
  });

  it('draws one band per stage with a legend that names every stage and its latest count', () => {
    create([job('a')]);
    fixture.detectChanges();

    expect(el().querySelectorAll('.flow-area')).toHaveLength(2);
    const legend = el().querySelector('[data-testid="flow-legend"]')!.textContent!;
    expect(legend).toContain('Applied');
    expect(legend).toContain('Interview');
    expect(legend).toContain('3 now');
    expect(legend).toContain('5 now');
    expect(el().querySelector('[data-testid="flow-n"]')?.textContent).toContain('8 tickets');
  });

  it('gives the chart a text description so it is not colour-only', () => {
    create([job('a')]);
    fixture.detectChanges();

    const svg = el().querySelector('svg.flow-svg')!;
    expect(svg.getAttribute('role')).toBe('img');
    expect(svg.querySelector('desc')?.textContent).toContain('Interview 5');
    expect(svg.querySelector('title')?.textContent).toContain('Staff Nurse');
  });

  it('offers a data table with every day and stage', () => {
    create([job('a')]);
    fixture.detectChanges();
    expect(el().querySelector('[data-testid="flow-table"]')).toBeNull();

    (el().querySelector('[data-testid="flow-table-toggle"]') as HTMLButtonElement).click();
    fixture.detectChanges();

    const rows = el().querySelectorAll('[data-testid="flow-table"] tbody tr');
    expect(rows).toHaveLength(3);
    expect(rows[1].textContent).toContain('2 Mar');
    expect(Array.from(rows[1].querySelectorAll('td')).map((td) => td.textContent!.trim())).toEqual(['4', '2', '6']);
    expect(el().querySelector('[data-testid="flow-table-toggle"]')?.getAttribute('aria-expanded')).toBe('true');
  });

  it('shows the tooltip for the day the keyboard selects, and hides it on Escape', () => {
    create([job('a')]);
    fixture.detectChanges();
    const svg = el().querySelector('svg.flow-svg')!;

    svg.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight' }));
    svg.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight' }));
    fixture.detectChanges();
    const tooltip = el().querySelector('[data-testid="flow-tooltip"]')!;
    expect(tooltip.textContent).toContain('2 Mar');
    expect(tooltip.textContent).toContain('Interview');

    svg.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
    fixture.detectChanges();
    expect(el().querySelector('[data-testid="flow-tooltip"]')).toBeNull();
  });

  it('explains a suppressed report (too few tickets) with N and the threshold, and draws no chart', () => {
    create([job('a')], of(report({ isSuppressed: true, ticketCount: 3, days: [] })));

    const text = el().querySelector('[data-testid="flow-suppressed"]')!.textContent!.replace(/\s+/g, ' ');
    expect(text).toContain('3 tickets were');
    expect(text).toContain('at least 5');
    expect(el().querySelector('svg.flow-svg')).toBeNull();
    expect(el().querySelector('[data-testid="flow-n"]')?.textContent).toContain('3 tickets');
  });

  it('explains a job with no tickets in the range', () => {
    create([job('a')], of(report({ isSuppressed: true, ticketCount: 0, days: [] })));

    expect(el().querySelector('[data-testid="flow-suppressed"]')?.textContent).toContain('No tickets');
  });

  it('shows a clear message when the job is not found or the call fails', () => {
    create([job('a')], throwError(() => ({ status: 404 })));
    expect(el().querySelector('[data-testid="flow-error"]')?.textContent).toContain('do not have access');

    flowGet.mockReturnValue(throwError(() => ({ status: 500 })));
    fixture.componentInstance.load();
    fixture.detectChanges();
    expect(el().querySelector('[data-testid="flow-error"]')?.textContent).toContain('could not be loaded');
  });

  it('renders no candidate names anywhere (the payload has none)', () => {
    create([job('a')]);
    fixture.detectChanges();
    (el().querySelector('[data-testid="flow-table-toggle"]') as HTMLButtonElement).click();
    fixture.detectChanges();

    expect(el().textContent).not.toMatch(/candidate/i);
  });

  it('offers a CSV export of the job and dates on screen (Chunk 59c)', () => {
    const c = create([job('a')]);
    expect(c.exportParams()).toEqual({ Report: 'stage-flow', JobId: 'a', From: c.from(), To: c.to() });
    expect(fixture.nativeElement.querySelector('app-export-csv-button')).not.toBeNull();
  });
});
