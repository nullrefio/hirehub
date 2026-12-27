import { LicenceReachBucketConstants as B } from '../../../api/models/licence-reach-bucket-constants';
import { reachFixture } from './licence-reach-fixtures';
import { NO_STATE_MESSAGE, REACH_SEGMENTS, buildLicenceReach, describeReach, formatPercent } from './licence-reach-model';

describe('licence-reach-model', () => {
  it('has four segments in enum order, each with its own pattern, letter and colour slot', () => {
    expect(REACH_SEGMENTS.map((s) => s.bucket)).toEqual([B.LicensedNow, B.CompactPrivilege, B.ExpiredRenewable, B.NeedsNewLicence]);
    expect(new Set(REACH_SEGMENTS.map((s) => s.pattern)).size).toBe(4);
    expect(new Set(REACH_SEGMENTS.map((s) => s.mark)).size).toBe(4);
    expect(new Set(REACH_SEGMENTS.map((s) => s.slot)).size).toBe(4);
  });

  it('builds counts, shares and a table that sum to the total', () => {
    const v = buildLicenceReach(reachFixture());
    expect(v.hasState).toBe(true);
    expect(v.state).toBe('OR');
    expect(v.total).toBe(7);
    expect(v.segments.map((s) => s.count)).toEqual([2, 1, 1, 3]);
    expect(v.segments.reduce((a, s) => a + s.share, 0)).toBeCloseTo(1);
    expect(v.segments[0].percent).toBe('29%');
    expect(v.segments[0].description).toBe('Licensed now: 2 candidates, 29%');
    expect(v.segments[1].description).toBe('Compact privilege: 1 candidate, 14%');
    expect(v.table).toEqual([
      { label: 'Licensed now', count: 2, percent: '29%' },
      { label: 'Compact privilege', count: 1, percent: '14%' },
      { label: 'Expired, renewable', count: 1, percent: '14%' },
      { label: 'Needs a new licence', count: 3, percent: '43%' },
    ]);
    expect(v.isEmpty).toBe(false);
  });

  it('writes one sentence naming the specialty and the state', () => {
    expect(buildLicenceReach(reachFixture()).sentence).toBe('Of 7 Med/Surg candidates, 2 are licensed in OR now, 1 holds a compact privilege for OR, 1 has an expired OR licence and 3 would need a new one.');
  });

  it('leaves out parts that are zero and handles singular, no specialty and nobody', () => {
    const counts = (a: number, b: number, c: number, d: number) => ({ [B.LicensedNow]: a, [B.CompactPrivilege]: b, [B.ExpiredRenewable]: c, [B.NeedsNewLicence]: d });
    expect(describeReach('OR', null, 38, counts(7, 0, 0, 31))).toBe('Of 38 candidates, 7 are licensed in OR now and 31 would need a new one.');
    expect(describeReach('OR', 'ICU', 1, counts(1, 0, 0, 0))).toBe('Of 1 ICU candidate, 1 is licensed in OR now.');
    expect(describeReach('OR', 'ICU', 0, counts(0, 0, 0, 0))).toBe('No ICU candidates with an email address to check for OR.');
  });

  it('never rounds a small non-zero share down to 0%', () => {
    expect(formatPercent(0)).toBe('0%');
    expect(formatPercent(0.002)).toBe('<1%');
    expect(formatPercent(1)).toBe('100%');
  });

  it('says "showing the first 100 of N" for a truncated segment', () => {
    const f = reachFixture();
    f.buckets[3] = { ...f.buckets[3], count: 240, truncated: true, candidates: f.buckets[3].candidates };
    const seg = buildLicenceReach(f).segments[3];
    expect(seg.truncated).toBe(true);
    expect(seg.truncatedText).toBe('Showing the first 3 of 240');
  });

  it('fills a missing bucket with an empty segment', () => {
    const f = reachFixture({ total: 2, buckets: [reachFixture().buckets[0]] });
    const v = buildLicenceReach(f);
    expect(v.segments.length).toBe(4);
    expect(v.segments.map((s) => s.count)).toEqual([2, 0, 0, 0]);
  });

  it('has no segments and the server message for a job with no US state', () => {
    const v = buildLicenceReach(reachFixture({ jobState: null, buckets: [], total: 0, message: 'Custom message' }));
    expect(v.hasState).toBe(false);
    expect(v.segments).toEqual([]);
    expect(v.message).toBe('Custom message');
    expect(buildLicenceReach(reachFixture({ jobState: null, buckets: [], message: null })).message).toBe(NO_STATE_MESSAGE);
  });
});
