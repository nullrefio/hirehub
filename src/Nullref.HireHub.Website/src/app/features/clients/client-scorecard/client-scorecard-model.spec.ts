import { ClientScorecardFigureConstants as F } from '../../../api/models/client-scorecard-figure-constants';
import { client, figure, listReport, scorecardReport } from './client-scorecard-fixtures';
import {
  agencyText,
  buildFigureRows,
  comparisonWord,
  describeScorecard,
  figureValueText,
  isEmptyScorecard,
  stripFigures,
  tileCaption,
  figureTrend,
  trendLabels,
  trendSeries,
  unitText,
} from './client-scorecard-model';

describe('stripFigures', () => {
  it('shows six tiles, GP per hour last with rates', () => {
    const ids = stripFigures(client('A', 'a'), true).map((f) => f.figure);
    expect(ids).toEqual([F.ResponseDays, F.SubmitToInterview, F.SubmitToStart, F.SpeedToSubmitDays, F.FillRate, F.GpPerHour]);
  });

  it('swaps in submittals per start without rates', () => {
    const ids = stripFigures(client('A', 'a'), false).map((f) => f.figure);
    expect(ids).toEqual([F.ResponseDays, F.SubmitToInterview, F.SubmitToStart, F.SpeedToSubmitDays, F.FillRate, F.SubmittalsPerStart]);
  });
});

describe('figureValueText and agencyText', () => {
  it('writes each unit', () => {
    expect(unitText(F.ResponseDays, 2.14)).toBe('2.1 days');
    expect(unitText(F.SubmitToStart, 0.384)).toBe('38%');
    expect(unitText(F.GpPerHour, 14.2)).toBe('$14.20/hr');
    expect(unitText(F.TotalGp, 18400)).toBe('$18,400');
    expect(unitText(F.SubmittalsPerStart, 3.25)).toBe('3.3 per start');
  });

  it('prints <5 when suppressed, no starts for a missing ratio and a dash otherwise', () => {
    expect(figureValueText(figure(F.FillRate, { value: null, isSuppressed: true }))).toBe('<5');
    expect(figureValueText(figure(F.SubmittalsPerStart, { value: null }))).toBe('no starts');
    expect(figureValueText(figure(F.FillRate, { value: null }))).toBe('—');
    expect(agencyText(figure(F.ResponseDays, { agencyValue: 1.4 }))).toBe('agency 1.4 days');
    expect(agencyText(figure(F.ResponseDays, { agencyValue: null }))).toBe('agency —');
  });
});

describe('comparisonWord', () => {
  it('says faster or slower for days, higher or lower otherwise, and the same within 10%', () => {
    expect(comparisonWord(figure(F.ResponseDays, { value: 0.9, agencyValue: 1.6 }))).toBe('faster than the agency');
    expect(comparisonWord(figure(F.ResponseDays, { value: 2.5, agencyValue: 1.6 }))).toBe('slower than the agency');
    expect(comparisonWord(figure(F.SubmitToStart, { value: 0.43, agencyValue: 0.27 }))).toBe('higher than the agency');
    expect(comparisonWord(figure(F.SubmitToStart, { value: 0.2, agencyValue: 0.27 }))).toBe('lower than the agency');
    expect(comparisonWord(figure(F.FillRate, { value: 0.8, agencyValue: 0.82 }))).toBe('about the same as the agency');
  });

  it('says nothing when either side is withheld or missing', () => {
    expect(comparisonWord(figure(F.FillRate, { value: null, isSuppressed: true }))).toBeNull();
    expect(comparisonWord(figure(F.FillRate, { agencyValue: null }))).toBeNull();
    expect(comparisonWord(figure(F.SubmittalsPerStart, { value: null }))).toBeNull();
  });

  it('builds the tile caption from the comparison and the agency figure', () => {
    expect(tileCaption(figure(F.ResponseDays, { value: 0.9, agencyValue: 1.6 }))).toBe('faster than the agency (agency 1.6 days)');
    expect(tileCaption(figure(F.ResponseDays, { value: null, isSuppressed: true, agencyValue: 1.6 }))).toBe('agency 1.6 days');
  });
});

