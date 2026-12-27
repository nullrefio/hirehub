import { SubmittalStatusConstants } from '../../../api/models/submittal-status-constants';
import { daysSince, shortName, submittalLine } from './submittal-line';

describe('submittal-line', () => {
  const now = new Date('2026-10-08T12:00:00Z');
  const sent = (status: SubmittalStatusConstants, submittedAt = '2026-10-05T09:00:00Z', contactName: string | null = 'Jo Ortiz') => ({ status, submittedAt, contactName });

  it('shortens a name to initial and surname', () => {
    expect(shortName('Jo Ortiz')).toBe('J. Ortiz');
    expect(shortName('Mary Ann van der Berg')).toBe('M. Berg');
    expect(shortName('Cher')).toBe('Cher');
    expect(shortName(null)).toBe('');
  });

  it('counts whole days, never negative, and reads a stamp without a zone as UTC', () => {
    expect(daysSince('2026-10-05T09:00:00Z', now)).toBe(3);
    expect(daysSince('2026-10-05T09:00:00', now)).toBe(3);
    expect(daysSince('2026-10-09T09:00:00Z', now)).toBe(0);
    expect(daysSince('garbage', now)).toBe(0);
  });

  it('says who it was sent to and how long ago while the client has not answered', () => {
    expect(submittalLine(sent(SubmittalStatusConstants.Sent), now)?.text).toBe('Sent to J. Ortiz · 3d');
    expect(submittalLine(sent(SubmittalStatusConstants.ClientReviewing), now)?.title).toContain('reviewing');
  });

  it('adds the reply clock once it is due within 24 hours or late (Chunk 60a)', () => {
    const waiting = (dueAt: string | null, status = SubmittalStatusConstants.Sent) => ({ ...sent(status), dueAt });
    expect(submittalLine(waiting('2026-10-10T12:00:00Z'), now)?.text).toBe('Sent to J. Ortiz · 3d');       // 24 hours left: not yet
    expect(submittalLine(waiting('2026-10-08T16:00:00Z'), now)?.text).toBe('Sent to J. Ortiz · 3d · Reply due in 4h');
    expect(submittalLine(waiting('2026-10-07T12:00:00Z'), now)?.text).toBe('Sent to J. Ortiz · 3d · Reply late 1d');
    expect(submittalLine(waiting('2026-10-07T12:00:00Z', SubmittalStatusConstants.ClientReviewing), now)?.title).toContain('was due');
    expect(submittalLine(waiting(null), now)?.text).toBe('Sent to J. Ortiz · 3d');
  });

  it('shows no clock for a submittal the client has answered, even if a stale due time came along', () => {
    expect(submittalLine({ ...sent(SubmittalStatusConstants.Accepted), dueAt: '2026-10-01T00:00:00Z' }, now)?.text).toBe('Accepted by J. Ortiz');
  });

  it('states the answer in words once there is one', () => {
    expect(submittalLine(sent(SubmittalStatusConstants.InterviewRequested), now)?.text).toBe('J. Ortiz wants to interview');
    expect(submittalLine(sent(SubmittalStatusConstants.Accepted), now)?.text).toBe('Accepted by J. Ortiz');
    expect(submittalLine(sent(SubmittalStatusConstants.Declined), now)?.text).toBe('Declined by J. Ortiz');
    expect(submittalLine(sent(SubmittalStatusConstants.Withdrawn), now)?.text).toBe('Submittal withdrawn');
  });

  it('copes with no contact name and with no submittal', () => {
    expect(submittalLine(sent(SubmittalStatusConstants.Sent, '2026-10-08T01:00:00Z', null), now)?.text).toBe('Sent to client · 0d');
    expect(submittalLine(null, now)).toBeNull();
    expect(submittalLine(undefined, now)).toBeNull();
  });
});
