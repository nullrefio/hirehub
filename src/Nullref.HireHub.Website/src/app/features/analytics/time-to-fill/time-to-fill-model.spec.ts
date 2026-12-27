import { TimeToFillChartReportModel } from '../../../api/models/time-to-fill-chart-report-model';
import { ReportTypeConstants } from '../../../api/models/report-type-constants';
import {
  TTF_MARGIN,
  TTF_WIDTH,
  buildTimeToFillChart,
  buildTtfTable,
  describeTimeToFill,
  describeTtfPoint,
  nearestTtfIndex,
  rollingStats,
  sampleSd,
  ttfValidateRange,
} from './time-to-fill-model';

type Point = TimeToFillChartReportModel['points'][number];

const point = (i: number, days: number, over: Partial<Point> = {}): Point => ({
  ticketId: `t${i}`,
  hireDate: `2026-03-${String(i + 1).padStart(2, '0')}`,
  days,
  basis: 'Applied',
  isOutlier: false,
  ...over,
});

const report = (points: Point[], over: Partial<TimeToFillChartReportModel> = {}): TimeToFillChartReportModel => ({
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
});

const series = (n: number) => Array.from({ length: n }, (_, i) => point(i, 10 + i));

describe('buildTimeToFillChart', () => {
  it('is null for no report, a suppressed report or no points', () => {
    expect(buildTimeToFillChart(null, true)).toBeNull();
    expect(buildTimeToFillChart(report([], { isSuppressed: true, hireCount: 3 }), true)).toBeNull();
    expect(buildTimeToFillChart(report([]), true)).toBeNull();
  });

  it('puts the first day of the range on the left edge and the last day on the right edge, later hires further right and longer hires higher', () => {
    const model = buildTimeToFillChart(report([point(0, 10), point(29, 40), point(14, 20), point(5, 15), point(9, 12)]), true)!;

    expect(model.points[0].x).toBeCloseTo(TTF_MARGIN.left, 5);
    expect(model.points[1].x).toBeCloseTo(TTF_WIDTH - TTF_MARGIN.right - (1 / 30) * (TTF_WIDTH - TTF_MARGIN.left - TTF_MARGIN.right), 4);
    expect(model.points[2].x).toBeGreaterThan(model.points[0].x);
    expect(model.points[1].y).toBeLessThan(model.points[0].y);
    expect(model.yTicks[0]).toBe(0);
    expect(model.yTicks[model.yTicks.length - 1]).toBeGreaterThanOrEqual(40);
  });

  it('draws no line or band until ten hires are on show, then a line and a band from the tenth', () => {
    expect(buildTimeToFillChart(report(series(9)), true)!.rollingPath).toBe('');
    expect(buildTimeToFillChart(report(series(9)), true)!.bandPath).toBe('');

    const model = buildTimeToFillChart(report(series(12)), true)!;

    expect(model.points.slice(0, 9).every((p) => p.rolling === null)).toBe(true);
    expect(model.points[9].rolling).toBeCloseTo(14.5, 5);
    expect(model.rollingPath.startsWith('M')).toBe(true);
    expect(model.bandPath.endsWith('Z')).toBe(true);
  });

  it('keeps the lower edge of the band at or above zero', () => {
    const wild = [100, 1, 100, 1, 100, 1, 100, 1, 100, 1, 100, 1].map((d, i) => point(i, d));

    const model = buildTimeToFillChart(report(wild), true)!;

    const lowerYs = model.bandPath.slice(1, -1).split('L').map((pair) => Number(pair.split(',')[1]));
    expect(Math.max(...lowerYs)).toBeLessThanOrEqual(TTF_MARGIN.top + 340 - TTF_MARGIN.top - TTF_MARGIN.bottom + TTF_MARGIN.top + 0.01);
  });

  it('hides the outliers on request and works out the line, the band and the average from what is left', () => {
    const pts = [...series(11), point(11, 300, { isOutlier: true })];

    const shown = buildTimeToFillChart(report(pts), true)!;
    const hidden = buildTimeToFillChart(report(pts), false)!;

    expect(shown.points).toHaveLength(12);
    expect(hidden.points).toHaveLength(11);
    expect(hidden.hiddenOutliers).toBe(1);
    expect(shown.hiddenOutliers).toBe(0);
    expect(hidden.averageDays).toBeCloseTo(15, 5);
    expect(shown.averageDays!).toBeGreaterThan(hidden.averageDays!);
    expect(hidden.points.every((p) => !p.isOutlier)).toBe(true);
  });

  it('is null when every hire is an outlier and hidden', () => {
    expect(buildTimeToFillChart(report(Array.from({ length: 5 }, (_, i) => point(i, 10, { isOutlier: true }))), false)).toBeNull();
  });

  it('keeps the basis of each point and counts the submittal-based ones', () => {
    const model = buildTimeToFillChart(report([point(0, 10, { basis: 'Submitted' }), ...series(5).slice(1)]), true)!;

    expect(model.points[0].basis).toBe('Submitted');
    expect(model.submittedCount).toBe(1);
  });
});

