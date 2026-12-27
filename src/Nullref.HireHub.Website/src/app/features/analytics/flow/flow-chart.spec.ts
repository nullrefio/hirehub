import { StageKindConstants } from '../../../api/models/stage-kind-constants';
import { StageDurationsReportModel } from '../../../api/models/stage-durations-report-model';
import { StageFlowReportModel } from '../../../api/models/stage-flow-report-model';
import {
  CHART_SLOTS,
  MARGIN,
  bandPath,
  buildDurationChart,
  buildFlowChart,
  describeDurations,
  describeFlow,
  nearestDayIndex,
  nearestPointIndex,
  niceScale,
  shortDate,
  xForIndex,
  xTickIndexes,
} from './flow-chart';
import { MAX_RANGE_DAYS, addDays, defaultRange, rangeLength, validateRange } from './date-range';

function flowReport(stageCount: number, days: number[][], extra: Partial<StageFlowReportModel> = {}): StageFlowReportModel {
  return {
    jobId: 'j',
    from: '2026-03-01',
    to: '2026-03-0' + days.length,
    ticketCount: 9,
    isSuppressed: false,
    minimumSampleSize: 5,
    stages: Array.from({ length: stageCount }, (_, i) => ({ stageId: 's' + i, stageName: 'Stage ' + (i + 1), ordinal: i, kind: StageKindConstants.Active })),
    days: days.map((counts, i) => ({ date: '2026-03-0' + (i + 1), counts })),
    ...extra,
  };
}

describe('buildFlowChart', () => {
  it('maps counts to one band per stage in pipeline order, stacked from the first stage upwards', () => {
    const model = buildFlowChart(flowReport(3, [[4, 1, 0], [3, 2, 1], [2, 2, 3]]))!;

    expect(model.bands.map((b) => b.name)).toEqual(['Stage 1', 'Stage 2', 'Stage 3']);
    expect(model.bands.map((b) => b.slot)).toEqual([1, 2, 3]);
    expect(model.bands[0].counts).toEqual([4, 3, 2]);
    expect(model.bands[0].lower).toEqual([0, 0, 0]);
    expect(model.bands[1].lower).toEqual([4, 3, 2]);
    expect(model.bands[2].upper).toEqual([5, 6, 7]);
    expect(model.totals).toEqual([5, 6, 7]);
    expect(model.dates).toEqual(['2026-03-01', '2026-03-02', '2026-03-03']);
  });

  it('keeps each stage in its own colour slot however the counts change (colour follows the stage)', () => {
    const a = buildFlowChart(flowReport(3, [[0, 5, 0]]))!;
    const b = buildFlowChart(flowReport(3, [[9, 0, 1]]))!;

    expect(a.bands.map((x) => x.slot)).toEqual(b.bands.map((x) => x.slot));
  });

  it('uses the server stage order (ordinal) even when the stages arrive shuffled, aligning counts by stage id', () => {
    const report = flowReport(2, [[7, 3]]);
    // The server sends counts aligned to `stages` as sent; here that order is [Stage 2 (ordinal 1), Stage 1 (ordinal 0)].
    report.stages = [report.stages![1], report.stages![0]];
    const model = buildFlowChart(report)!;

    expect(model.bands.map((b) => b.name)).toEqual(['Stage 1', 'Stage 2']);
    expect(model.bands[0].counts).toEqual([3]);
    expect(model.bands[1].counts).toEqual([7]);
  });

  it('folds stages beyond the eight colour slots into one labelled "other" band and never invents a ninth colour', () => {
    const counts = [1, 1, 1, 1, 1, 1, 1, 1, 1, 1];
    const model = buildFlowChart(flowReport(10, [counts]))!;

    expect(model.bands).toHaveLength(CHART_SLOTS);
    expect(model.bands[CHART_SLOTS - 1].folded).toBe(true);
    expect(model.bands[CHART_SLOTS - 1].name).toBe('Other stages (3)');
    expect(model.bands[CHART_SLOTS - 1].counts).toEqual([3]);
    expect(model.totals).toEqual([10]);
    expect(Math.max(...model.bands.map((b) => b.slot))).toBe(CHART_SLOTS);
  });

  it('returns null for nothing to draw: no report, a suppressed report, no days', () => {
    expect(buildFlowChart(null)).toBeNull();
    expect(buildFlowChart(flowReport(2, [[1, 1]], { isSuppressed: true }))).toBeNull();
    expect(buildFlowChart(flowReport(2, []))).toBeNull();
  });

  it('builds a closed path per band and a slim column for a single day', () => {
    const many = buildFlowChart(flowReport(2, [[1, 1], [2, 1], [3, 1]]))!;
    const single = buildFlowChart(flowReport(2, [[2, 3]]))!;

    expect(bandPath(many.bands[0], many).startsWith('M')).toBe(true);
    expect(bandPath(many.bands[0], many).endsWith('Z')).toBe(true);
    expect(bandPath(single.bands[1], single).split('L')).toHaveLength(4);
  });

  it('describes the chart in words, with the latest count of every stage', () => {
    const model = buildFlowChart(flowReport(2, [[1, 1], [4, 2]]))!;
    const text = describeFlow(model, 'Staff Nurse');

    expect(text).toContain('Staff Nurse');
    expect(text).toContain('Stage 1 4');
    expect(text).toContain('Stage 2 2');
    expect(text).toContain('Total 6');
  });
});

