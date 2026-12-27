import { AssignmentRatePeriodConstants } from '../../api/models/assignment-rate-period-constants';
import { AssignmentStatusConstants } from '../../api/models/assignment-status-constants';
import { addDays, canCancel, canEndEarly, canExtend, durationLabel, earliestExtension, isClosed, money, ratePeriodLabel, statusView, suggestedExtension, validLastDay } from './assignment-view';

describe('assignment-view', () => {
  it('gives every status a label, an icon and a hint (never colour alone)', () => {
    for (const status of Object.values(AssignmentStatusConstants)) {
      const view = statusView(status);
      expect(view.label.length).toBeGreaterThan(0);
      expect(view.icon.length).toBeGreaterThan(0);
      expect(view.hint.length).toBeGreaterThan(0);
    }
  });

  it('allows only the actions that fit each status', () => {
    const s = (status: AssignmentStatusConstants) => ({ status });
    expect(canEndEarly(s(AssignmentStatusConstants.Active))).toBe(true);
    expect(canEndEarly(s(AssignmentStatusConstants.Scheduled))).toBe(false);
    expect(canCancel(s(AssignmentStatusConstants.Scheduled))).toBe(true);
    expect(canCancel(s(AssignmentStatusConstants.Active))).toBe(false);
    expect(canExtend(s(AssignmentStatusConstants.Completed))).toBe(true);
    expect(canExtend(s(AssignmentStatusConstants.EndedEarly))).toBe(false);
    expect(isClosed(s(AssignmentStatusConstants.Cancelled))).toBe(true);
    expect(isClosed(s(AssignmentStatusConstants.Active))).toBe(false);
  });

  it('adds days across month and year ends', () => {
    expect(addDays('2026-12-31', 1)).toBe('2027-01-01');
    expect(addDays('2026-03-01', -1)).toBe('2026-02-28');
    expect(earliestExtension({ endDate: '2026-12-19' })).toBe('2026-12-20');
    expect(suggestedExtension({ endDate: '2026-12-19' })).toBe('2027-01-16');
  });

  it('accepts a last day from the start up to the day before the planned end', () => {
    const a = { startDate: '2026-09-19', endDate: '2026-12-19' };
    expect(validLastDay(a, '2026-09-19')).toBe(true);
    expect(validLastDay(a, '2026-12-18')).toBe(true);
    expect(validLastDay(a, '2026-12-19')).toBe(false);
    expect(validLastDay(a, '2026-09-18')).toBe(false);
  });

  it('formats durations, rate periods and money', () => {
    expect(durationLabel(91)).toBe('13 weeks');
    expect(durationLabel(7)).toBe('1 week');
    expect(durationLabel(10)).toBe('10 days');
    expect(durationLabel(1)).toBe('1 day');
    expect(ratePeriodLabel(AssignmentRatePeriodConstants.Hourly)).toBe('per hour');
    expect(ratePeriodLabel(AssignmentRatePeriodConstants.Weekly)).toBe('per week');
    expect(ratePeriodLabel(null)).toBe('');
    expect(money(52)).toBe('$52.00');
    expect(money(null)).toBe('—');
  });
});
