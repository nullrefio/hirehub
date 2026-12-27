import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { Subject, of, throwError } from 'rxjs';
import { ReportTypeConstants } from '../../../api/models/report-type-constants';
import { TimeToFillChartReportModel } from '../../../api/models/time-to-fill-chart-report-model';
import { AnalyticsService } from '../../../api/services/analytics.service';
import { TimeToFillReportComponent } from './time-to-fill-report';

type Point = TimeToFillChartReportModel['points'][number];
const point = (i: number, days: number, over: Partial<Point> = {}): Point => ({
  ticketId: `ticket-${i}`,
  hireDate: `2026-03-${String(i + 1).padStart(2, '0')}`,
  days,
  basis: 'Applied',
  isOutlier: false,
  ...over,
});

const report = (over: Partial<TimeToFillChartReportModel> = {}): TimeToFillChartReportModel => {
  const points = over.points ?? [point(0, 10), point(1, 12), point(2, 11), point(3, 14, { basis: 'Submitted' }), point(4, 300, { isOutlier: true }), point(5, 13)];
  return {
    reportType: ReportTypeConstants.Activity,
    from: '2026-03-01',
    to: '2026-03-31',
    hireCount: points.length,
    isSuppressed: false,
    minimumSampleSize: 5,
    rollingWindow: 10,
    outlierCount: points.filter((p) => p.isOutlier).length,
    submittedBasisCount: points.filter((p) => p.basis === 'Submitted').length,
    points,
    ...over,
  };
};

