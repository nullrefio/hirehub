import { MarginBandConstants } from '../../../api/models/margin-band-constants';
import { ReportTypeConstants } from '../../../api/models/report-type-constants';
import { SpreadReportModel } from '../../../api/models/spread-report-model';
import { SpreadRowModel } from '../../../api/models/spread-row-model';
import { BAND_STYLE, SPREAD_DEFAULT_GROUP, SPREAD_DEFAULT_PRESET, bandLabel, buildSpreadChart, buildSpreadRows, describeSpread, dollars, shareText, trailingRange } from './spread-model';

const bands = [
  { band: MarginBandConstants.Thin, name: 'Thin', description: 'under 15% of the bill' },
  { band: MarginBandConstants.Healthy, name: 'Healthy', description: '15% to 25%' },
  { band: MarginBandConstants.Strong, name: 'Strong', description: '25% and over' },
];

const row = (name: string, over: Partial<SpreadRowModel> = {}): SpreadRowModel => ({
  key: name, name, isUnassigned: false, assignmentCount: 6, isSuppressed: false,
  spread: 4200, spreadPerWeek: 1400.4, marginShare: 0.2, bandCounts: [1, 3, 2], bandSpreadPerWeek: [100.4, 900, 400], ...over,
});

const report = (over: Partial<SpreadReportModel> = {}): SpreadReportModel => ({
  reportType: ReportTypeConstants.Activity, from: '2026-07-06', to: '2026-10-03', groupBy: 'client', minimumSampleSize: 5, thinBelow: 0.15, strongFrom: 0.25, bands,
  assignmentCount: 9, assignmentsWithoutRates: 0, isSuppressed: false, totalSpread: 6000, totalSpreadPerWeek: 2000, totalMarginShare: 0.19, bandCounts: [2, 4, 3],
  rows: [row('Mercy'), row('St Luke', { assignmentCount: 3, isSuppressed: true, spread: null, spreadPerWeek: null, marginShare: null, bandCounts: [], bandSpreadPerWeek: [] })], ...over,
});

describe('spread-model', () => {
  it('defaults to clients over the last 90 days and counts back inclusively', () => {
    expect(SPREAD_DEFAULT_GROUP).toBe('client');
    expect(SPREAD_DEFAULT_PRESET).toBe(90);
    expect(trailingRange('2026-10-03', 30)).toEqual({ from: '2026-09-04', to: '2026-10-03' });
  });

  it('formats whole dollars and whole percent, a dash for nothing', () => {
    expect(dollars(1234.5)).toBe('$1,235');
    expect(dollars(null)).toBe('—');
    expect(shareText(0.186)).toBe('19%');
    expect(shareText(undefined)).toBe('—');
  });

  it('keeps a withheld row to its count', () => {
    const rows = buildSpreadRows(report());
    expect(rows[0]).toMatchObject({ spread: 4200, bandCounts: [1, 3, 2] });
    expect(rows[1]).toMatchObject({ suppressed: true, assignments: 3, spread: null, spreadPerWeek: null, marginShare: null, bandCounts: [] });
  });

  it('charts only groups that are not withheld, one stack per band in whole dollars, and names each band by text and pattern', () => {
    const chart = buildSpreadChart(report());
    expect(chart.categories.map((c) => c.key)).toEqual(['Mercy']);
    expect(chart.categories[0].values).toEqual([100, 900, 400]);
    expect(chart.series.map((s) => s.label)).toEqual(['Thin', 'Healthy', 'Strong']);
    expect(new Set(BAND_STYLE.map((s) => s.pattern)).size).toBe(3);
    expect(chart.categories[0].description).toContain('Thin $100');
  });

  it('is empty when every group is withheld', () => {
    expect(buildSpreadChart(report({ rows: [report().rows[1]] })).isEmpty).toBe(true);
  });

  it('describes the report in a sentence, and says why money is missing', () => {
    expect(describeSpread(report())).toContain('9 assignments earn $2,000 a week in spread (19% of the bill)');
    expect(describeSpread(report())).toContain('2 deals are thin, under 15% of the bill');
    expect(describeSpread(report({ assignmentsWithoutRates: 1 }))).toContain('1 assignment has no rates recorded and is left out');
    expect(describeSpread(report({ isSuppressed: true, assignmentCount: 3 }))).toContain('fewer than 5, so the money is withheld');
    expect(describeSpread(report({ assignmentCount: 0 }))).toContain('No assignment');
  });

  it('labels a band with its description', () => {
    expect(bandLabel(report(), 0)).toBe('Thin (under 15% of the bill)');
  });
});