describe('scales and helpers', () => {
  it('rounds the axis top to a clean number', () => {
    expect(niceScale(0).top).toBe(1);
    expect(niceScale(7).top).toBe(8);
    expect(niceScale(37).top).toBe(40);
    expect(niceScale(37).ticks).toEqual([0, 10, 20, 30, 40]);
    expect(niceScale(1234).top).toBe(1500);
  });

  it('picks evenly spaced x ticks including both ends, and handles one day', () => {
    expect(xTickIndexes(1)).toEqual([0]);
    expect(xTickIndexes(90)).toEqual([0, 22, 45, 67, 89]);
    expect(xTickIndexes(2, 5)).toEqual([0, 1]);
  });

  it('finds the day nearest the pointer and clamps to the range', () => {
    expect(nearestDayIndex(xForIndex(0, 10), 10)).toBe(0);
    expect(nearestDayIndex(xForIndex(9, 10), 10)).toBe(9);
    expect(nearestDayIndex(xForIndex(4, 10) + 3, 10)).toBe(4);
    expect(nearestDayIndex(-500, 10)).toBe(0);
    expect(nearestDayIndex(5000, 10)).toBe(9);
    expect(nearestDayIndex(100, 1)).toBe(0);
  });

  it('formats calendar days without shifting them by the time zone', () => {
    expect(shortDate('2026-03-05')).toBe('5 Mar');
    expect(shortDate('not-a-date')).toBe('not-a-date');
  });
});

