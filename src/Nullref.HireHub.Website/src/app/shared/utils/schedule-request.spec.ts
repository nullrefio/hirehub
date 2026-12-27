import { DEFAULT_END_TIME, DEFAULT_START_TIME, dateTimeValue, isDayKey, readScheduleRequest, scheduleQueryParams } from './schedule-request';

describe('schedule request', () => {
  const read = (params: Record<string, string>) => readScheduleRequest((name) => params[name] ?? null);

  it('reads a panel or offer request with a real day', () => {
    expect(read({ schedule: 'panel', date: '2026-10-14' })).toEqual({ mode: 'panel', date: '2026-10-14' });
    expect(read({ schedule: 'offer', date: '2026-02-28' })).toEqual({ mode: 'offer', date: '2026-02-28' });
  });

  it('ignores a missing, unknown or malformed request', () => {
    expect(read({})).toBeNull();
    expect(read({ schedule: 'panel' })).toBeNull();
    expect(read({ date: '2026-10-14' })).toBeNull();
    expect(read({ schedule: 'delete', date: '2026-10-14' })).toBeNull();
    expect(read({ schedule: 'panel', date: '14/10/2026' })).toBeNull();
    expect(read({ schedule: 'panel', date: '2026-02-30' })).toBeNull();
    expect(read({ schedule: 'panel', date: '2026-13-01' })).toBeNull();
  });

  it('knows a real day from a made-up one', () => {
    expect(isDayKey('2028-02-29')).toBe(true);
    expect(isDayKey('2026-02-29')).toBe(false);
    expect(isDayKey(null)).toBe(false);
    expect(isDayKey('')).toBe(false);
  });

  it('builds the query parameters and the pre-filled times', () => {
    expect(scheduleQueryParams('offer', '2026-10-14')).toEqual({ schedule: 'offer', date: '2026-10-14' });
    expect(dateTimeValue('2026-10-14', DEFAULT_START_TIME)).toBe('2026-10-14T09:00');
    expect(dateTimeValue('2026-10-14', DEFAULT_END_TIME)).toBe('2026-10-14T10:00');
  });
});