describe('TimeToFillReportComponent', () => {
  let get: ReturnType<typeof vi.fn>;
  let fixture: ComponentFixture<TimeToFillReportComponent>;
  let navigate: ReturnType<typeof vi.spyOn>;
  const el = () => fixture.nativeElement as HTMLElement;
  const q = (testId: string) => el().querySelector(`[data-testid="${testId}"]`) as HTMLElement | null;
  const text = (testId: string) => q(testId)?.textContent?.replace(/\s+/g, ' ').trim();
  const dots = () => Array.from(el().querySelectorAll('[data-testid="ttf-dot"]')) as SVGElement[];

  function create() {
    TestBed.configureTestingModule({
      imports: [TimeToFillReportComponent],
      providers: [provideRouter([]), { provide: AnalyticsService, useValue: { apiV1AnalyticsTimeToFillChartGet: get } }],
    });
    navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    fixture = TestBed.createComponent(TimeToFillReportComponent);
    fixture.detectChanges();
  }

  const key = (name: string) => {
    q('ttf-svg')!.dispatchEvent(new KeyboardEvent('keydown', { key: name, cancelable: true, bubbles: true }));
    fixture.detectChanges();
  };

  beforeEach(() => {
    get = vi.fn(() => of(report()));
  });

  it('asks for the last 180 days on load, and for the chosen dates on change', () => {
    create();

    expect(get).toHaveBeenCalledTimes(1);
    const first = get.mock.calls[0][0];
    expect(first.to >= first.from).toBe(true);

    const from = el().querySelector('#ttf-from') as HTMLInputElement;
    from.value = '2026-01-01';
    from.dispatchEvent(new Event('input'));
    fixture.detectChanges();

    expect(get).toHaveBeenCalledTimes(2);
    expect(get.mock.calls[1][0].from).toBe('2026-01-01');
  });

  it('does not ask for a range longer than 366 days and says so', () => {
    create();
    get.mockClear();

    const from = el().querySelector('#ttf-from') as HTMLInputElement;
    from.value = '2020-01-01';
    from.dispatchEvent(new Event('input'));
    fixture.detectChanges();

    expect(get).not.toHaveBeenCalled();
    expect(el().querySelector('[role="alert"]')?.textContent).toContain('at most 366');
  });

  it('draws a dot per hire, a circle from the application and a square from the submittal, with the outlier as a ring', () => {
    create();

    expect(dots()).toHaveLength(6);
    expect(dots().filter((d) => d.tagName.toLowerCase() === 'rect')).toHaveLength(1);
    expect(dots().filter((d) => d.tagName.toLowerCase() === 'circle')).toHaveLength(5);
    expect(dots().filter((d) => d.classList.contains('ttf-dot--outlier'))).toHaveLength(1);
    expect(q('ttf-legend')?.textContent).toContain('Counted from the submittal to the client');
    expect(q('ttf-legend')?.textContent).toContain('Outlier (hollow ring)');
  });

  it('says in a sentence what the chart shows, and repeats it as the SVG description', () => {
    create();

    expect(text('ttf-summary')).toContain('6 hires between 1 Mar and 31 Mar');
    expect(el().querySelector('desc')?.textContent).toContain('6 hires');
    expect(text('ttf-n')).toBe('6 hires in the range');
  });

  it('hides the outliers with the switch, and the summary says so', () => {
    create();

    const toggle = q('ttf-outlier-toggle') as HTMLInputElement;
    toggle.checked = false;
    toggle.dispatchEvent(new Event('change'));
    fixture.detectChanges();

    expect(dots()).toHaveLength(5);
    expect(dots().some((d) => d.classList.contains('ttf-dot--outlier'))).toBe(false);
    expect(text('ttf-summary')).toContain('1 outlier is hidden');
    expect(text('ttf-outlier-count')).toBe('(1 in this range)');
  });

  it('opens the ticket when a dot is clicked', () => {
    create();

    dots()[2].dispatchEvent(new MouseEvent('click', { bubbles: true }));

    expect(navigate).toHaveBeenCalledWith(['/tickets', 'ticket-2']);
  });

  it('reads a hire out with the arrow keys and opens its ticket on Enter', () => {
    create();

    key('ArrowRight');
    key('ArrowRight');

    expect(text('ttf-selected')).toContain('Hired on 2 Mar, 12.0 days from the application.');
    expect(el().querySelector('[data-testid="ttf-selected"] a')?.getAttribute('href')).toBe('/tickets/ticket-1');
    key('Enter');
    expect(navigate).toHaveBeenCalledWith(['/tickets', 'ticket-1']);
    key('Escape');
    expect(text('ttf-selected')).toContain('arrow keys');
  });

  it('shows a data table of the same hires on request, with a link to each ticket', () => {
    create();

    expect(q('ttf-table')).toBeNull();
    q('ttf-table-toggle')!.click();
    fixture.detectChanges();

    const rows = el().querySelectorAll('[data-testid="ttf-table"] tbody tr');
    expect(rows).toHaveLength(6);
    expect(rows[3].textContent).toContain('Submittal to hire');
    expect(rows[4].textContent).toContain('Yes');
    expect(rows[0].querySelector('a')?.getAttribute('href')).toBe('/tickets/ticket-0');
  });

  it('says the line and the band start once ten hires are on show', () => {
    create();

    expect(text('ttf-rolling-note')).toContain('start once 10 hires');
    expect(q('ttf-rolling-line')).toBeNull();
  });

  it('draws the line and the band with ten or more hires', () => {
    get.mockReturnValue(of(report({ points: Array.from({ length: 12 }, (_, i) => point(i, 10 + i)) })));
    create();

    expect(q('ttf-rolling-line')).not.toBeNull();
    expect(q('ttf-band')).not.toBeNull();
    expect(q('ttf-rolling-note')).toBeNull();
  });

  it('shows only the count, and no chart, when there are too few hires', () => {
    get.mockReturnValue(of(report({ isSuppressed: true, hireCount: 3, points: [], outlierCount: 0, submittedBasisCount: 0 })));
    create();

    expect(text('ttf-suppressed')).toContain('Too few hires to chart: 3 hires');
    expect(q('ttf-svg')).toBeNull();
    expect(q('ttf-outlier-toggle')).toBeNull();
  });

  it('says nobody was hired when there are none', () => {
    get.mockReturnValue(of(report({ isSuppressed: true, hireCount: 0, points: [], outlierCount: 0, submittedBasisCount: 0 })));
    create();

    expect(text('ttf-suppressed')).toContain('Nobody was hired');
  });

  it('says so when every hire is an outlier and hidden', () => {
    get.mockReturnValue(of(report({ points: Array.from({ length: 5 }, (_, i) => point(i, 50, { isOutlier: true })) })));
    create();

    const toggle = q('ttf-outlier-toggle') as HTMLInputElement;
    toggle.checked = false;
    toggle.dispatchEvent(new Event('change'));
    fixture.detectChanges();

    expect(q('ttf-all-hidden')).not.toBeNull();
  });

  it('shows an alert when the call fails', () => {
    get.mockReturnValue(throwError(() => new Error('nope')));
    create();

    expect(text('ttf-error')).toContain('could not be loaded');
    expect(q('ttf-svg')).toBeNull();
  });

  it('shows a loading state before the first answer', () => {
    get.mockReturnValue(new Subject());
    create();

    expect(el().querySelector('[aria-busy="true"]')).not.toBeNull();
  });

  it('exports the dates on screen', () => {
    create();

    expect(fixture.componentInstance.exportParams()).toEqual({ Report: 'time-to-fill-chart', From: fixture.componentInstance.from(), To: fixture.componentInstance.to() });
  });
});