describe('buildDurationChart', () => {
  const report = (over: Partial<StageDurationsReportModel> = {}): StageDurationsReportModel => ({
    jobId: 'j',
    stageId: 's',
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
      { ticketId: 't2', exitDate: '2026-03-10', daysInStage: 3, rollingAverageDays: 2.5 },
      { ticketId: 't3', exitDate: '2026-03-20', daysInStage: 6, rollingAverageDays: 3.5 },
    ],
    ...over,
  });

  it('maps every point, marks the ones over target and keeps the ticket id (and nothing else about the person)', () => {
    const model = buildDurationChart(report())!;

    expect(model.points.map((p) => p.ticketId)).toEqual(['t1', 't2', 't3']);
    expect(model.points.map((p) => p.overTarget)).toEqual([false, false, true]);
    expect(Object.keys(model.points[0]).sort()).toEqual(['days', 'exitDate', 'overTarget', 'rolling', 'ticketId', 'x', 'y']);
  });

  it('places points left to right by exit date and higher for longer stays', () => {
    const model = buildDurationChart(report())!;

    expect(model.points[0].x).toBeLessThan(model.points[1].x);
    expect(model.points[1].x).toBeLessThan(model.points[2].x);
    expect(model.points[0].y).toBeGreaterThan(model.points[2].y);
    expect(model.points[0].x).toBeGreaterThanOrEqual(MARGIN.left);
  });

  it('draws the average and target lines at their values and the rolling line only through defined values', () => {
    const model = buildDurationChart(report())!;

    expect(model.averageDays).toBe(3.2);
    expect(model.targetDays).toBe(3);
    expect(model.targetY).not.toBeNull();
    expect(model.averageY).toBeLessThan(model.targetY as number); // 3.2 days is higher on the chart than 3
    expect(model.rollingPath.match(/,/g)).toHaveLength(2); // two rolling values
  });

  it('carries the stage target as the shared goal line, labelled in words and level with targetY (Chunk 62c)', () => {
    const model = buildDurationChart(report())!;

    expect(model.targetGoal).toMatchObject({ orientation: 'horizontal', label: 'Target 3 d', offScale: false, showLabel: true, anchor: 'end' });
    expect(model.targetGoal!.y1).toBeCloseTo(model.targetY as number, 1);
    expect(model.targetGoal!.x1).toBe(MARGIN.left);
  });

  it('has no goal line for a stage without a target (Chunk 62c)', () => {
    expect(buildDurationChart(report({ targetDays: null }))!.targetGoal).toBeNull();
  });

  it('omits the rolling path with fewer than two rolling values, and the target line when the stage has none', () => {
    const model = buildDurationChart(report({ targetDays: null, points: [{ ticketId: 't', exitDate: '2026-03-02', daysInStage: 2, rollingAverageDays: null }] }))!;

    expect(model.rollingPath).toBe('');
    expect(model.targetY).toBeNull();
    expect(model.points[0].overTarget).toBe(false);
  });

  it('makes room on the y axis for a target above every stay', () => {
    const model = buildDurationChart(report({ targetDays: 30 }))!;

    expect(model.yMax).toBeGreaterThanOrEqual(30);
  });

  it('returns null when suppressed, empty or missing', () => {
    expect(buildDurationChart(null)).toBeNull();
    expect(buildDurationChart(report({ isSuppressed: true, points: [] }))).toBeNull();
    expect(buildDurationChart(report({ points: [] }))).toBeNull();
  });

  it('finds the nearest point to a pointer position', () => {
    const model = buildDurationChart(report())!;

    expect(nearestPointIndex(model.points, model.points[1].x + 4, model.points[1].y - 3)).toBe(1);
    expect(nearestPointIndex([], 0, 0)).toBe(-1);
  });

  it('describes the chart in words including the target', () => {
    const text = describeDurations(buildDurationChart(report())!, 'Screen', 'Staff Nurse');

    expect(text).toContain('3 completed stays in Screen');
    expect(text).toContain('Average 3.2 days');
    expect(text).toContain('Target 3 days; 1 stays were over it');
  });
});

describe('date range helpers', () => {
  it('counts both ends and adds days across month ends', () => {
    expect(rangeLength('2026-03-01', '2026-03-01')).toBe(1);
    expect(rangeLength('2026-03-01', '2026-03-31')).toBe(31);
    expect(addDays('2026-03-01', -1)).toBe('2026-02-28');
    expect(addDays('2026-12-31', 1)).toBe('2027-01-01');
  });

  it('accepts up to 180 days and explains anything else', () => {
    expect(validateRange('2026-03-01', '2026-03-01')).toBeNull();
    expect(validateRange('2026-01-01', addDays('2026-01-01', MAX_RANGE_DAYS - 1))).toBeNull();
    expect(validateRange('2026-01-01', addDays('2026-01-01', MAX_RANGE_DAYS))).toContain('180');
    expect(validateRange('2026-03-05', '2026-03-01')).toContain('start date');
    expect(validateRange('', '2026-03-01')).toContain('both');
  });

  it('defaults to the trailing 90 days ending on the given day', () => {
    const range = defaultRange(new Date('2026-03-31T10:00:00Z'));

    expect(range.to).toBe('2026-03-31');
    expect(rangeLength(range.from, range.to)).toBe(90);
  });
});
