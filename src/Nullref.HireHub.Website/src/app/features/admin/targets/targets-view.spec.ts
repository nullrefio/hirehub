import { RecruiterTargetMetricConstants as M } from '../../../api/models/recruiter-target-metric-constants';
import { RecruiterTargetStatusConstants as S } from '../../../api/models/recruiter-target-status-constants';
import { dateText, metricChoices, metricLabel, mondayOf, perWeekText, statusMark, statusText, validateTarget, whoText } from './targets-view';

describe('targets-view (Chunk 62b)', () => {
  it('offers Spread only to a viewer with View Rates', () => {
    expect(metricChoices(false).map((c) => c.value)).toEqual([M.Submittals, M.Interviews, M.Offers, M.Starts]);
    expect(metricChoices(true).map((c) => c.value)).toEqual([M.Submittals, M.Interviews, M.Offers, M.Starts, M.Spread]);
    expect(metricLabel(M.Starts)).toBe('Starts');
  });

  it('writes a target a week, in dollars for spread, and 0 as no target', () => {
    expect(perWeekText(M.Submittals, 10)).toBe('10 a week');
    expect(perWeekText(M.Interviews, 2.5)).toBe('2.5 a week');
    expect(perWeekText(M.Spread, 4500)).toBe('$4,500 a week');
    expect(perWeekText(M.Offers, 0)).toBe('No target');
  });

  it('names the team default and the person', () => {
    const base = { id: 'a', metric: M.Offers, perWeek: 1, effectiveFrom: '2026-10-05', status: S.InForce };
    expect(whoText({ ...base, userId: null })).toBe('Team default');
    expect(whoText({ ...base, userId: 'u1', userName: 'Mara Ellison' })).toBe('Mara Ellison');
    expect(whoText({ ...base, userId: 'u1' })).toBe('Unknown user');
  });

  it('gives every status a word AND a different shape', () => {
    expect([S.InForce, S.Upcoming, S.Replaced].map(statusText)).toEqual(['In force', 'Upcoming', 'Replaced']);
    expect(new Set([S.InForce, S.Upcoming, S.Replaced].map(statusMark)).size).toBe(3);
  });

  it('finds the Monday of a week, from any day', () => {
    expect(mondayOf('2026-10-05')).toBe('2026-10-05');     // a Monday
    expect(mondayOf('2026-10-09')).toBe('2026-10-05');     // a Friday
    expect(mondayOf('2026-10-11')).toBe('2026-10-05');     // a Sunday
    expect(mondayOf('2026-03-01')).toBe('2026-02-23');     // across a month
  });

  it('writes a date in words', () => {
    expect(dateText('2026-10-05')).toBe('5 Oct 2026');
  });

  it('checks the form the way the server does', () => {
    expect(validateTarget(M.Submittals, null, '2026-10-05')).toBe('Enter the weekly target.');
    expect(validateTarget(M.Submittals, -1, '2026-10-05')).toContain('between 0 and 10,000');
    expect(validateTarget(M.Submittals, 10_001, '2026-10-05')).toContain('between 0 and 10,000');
    expect(validateTarget(M.Spread, 10_001, '2026-10-05')).toBeNull();
    expect(validateTarget(M.Spread, 10_000_001, '2026-10-05')).toContain('between 0 and 10,000,000');
    expect(validateTarget(M.Offers, 2, '')).toBe('Pick the first day the target applies.');
    expect(validateTarget(M.Offers, 2, '1999-12-31')).toBe('Pick a date between 2000 and 2100.');
    expect(validateTarget(M.Offers, 0, '2026-10-05')).toBeNull();
  });
});