describe('rolling statistics', () => {
  it('uses the sample standard deviation and starts at the window', () => {
    expect(sampleSd([2, 4, 4, 4, 5, 5, 7, 9])).toBeCloseTo(2.138, 3);
    expect(sampleSd([5])).toBe(0);
    const stats = rollingStats([1, 2, 3, 4], 3);
    expect(stats[0]).toBeNull();
    expect(stats[1]).toBeNull();
    expect(stats[2]).toEqual({ mean: 2, sd: 1 });
    expect(stats[3]).toEqual({ mean: 3, sd: 1 });
  });
});

describe('nearestTtfIndex', () => {
  it('finds the closest dot, not only a dot under the pointer', () => {
    const model = buildTimeToFillChart(report(series(5)), true)!;

    expect(nearestTtfIndex(model.points, model.points[3].x + 4, model.points[3].y - 4)).toBe(3);
    expect(nearestTtfIndex([], 0, 0)).toBe(-1);
  });
});

describe('words for the chart', () => {
  it('summarises the count, the range, the mean and spread, the latest rolling average and the clocks', () => {
    const model = buildTimeToFillChart(report([...series(11), point(11, 20, { basis: 'Submitted' })]), true)!;

    const text = describeTimeToFill(model);

    expect(text).toContain('12 hires between 1 Mar and 31 Mar');
    expect(text).toContain('on average');
    expect(text).toContain('The average of the last 10 hires shown is');
    expect(text).toContain('1 hire is counted from the submittal to the client (squares)');
    expect(text).toContain('The data table below lists every hire.');
  });

  it('says how many outliers are hidden, or marks them as hollow rings when they are shown', () => {
    const pts = [...series(5), point(5, 300, { isOutlier: true })];

    expect(describeTimeToFill(buildTimeToFillChart(report(pts), false)!)).toContain('1 outlier is hidden and left out of the line and the band');
    expect(describeTimeToFill(buildTimeToFillChart(report(pts), true)!)).toContain('1 hire is an outlier (hollow rings)');
  });

  it('describes one hire in words, with the clock and the outlier flag', () => {
    const model = buildTimeToFillChart(report([point(0, 12.5, { basis: 'Submitted', isOutlier: true }), ...series(5).slice(1)]), true)!;

    expect(describeTtfPoint(model.points[0])).toBe('Hired on 1 Mar, 12.5 days from the submittal to the client (an outlier).');
    expect(describeTtfPoint(model.points[1])).toBe('Hired on 2 Mar, 11.0 days from the application.');
  });

  it('builds a table row per point on show', () => {
    const model = buildTimeToFillChart(report([point(0, 12.5, { basis: 'Submitted' }), ...series(5).slice(1)]), true)!;

    const rows = buildTtfTable(model);

    expect(rows).toHaveLength(5);
    expect(rows[0]).toEqual({ ticketId: 't0', hireDate: '2026-03-01', days: 12.5, basis: 'Submittal to hire', rolling: null, sd: null, outlier: false });
    expect(rows[1].basis).toBe('Application to hire');
  });
});

describe('ttfValidateRange', () => {
  it('accepts up to 366 days and explains anything else', () => {
    expect(ttfValidateRange('2026-01-01', '2026-12-31')).toBeNull();
    expect(ttfValidateRange('2025-01-01', '2026-12-31')).toContain('at most 366');
    expect(ttfValidateRange('2026-02-01', '2026-01-01')).toContain('must not be after');
    expect(ttfValidateRange('', '2026-01-01')).toContain('both');
  });
});
