import { FileCompletenessAssignmentTypeConstants as T } from '../../../../api/models/file-completeness-assignment-type-constants';
import { FileComponentConstants } from '../../../../api/models/file-component-constants';
import { FileGapConstants } from '../../../../api/models/file-gap-constants';
import { fileCompletenessReport, fileStratum } from '../owner-fixtures';
import {
  buildFileChart,
  describe as describeReport,
  fileNotes,
  gapText,
  incompleteRows,
  isFutureMonth,
  missingRoles,
  monthKey,
  monthOptions,
  monthStart,
  mostCommonGap,
  nearestMonthIndex,
  ratePercent,
  rateText,
  stratumTitle,
  tiles,
  trendHeadings,
  trendRows,
} from './file-completeness-model';

describe('file completeness model (Chunk 70)', () => {
  it('writes the sentence with both strata, travel first, and the most common gap', () => {
    expect(describeReport(fileCompletenessReport())).toBe('In September 41 of 47 travel files (87%) and 18 of 21 per diem files (86%) were complete; the most common gap is a missing background check.');
  });

  it('says "so far" for the current month and leaves the gap out when the list is not visible', () => {
    const text = describeReport(fileCompletenessReport({ isMonthComplete: false, canViewFiles: false, incompleteFiles: [] }));
    expect(text.startsWith('So far in September')).toBe(true);
    expect(text).not.toContain('most common gap');
  });

  it('writes a suppressed stratum as <5 and an empty one as no placements, never as 0%', () => {
    const report = fileCompletenessReport({
      strata: [fileStratum(T.PerDiem, null, 0), fileStratum(T.Travel, null, 3, { isSuppressed: true, rate: null })],
      incompleteFiles: [],
    });
    const [travel, perDiem] = tiles(report);
    expect(travel.value).toBe('<5');
    expect(travel.caption).toBe('<5 (3 placements)');
    expect(perDiem.value).toBe('-');
    expect(perDiem.caption).toBe('No placements');
    expect(perDiem.value).not.toContain('0%');
    const text = describeReport(report);
    expect(text).toContain('fewer than 5 travel placements (3)');
    expect(text).toContain('no per diem placements');
  });

  it('says there is nothing to count when no stratum has placements', () => {
    expect(describeReport(fileCompletenessReport({ strata: [fileStratum(T.PerDiem, null, 0), fileStratum(T.Travel, null, 0)] }))).toBe('In September there were no travel or per diem placements to count.');
  });

  it('builds tiles in the order travel, per diem, with the percent and "41 of 47"', () => {
    const [travel, perDiem] = tiles(fileCompletenessReport());
    expect(travel).toMatchObject({ key: 'Travel', title: 'Travel', value: '87%', caption: '41 of 47 placements' });
    expect(perDiem).toMatchObject({ key: 'PerDiem', title: 'Per diem', value: '86%', caption: '18 of 21 placements' });
  });

  it('uses the measure ID only when the server sent it', () => {
    expect(stratumTitle(fileStratum(T.Travel, 1, 5))).toBe('Travel');
    expect(stratumTitle(fileStratum(T.Travel, 1, 5, { measureId: 'HCSS-7' }))).toBe('HCSS-7 Travel');
    const on = fileCompletenessReport({
      showMeasureIds: true,
      strata: [fileStratum(T.PerDiem, 18, 21, { measureId: 'HCSS-6' }), fileStratum(T.Travel, 41, 47, { measureId: 'HCSS-7' })],
    });
    expect(tiles(on).map((t) => t.title)).toEqual(['HCSS-7 Travel', 'HCSS-6 Per diem']);
    expect(tiles(fileCompletenessReport()).map((t) => t.title).join(' ')).not.toContain('HCSS');
  });

  it('rounds to a whole percent without claiming 100% or 0% for a rate that is not', () => {
    expect(ratePercent(0.872)).toBe('87%');
    expect(ratePercent(0.996)).toBe('99%');
    expect(ratePercent(1)).toBe('100%');
    expect(ratePercent(0.002)).toBe('1%');
    expect(ratePercent(0)).toBe('0%');
    expect(ratePercent(null)).toBe('');
  });

  it('formats the rate text', () => {
    expect(rateText(fileStratum(T.Travel, 41, 47), 5)).toBe('87%');
    expect(rateText(fileStratum(T.Travel, null, 2, { isSuppressed: true }), 5)).toBe('<5');
    expect(rateText(fileStratum(T.Travel, null, 0), 5)).toBe('No placements');
  });

  it('builds the trend table, oldest first, with <5 and a dash', () => {
    const report = fileCompletenessReport();
    report.trend[0].strata = [fileStratum(T.PerDiem, null, 2, { isSuppressed: true }), fileStratum(T.Travel, null, 0)];
    expect(trendHeadings(report)).toEqual(['Travel', 'Per diem']);
    const rows = trendRows(report);
    expect(rows).toHaveLength(12);
    expect(rows[0].month).toBe('Oct 2025');
    expect(rows[0].cells[0]).toEqual({ complete: '-', placements: '0', rate: '-' });
    expect(rows[0].cells[1]).toEqual({ complete: '<5', placements: '2', rate: '<5' });
    expect(rows[11].month).toBe('Sep 2026');
    expect(rows[11].cells[0]).toEqual({ complete: '41', placements: '47', rate: '87%' });
  });

  it('draws two series with different line patterns and markers, and breaks the line at a withheld month', () => {
    const report = fileCompletenessReport();
    report.trend[5].strata = [fileStratum(T.PerDiem, null, 2, { isSuppressed: true }), fileStratum(T.Travel, 30, 40)];
    const chart = buildFileChart(report);
    expect(chart.isEmpty).toBe(false);
    expect(chart.series.map((s) => [s.key, s.pattern, s.marker])).toEqual([
      ['Travel', 'solid', 'circle'],
      ['PerDiem', 'dashed', 'square'],
    ]);
    expect(chart.points).toHaveLength(12);
    expect(chart.points[5].ys[1]).toBeNull();
    expect(chart.points[5].readout).toContain('Per diem <5 (2 placements)');
    expect(chart.series[1].path.split('M').length - 1).toBe(2);
    expect(chart.series[0].path.split('M').length - 1).toBe(1);
    expect(chart.points[11].readout).toBe('Sep 2026: Travel 87% (41 of 47); Per diem 86% (18 of 21).');
  });

  it('is empty without a report or without any figure', () => {
    expect(buildFileChart(null).isEmpty).toBe(true);
    const none = fileCompletenessReport();
    none.trend = none.trend.map((m) => ({ ...m, strata: [fileStratum(T.PerDiem, null, 0), fileStratum(T.Travel, null, 0)] }));
    expect(buildFileChart(none).isEmpty).toBe(true);
  });

  it('writes each gap in words', () => {
    const bg = { component: FileComponentConstants.BackgroundCheck, gap: FileGapConstants.Missing, name: 'Background check' };
    expect(gapText(bg)).toBe('Background check — missing');
    expect(gapText({ component: FileComponentConstants.JobCredentials, gap: FileGapConstants.LapsedDuringMonth, name: 'BLS', expiresOn: '2026-09-14' })).toBe('BLS — lapsed during the month (expires 14 Sep 2026)');
    expect(gapText({ ...bg, gap: FileGapConstants.Expired, expiresOn: '2026-08-01' })).toBe('Background check — expired on 1 Aug 2026');
    expect(gapText({ ...bg, gap: FileGapConstants.Unverified })).toBe('Background check — uploaded but not verified');
    expect(gapText({ component: FileComponentConstants.JobCredentials, gap: FileGapConstants.NoRequirementsSet, name: '' })).toBe('No required credentials are set for this job');
    expect(gapText({ component: FileComponentConstants.BackgroundCheck, gap: FileGapConstants.NoTypeConfigured, name: '' })).toBe('No document type is set up for the background check');
  });

  it('names the most common gap', () => {
    expect(mostCommonGap(fileCompletenessReport().incompleteFiles)).toBe('a missing background check');
    expect(mostCommonGap([])).toBe('');
  });

  it('builds the incomplete rows with dates, a blank facility and each gap', () => {
    const rows = incompleteRows(fileCompletenessReport());
    expect(rows).toHaveLength(2);
    expect(rows[0]).toMatchObject({ ticketId: 't1', candidate: 'Maria Santos', facility: 'Cedar Grove', type: 'Travel', dates: '6 Jul 2026 to 3 Oct 2026', gaps: ['Background check — missing'] });
    expect(rows[1].facility).toBe('');
    expect(rows[1].gaps).toHaveLength(2);
  });

  it('writes the notes: unclassified, the clinical assumption and the confidential tickets', () => {
    const notes = fileNotes(fileCompletenessReport({ unclassified: { count: 3, employmentTypes: ['Permanent (3)'] }, excludesConfidential: true }));
    expect(notes[0]).toBe("3 placements have an employment type we can't classify: Permanent (3). They are not counted.");
    expect(notes[1]).toBe('Every placement is treated as clinical and in the US.');
    expect(notes[2]).toContain('confidential');
    expect(fileNotes(fileCompletenessReport())).toEqual(['Every placement is treated as clinical and in the US.']);
    expect(fileNotes(fileCompletenessReport({ unclassified: { count: 1, employmentTypes: ['Full-time (1)'] } }))[0]).toContain('1 placement has');
  });

  it('reports which roles have no document type', () => {
    expect(missingRoles(fileCompletenessReport())).toEqual({ competency: false, backgroundCheck: false });
    expect(missingRoles(fileCompletenessReport({ backgroundCheckTypeNames: [] }))).toEqual({ competency: false, backgroundCheck: true });
  });

  it('lists the last 24 months, newest first, across a year end', () => {
    const options = monthOptions('2026-02-10');
    expect(options).toHaveLength(24);
    expect(options[0]).toEqual({ value: '2026-02', label: 'February 2026' });
    expect(options[2]).toEqual({ value: '2025-12', label: 'December 2025' });
    expect(options[23]).toEqual({ value: '2024-03', label: 'March 2024' });
  });

  it('rejects a month after today and accepts this one', () => {
    expect(isFutureMonth('2026-11', '2026-10-29')).toBe(true);
    expect(isFutureMonth('2027-01', '2026-10-29')).toBe(true);
    expect(isFutureMonth('2026-10', '2026-10-29')).toBe(false);
    expect(isFutureMonth('2025-12', '2026-10-29')).toBe(false);
  });

  it('turns the server month into the picker value and the CSV From', () => {
    expect(monthKey('2026-09-01')).toBe('2026-09');
    expect(monthStart('2026-09')).toBe('2026-09-01');
  });

  it('maps a pointer x to the nearest month', () => {
    expect(nearestMonthIndex(0, 12)).toBe(0);
    expect(nearestMonthIndex(10000, 12)).toBe(11);
    expect(nearestMonthIndex(100, 1)).toBe(0);
  });
});
