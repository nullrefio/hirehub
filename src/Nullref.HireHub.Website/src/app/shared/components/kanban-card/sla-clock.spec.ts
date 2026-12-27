import { BoardDueStateConstants } from '../../../api/models/board-due-state-constants';
import { dueStateAt, isUrgentClock, parseDueAt, slaClock } from './sla-clock';

// A local-time "now" so the "today" / "tomorrow" words are the same in any time zone the tests run in.
const NOW = new Date(2026, 9, 9, 10, 0, 0);
const HOUR = 3_600_000;
const MIN = 60_000;
const DAY = 86_400_000;
const at = (offsetMs: number) => new Date(NOW.getTime() + offsetMs).toISOString();

describe('sla-clock', () => {
  it('reads a stamp with no zone as UTC and ignores nothing or rubbish', () => {
    expect(parseDueAt('2026-10-09T12:00:00')?.toISOString()).toBe('2026-10-09T12:00:00.000Z');
    expect(parseDueAt(null)).toBeNull();
    expect(parseDueAt('garbage')).toBeNull();
    expect(slaClock(undefined, NOW)).toBeNull();
    expect(slaClock(null, NOW)).toBeNull();
  });

  describe('state boundaries (the server\'s: late only after the due moment, due soon under 24 hours)', () => {
    it.each([
      [25 * HOUR, BoardDueStateConstants.OnTrack],
      [24 * HOUR, BoardDueStateConstants.OnTrack],
      [24 * HOUR - 1, BoardDueStateConstants.DueSoon],
      [HOUR, BoardDueStateConstants.DueSoon],
      [0, BoardDueStateConstants.DueSoon],
      [-1, BoardDueStateConstants.Late],
      [-2 * DAY, BoardDueStateConstants.Late],
    ])('%d ms left is %s', (left, expected) => {
      expect(dueStateAt(new Date(NOW.getTime() + left), NOW)).toBe(expected);
    });
  });

  describe('words', () => {
    it.each([
      [3 * DAY + 5 * HOUR, 'Due in 3d'],
      [24 * HOUR, 'Due in 1d'],
      [30 * MIN, 'Due in 30m'],
      [1, 'Due in 1m'],
      [0, 'Due now'],
      [HOUR, 'Due in 1h'],
      [HOUR + 1, 'Due in 2h'],
      [6 * HOUR, 'Due in 6h'],
    ])('%d ms left reads "%s"', (left, text) => {
      expect(slaClock(at(left), NOW)?.text).toBe(text);
    });

    it('says "Due today" later the same day, and "Due tomorrow" past midnight', () => {
      const lateToday = new Date(2026, 9, 9, 23, 0, 0);
      expect(slaClock(lateToday.toISOString(), NOW)?.text).toBe('Due today');
      const earlyTomorrow = new Date(2026, 9, 10, 6, 0, 0);
      expect(slaClock(earlyTomorrow.toISOString(), NOW)?.text).toBe('Due tomorrow');
    });

    it.each([
      [-MIN, 'Late 1m'],
      [-45 * MIN, 'Late 45m'],
      [-HOUR, 'Late 1h'],
      [-23 * HOUR, 'Late 23h'],
      [-DAY, 'Late 1d'],
      [-2 * DAY - 5 * HOUR, 'Late 2d'],
    ])('%d ms left reads "%s"', (left, text) => {
      expect(slaClock(at(left), NOW)?.text).toBe(text);
    });

    it('always pairs an icon with the words, and picks danger for late, warning for due soon, neutral otherwise', () => {
      const late = slaClock(at(-2 * DAY), NOW)!;
      const soon = slaClock(at(3 * HOUR), NOW)!;
      const fine = slaClock(at(3 * DAY), NOW)!;
      expect([late.tone, late.icon, late.state]).toEqual(['danger', 'alert-triangle', BoardDueStateConstants.Late]);
      expect([soon.tone, soon.icon, soon.state]).toEqual(['warning', 'hourglass', BoardDueStateConstants.DueSoon]);
      expect([fine.tone, fine.icon, fine.state]).toEqual(['neutral', 'hourglass', BoardDueStateConstants.OnTrack]);
      for (const clock of [late, soon, fine]) {
        expect(clock.text.length).toBeGreaterThan(0);
        expect(clock.title).toMatch(/due/);
      }
    });

    it('prefixes the reply clock of a submittal with "Reply"', () => {
      expect(slaClock(at(4 * HOUR), NOW, 'reply')?.text).toBe('Reply due in 4h');
      expect(slaClock(at(-DAY), NOW, 'reply')?.text).toBe('Reply late 1d');
      expect(slaClock(at(-DAY), NOW, 'reply')?.title).toContain("The client's answer was due");
    });
  });

  it('only a clock due within 24 hours or late is urgent', () => {
    expect(isUrgentClock(slaClock(at(3 * DAY), NOW))).toBe(false);
    expect(isUrgentClock(slaClock(at(3 * HOUR), NOW))).toBe(true);
    expect(isUrgentClock(slaClock(at(-HOUR), NOW))).toBe(true);
    expect(isUrgentClock(null)).toBe(false);
  });
});
