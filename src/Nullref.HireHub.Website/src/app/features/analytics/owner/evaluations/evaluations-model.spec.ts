import { evaluationReport } from '../owner-fixtures';
import { buildFacilityBars, buildFacilityTable, buildRecruiterTable, describeEvaluations, describeFacilityChart, describeRecruiters, evaluationNotes, ratingBand } from './evaluations-model';

describe('evaluations-model (Chunk 67b-1)', () => {
  it('bands a rating as Strong, Mixed or Low, and a missing one as withheld', () => {
    expect([4, 4.6, 3, 3.9, 2.9, null, undefined].map(ratingBand)).toEqual(['strong', 'strong', 'mixed', 'mixed', 'low', 'withheld', 'withheld']);
  });

  it('builds a bar per facility with the printed value, N, a band word and a length out of 5', () => {
    const bars = buildFacilityBars(evaluationReport());
    expect(bars.map((b) => [b.label, b.value, b.n, b.word])).toEqual([
      ['Cedar Grove', '4.6 of 5', '12', 'Strong'],
      ["St. Mary's", '3.4 of 5', '8', 'Mixed'],
      ['Pine Ridge', '2.5 of 5', '6', 'Low'],
      ['Oak Valley', '<5', '<5', 'Withheld'],
    ]);
    expect(bars[0].percent).toBeCloseTo(92);
    expect(bars[3].percent).toBe(0);
    expect(bars[3].suppressed).toBe(true);
    expect(bars[3].ariaLabel).toContain('withheld');
    expect(bars[0].client).toBe('Cedar Grove Health');
  });

  it('writes withheld facility and recruiter cells as <5 and leaves missing optional cells empty', () => {
    const report = evaluationReport();
    report.facilities[1].wouldRehireRate = null;
    const rows = buildFacilityTable(report);
    expect(rows[0]).toMatchObject({ rated: '12', average: '4.6', rehire: '92%', dnr: '0' });
    expect(rows[1].rehire).toBe('');
    expect(rows[3]).toMatchObject({ rated: '<5', average: '<5', rehire: '<5', dnr: '<5', client: '' });
    const recruiters = buildRecruiterTable(report);
    expect(recruiters[0]).toMatchObject({ name: 'Maya Recruiter', placements: '30', dnrs: '2', rate: '6.7%' });
    expect(recruiters[2]).toMatchObject({ placements: '<5', dnrs: '<5', rate: '<5' });
  });

  it('writes the sentences, with the server\'s own first and a plain fallback', () => {
    const report = evaluationReport();
    expect(describeEvaluations(report)).toBe(report.summary);
    expect(describeEvaluations(evaluationReport({ summary: '' }))).toContain('3 facilities have enough ratings');
    expect(describeFacilityChart(report)).toBe('Cedar Grove is rated highest (4.6 of 5 from 12); Pine Ridge is rated lowest (2.5 from 6).');
    expect(describeRecruiters(report)).toContain('3 of 50 placements that started in this range ended up Do Not Return');
  });

  it('says so when nothing was rated, or everything is withheld', () => {
    expect(describeFacilityChart(evaluationReport({ facilities: [] }))).toBe('No facility was rated in this range.');
    expect(describeEvaluations(evaluationReport({ summary: '', facilities: [] }))).toBe('No placement was rated in this range.');
    const hidden = evaluationReport({ facilities: [evaluationReport().facilities[3]], recruiters: [evaluationReport().recruiters[2]] });
    expect(describeFacilityChart(hidden)).toContain('withheld');
    expect(describeRecruiters(hidden)).toContain('withheld');
    expect(describeRecruiters(evaluationReport({ recruiters: [] }))).toBe('No placement started in this range.');
  });

  it('notes how many rows were withheld', () => {
    expect(evaluationNotes(evaluationReport())).toEqual(['1 facility has fewer than 5 ratings, so the figures are shown as <5.', '1 recruiter has fewer than 5 placements, so the figures are shown as <5.']);
    expect(evaluationNotes(evaluationReport({ facilities: [], recruiters: [] }))).toEqual([]);
  });
});