describe('trendSeries', () => {
  it('drops leading empty weeks and carries the last value over a gap', () => {
    expect(trendSeries([null, null, 1, null, 3, 4])).toEqual([1, 1, 3, 4]);
  });

  it('is null under four points, empty or all empty', () => {
    expect(trendSeries([null, null, null, 1, 2, 3])).toBeNull();
    expect(trendSeries([])).toBeNull();
    expect(trendSeries([null, null, null, null])).toBeNull();
    expect(trendSeries(undefined)).toBeNull();
  });

  it('labels each kept week with its end date', () => {
    const labels = trendLabels([null, 1, 2, 3, 4], ['2026-07-12', '2026-07-19', '2026-07-26', '2026-08-02', '2026-08-09']);
    expect(labels).toEqual(['13 Jul', '20 Jul', '27 Jul', '3 Aug']);
    expect(trendLabels([1], ['2026-07-12'])).toEqual([]);
  });
});

describe('figureTrend', () => {
  const ends = Array.from({ length: 13 }, (_, i) => `2026-07-${String(12 + i).padStart(2, '0')}`);
  it('shows shares as whole percents with the noun percent', () => {
    const f = figure(F.SubmitToStart, { trend: [0.25, 0.3, 0.35, 0.4] });
    expect(figureTrend(f, ends)).toEqual({ values: [25, 30, 35, 40], labels: ['6 Jul', '7 Jul', '8 Jul', '9 Jul'], noun: 'percent' });
  });

  it('keeps days as they are, and gives nothing for a withheld or short trend', () => {
    expect(figureTrend(figure(F.ResponseDays, { trend: [1, 2, 3, 4] }), ends)?.noun).toBe('days');
    expect(figureTrend(figure(F.ResponseDays, { trend: [1, 2, 3, 4], isSuppressed: true }), ends)).toBeNull();
    expect(figureTrend(figure(F.ResponseDays, { trend: [1, 2] }), ends)).toBeNull();
    expect(figureTrend(figure(F.TotalGp), ends)).toBeNull();
  });
});

describe('buildFigureRows', () => {
  it('lists all ten figures with rates, with N and the agency side', () => {
    const rows = buildFigureRows(client('A', 'a'), true);
    expect(rows).toHaveLength(10);
    expect(rows[0]).toMatchObject({ figure: F.ResponseDays, valueText: '0.9 days', sampleSize: 12, agencyText: '1.6 days', agencySampleSize: 90, comparison: 'faster than the agency' });
  });

  it('leaves the money figures out without rates, rather than printing <5', () => {
    const names = buildFigureRows(client('A', 'a', { [F.GpPerHour]: { value: null, isSuppressed: true } }), false).map((r) => r.figure);
    expect(names).toHaveLength(7);
    expect(names).not.toContain(F.GpPerHour);
    expect(names).not.toContain(F.TotalGp);
    expect(names).not.toContain(F.GpPerStart);
  });

  it('marks a suppressed row', () => {
    const row = buildFigureRows(client('A', 'a', { [F.FillRate]: { value: null, isSuppressed: true, sampleSize: 2 } }), true).find((r) => r.figure === F.FillRate);
    expect(row).toMatchObject({ valueText: '<5', sampleSize: 2, suppressed: true, comparison: null });
  });
});

describe('describeScorecard', () => {
  it('writes the sentence with the days, the response time and the share started', () => {
    const r = scorecardReport();
    expect(describeScorecard(r)).toBe('Over the last 90 days Cedar Grove Health answered submittals in 0.9 days (agency 1.6 days) and 43% of submittals started (agency 27%).');
  });

  it('names withheld figures instead of guessing', () => {
    const r = scorecardReport({}, client('Aspen', 'x', { [F.ResponseDays]: { value: null, isSuppressed: true }, [F.SubmitToStart]: { value: null, isSuppressed: true } }));
    const text = describeScorecard(r);
    expect(text).toContain('too few');
    expect(text).not.toContain('NaN');
  });

  it('says so when nothing can be stated', () => {
    const none = client('Aspen', 'x', { [F.ResponseDays]: { value: null }, [F.SubmitToStart]: { value: null } });
    expect(describeScorecard(scorecardReport({}, none))).toBe('Over the last 90 days Aspen had too few submittals or starts for a fair figure (fewer than 5).');
  });
});

describe('isEmptyScorecard', () => {
  it('is true with no submittals, starts or samples, whatever the extension rate says', () => {
    const empty = client('A', 'a', {}, { submittalCount: 0, startCount: 0 });
    empty.figures.forEach((f) => (f.sampleSize = f.figure === F.ExtensionRate ? 9 : 0));
    expect(isEmptyScorecard(empty)).toBe(true);
    expect(isEmptyScorecard(client('A', 'a'))).toBe(false);
  });

  it('listReport fixture has the agency row with every figure', () => {
    expect(listReport().agency.figures).toHaveLength(10);
  });
});
