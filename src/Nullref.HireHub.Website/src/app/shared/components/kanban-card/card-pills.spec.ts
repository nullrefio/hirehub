import { BoardStageTimeStateConstants } from '../../../api/models/board-stage-time-state-constants';
import { CandidatePendingActionKindConstants } from '../../../api/models/candidate-pending-action-kind-constants';
import { CredentialReadinessReasonConstants } from '../../../api/models/credential-readiness-reason-constants';
import { OfferStatusConstants } from '../../../api/models/offer-status-constants';
import { BoardCardSignals } from '../../models/board-signals';
import { CardPillId, formatInterviewWhen, MAX_VISIBLE_PILLS, pickCardPills, splitCardPills } from './card-pills';

// A local-time "now" so day arithmetic is the same in any time zone the tests run in.
const NOW = new Date(2026, 8, 30, 10, 0, 0);
const local = (y: number, m: number, d: number, h = 0, min = 0) => new Date(y, m, d, h, min).toISOString();

const base = (over: Partial<BoardCardSignals> = {}): BoardCardSignals => ({
  ticketId: 't1',
  daysInStage: 1,
  targetDays: 3,
  stageTimeState: BoardStageTimeStateConstants.Within,
  hasResume: false,
  isReferral: false,
  jobIsConfidential: false,
  tags: [],
  tagOverflowCount: 0,
  noteCount: 0,
  unreadMessageCount: 0,
  otherActiveApplicationCount: 0,
  doNotReturn: [],
  hasLegalHold: false,
  automationFailed: false,
  requiredFieldsMissingCount: 0,
  feedbackOverdue: false,
  feedbackRemindersSent: 0,
  isBlocked: false,
  ...over,
});

const ids = (s: BoardCardSignals, layout: 'compact' | 'detailed' = 'detailed'): CardPillId[] =>
  pickCardPills(s, layout, NOW).map((p) => p.id);

/** Every signal that produces a pill, all at once. */
const everything = (extra: Partial<BoardCardSignals> = {}): BoardCardSignals =>
  base({
    isBlocked: true,
    blockedReason: 'Waiting on references',
    feedbackOverdue: true,
    feedbackExpected: 3,
    feedbackSubmitted: 1,
    feedbackRemindersSent: 2,
    slotOfferExpiresAt: new Date(NOW.getTime() + 5 * 3_600_000).toISOString(),
    automationFailed: true,
    nextInterviewStart: local(2026, 8, 30, 14, 30),
    offerStatus: OfferStatusConstants.Extended,
    readiness: { required: 6, satisfied: 4, missing: [{ typeId: 'c1', name: 'BLS', reason: CredentialReadinessReasonConstants.Missing }] },
    pendingCandidateAction: CandidatePendingActionKindConstants.RespondToOffer,
    scorecardYesCount: 2,
    scorecardNoCount: 1,
    otherActiveApplicationCount: 1,
    offerStartDate: local(2026, 9, 12),
    jobShift: 'Nights',
    requiredFieldsMissingCount: 2,
    tags: ['ICU', 'RN'],
    tagOverflowCount: 1,
    ...extra,
  });

describe('pickCardPills', () => {
  it('returns nothing for null, undefined or a signal-less card', () => {
    expect(pickCardPills(null, 'detailed', NOW)).toEqual([]);
    expect(pickCardPills(undefined, 'detailed', NOW)).toEqual([]);
    expect(pickCardPills(base(), 'detailed', NOW)).toEqual([]);
  });

  it('returns nothing in the compact layout, whatever the signals say', () => {
    expect(ids(everything(), 'compact')).toEqual([]);
  });

  it('orders every pill by the plan priority', () => {
    expect(ids(everything())).toEqual([
      'blocked',
      'feedback-overdue',
      'slot-expiring',
      'automation-failed',
      'interview',
      'offer',
      'readiness',
      'candidate-move',
      'feedback',
      'scorecards',
      'other-jobs',
      'start-date',
      'shift',
      'fields-missing',
      'tags',
    ]);
  });

  describe('the SLA clock pill (Chunk 60a)', () => {
    const due = (offsetMs: number) => base({ dueAt: new Date(NOW.getTime() + offsetMs).toISOString() });

    it('stays out of the way while more than 24 hours remain, and when the stage has no clock', () => {
      expect(ids(due(3 * 86_400_000))).toEqual([]);
      expect(ids(due(24 * 3_600_000))).toEqual([]);
      expect(ids(base({ dueAt: null }))).toEqual([]);
    });

    it('shows "Due in 6h" with an hourglass inside 24 hours', () => {
      const [pill] = pickCardPills(due(6 * 3_600_000), 'detailed', NOW);
      expect(pill).toMatchObject({ id: 'due', label: 'Due in 6h', tone: 'warning', icon: 'hourglass' });
    });

    it('shows "Late 2d" in danger with a warning icon once past the due time', () => {
      const [pill] = pickCardPills(due(-2 * 86_400_000), 'detailed', NOW);
      expect(pill).toMatchObject({ id: 'due', label: 'Late 2d', tone: 'danger', icon: 'alert-triangle' });
    });

    it('sits after the slot pick and before the automation pill in the default order', () => {
      const s = { ...everything(), dueAt: new Date(NOW.getTime() - 3_600_000).toISOString() };
      expect(ids(s).slice(0, 5)).toEqual(['blocked', 'feedback-overdue', 'slot-expiring', 'due', 'automation-failed']);
    });

    it('can be picked by the company layout, and is hidden in the compact layout', () => {
      const s = due(-3_600_000);
      expect(pickCardPills(s, 'detailed', NOW, ['due']).map((p) => p.id)).toEqual(['due']);
      expect(ids(s, 'compact')).toEqual([]);
    });
  });

  it('never shows Blocked without a blocked reason', () => {
    const s = everything();
    delete s.blockedReason;
    expect(ids(s)).not.toContain('blocked');
    expect(ids({ ...s, blockedReason: null })).not.toContain('blocked');
    expect(ids({ ...s, blockedReason: '' })).not.toContain('blocked');
  });

  it('puts Blocked first when a reason exists', () => {
    expect(ids(everything())[0]).toBe('blocked');
  });

  it('the Blocked pill is a flag-toned pill whose text and tooltip carry the reason', () => {
    const pill = pickCardPills(everything(), 'detailed', NOW)[0];
    expect(pill.tone).toBe('flag');
    expect(pill.icon).toBe('flag');
    expect(pill.label).toBe('Blocked: Waiting on references');
    expect(pill.title).toBe('Blocked: Waiting on references');
  });

  it('every pill has text, a tooltip and a tone (never colour alone)', () => {
    for (const p of pickCardPills(everything(), 'detailed', NOW)) {
      expect(p.label.length).toBeGreaterThan(0);
      expect(p.title.length).toBeGreaterThan(0);
      expect(p.tone).toBeTruthy();
    }
  });

  describe('individual rules', () => {
    it('feedback overdue names the outstanding scorecards and reminders', () => {
      const [p] = pickCardPills(
        base({ feedbackOverdue: true, feedbackExpected: 3, feedbackSubmitted: 1, feedbackRemindersSent: 1 }),
        'detailed',
        NOW,
      );
      expect(p.label).toBe('Feedback overdue');
      expect(p.tone).toBe('danger');
      expect(p.title).toContain('2 scorecards are outstanding');
      expect(p.title).toContain('1 reminder sent');
    });

    it('a slot pick shows only within 24 hours', () => {
      const at = (h: number) => new Date(NOW.getTime() + h * 3_600_000).toISOString();
      expect(ids(base({ slotOfferExpiresAt: at(30) }))).toEqual([]);
      const [p] = pickCardPills(base({ slotOfferExpiresAt: at(24) }), 'detailed', NOW);
      expect(p.id).toBe('slot-expiring');
      expect(p.label).toBe('Slot pick expires in 24h');
      expect(pickCardPills(base({ slotOfferExpiresAt: at(0.2) }), 'detailed', NOW)[0].label).toBe(
        'Slot pick expires in 1h',
      );
    });

    it('formats the interview as Today / Tomorrow / weekday / date', () => {
      expect(formatInterviewWhen(new Date(2026, 8, 30, 14, 30), NOW)).toBe('Today 2:30 PM');
      expect(formatInterviewWhen(new Date(2026, 9, 1, 9, 0), NOW)).toBe('Tomorrow 9:00 AM');
      expect(formatInterviewWhen(new Date(2026, 9, 3, 9, 0), NOW)).toBe('Sat 9:00 AM');
      expect(formatInterviewWhen(new Date(2026, 9, 20, 9, 0), NOW)).toBe('Oct 20');
      const [p] = pickCardPills(base({ nextInterviewStart: local(2026, 8, 30, 14, 30) }), 'detailed', NOW);
      expect(p.label).toBe('Today 2:30 PM');
      expect(p.title).toBe('Next interview: Today 2:30 PM');
    });

    it('treats a zone-less server timestamp as UTC', () => {
      const [p] = pickCardPills(base({ nextInterviewStart: '2026-10-20T09:00:00' }), 'detailed', NOW);
      expect(p.id).toBe('interview');
      expect(p.label).toMatch(/^Oct (19|20|21)$/); // local date of 09:00 UTC, whatever the zone
    });

    it('shows the offer status in words and never an amount', () => {
      const labels = Object.values(OfferStatusConstants).map(
        (status) => pickCardPills(base({ offerStatus: status }), 'detailed', NOW)[0].label,
      );
      expect(new Set(labels).size).toBe(labels.length);
      expect(labels.every((l) => l.startsWith('Offer'))).toBe(true);
      expect(labels.join(' ')).not.toMatch(/\d|\$/);
    });

    it('says whose move it is', () => {
      const pick = (k: CandidatePendingActionKindConstants) =>
        pickCardPills(base({ pendingCandidateAction: k }), 'detailed', NOW)[0];
      expect(pick(CandidatePendingActionKindConstants.ScheduleInterview).label).toBe('Candidate to pick a time');
      expect(pick(CandidatePendingActionKindConstants.RespondToOffer).label).toBe('Candidate to answer offer');
    });

    it('feedback x/y needs an expected count and turns success when complete', () => {
      expect(ids(base({ feedbackExpected: 0, feedbackSubmitted: 0 }))).toEqual([]);
      expect(pickCardPills(base({ feedbackExpected: 3, feedbackSubmitted: 1 }), 'detailed', NOW)[0]).toMatchObject({
        label: 'Feedback 1/3',
        tone: 'neutral',
      });
      expect(pickCardPills(base({ feedbackExpected: 2, feedbackSubmitted: 2 }), 'detailed', NOW)[0].tone).toBe(
        'success',
      );
    });

    it('scorecard tally needs both counts (the server withholds them together)', () => {
      expect(ids(base({ scorecardYesCount: 2 }))).toEqual([]);
      expect(ids(base({ scorecardYesCount: null, scorecardNoCount: null }))).toEqual([]);
      expect(pickCardPills(base({ scorecardYesCount: 0, scorecardNoCount: 2 }), 'detailed', NOW)[0]).toMatchObject({
        label: '0 yes / 2 no',
        tone: 'danger',
      });
    });

    it('"In N jobs" counts this card plus the others', () => {
      expect(pickCardPills(base({ otherActiveApplicationCount: 2 }), 'detailed', NOW)[0].label).toBe('In 3 jobs');
    });

    it('start date shows within 30 days only, preferring the offer date', () => {
      expect(ids(base({ jobStartDate: local(2026, 10, 15) }))).toEqual([]); // 46 days
      expect(ids(base({ jobStartDate: local(2026, 8, 20) }))).toEqual([]); // past
      expect(pickCardPills(base({ jobStartDate: local(2026, 9, 30) }), 'detailed', NOW)[0].label).toBe('Starts Oct 30');
      expect(ids(base({ jobStartDate: local(2026, 9, 30, 0, 0), offerStartDate: local(2026, 10, 30) }))).toEqual([]);
    });

    it('shift and required-fields pills', () => {
      expect(pickCardPills(base({ jobShift: '  ' }), 'detailed', NOW)).toEqual([]);
      expect(pickCardPills(base({ jobShift: 'Night' }), 'detailed', NOW)[0]).toMatchObject({ label: 'Night', icon: 'moon' });
      expect(pickCardPills(base({ jobShift: 'Day' }), 'detailed', NOW)[0].icon).toBe('sun');
      expect(pickCardPills(base({ requiredFieldsMissingCount: 1 }), 'detailed', NOW)[0].label).toBe('1 field missing');
      expect(pickCardPills(base({ requiredFieldsMissingCount: 3 }), 'detailed', NOW)[0].label).toBe('3 fields missing');
    });

    it('readiness pill: n/m with the missing items in the tooltip and a spoken label', () => {
      const [p] = pickCardPills(
        base({
          readiness: {
            required: 6,
            satisfied: 4,
            missing: [
              { typeId: 'a', name: 'BLS', reason: CredentialReadinessReasonConstants.Missing },
              { typeId: 'b', name: 'TB test', reason: CredentialReadinessReasonConstants.Expired },
            ],
          },
        }),
        'detailed',
        NOW,
      );
      expect(p).toMatchObject({ id: 'readiness', label: '4/6 ready', tone: 'warning', icon: 'alert-triangle' });
      expect(p.title).toContain('BLS (missing), TB test (expired)');
      expect(p.ariaLabel).toContain('2 required credentials not ready');
    });

    it('readiness pill is a success pill with a check when everything is ready, and absent without requirements', () => {
      const [p] = pickCardPills(base({ readiness: { required: 3, satisfied: 3, missing: [] } }), 'detailed', NOW);
      expect(p).toMatchObject({ label: '3/3 ready', tone: 'success', icon: 'shield-check' });
      expect(pickCardPills(base({ readiness: null }), 'detailed', NOW)).toEqual([]);
      expect(pickCardPills(base({ readiness: { required: 0, satisfied: 0, missing: [] } }), 'detailed', NOW)).toEqual([]);
    });

    it('describes every reason in words', () => {
      const [p] = pickCardPills(
        base({
          readiness: {
            required: 2,
            satisfied: 0,
            missing: [
              { typeId: 'a', name: 'Flu shot', reason: CredentialReadinessReasonConstants.Unverified },
              { typeId: 'b', name: 'ACLS', reason: CredentialReadinessReasonConstants.ExpiresBeforeEnd },
            ],
          },
        }),
        'detailed',
        NOW,
      );
      expect(p.title).toContain('Flu shot (not verified yet), ACLS (expires before the job ends)');
    });

    it('tags collapse into one pill: first tag, +k for the rest including server overflow', () => {
      expect(pickCardPills(base({ tags: ['ICU'] }), 'detailed', NOW)[0].label).toBe('ICU');
      const [p] = pickCardPills(base({ tags: ['ICU', 'RN', 'Night'], tagOverflowCount: 2 }), 'detailed', NOW);
      expect(p.label).toBe('ICU +4');
      expect(p.title).toContain('ICU, RN, Night');
    });
  });
});

describe('splitCardPills', () => {
  it('shows the first three and a +n chip listing the rest', () => {
    const pills = pickCardPills(everything(), 'detailed', NOW);
    const split = splitCardPills(pills);
    expect(split.visible.map((p) => p.id)).toEqual(['blocked', 'feedback-overdue', 'slot-expiring']);
    expect(split.overflow.length).toBe(pills.length - MAX_VISIBLE_PILLS);
    expect(split.overflowLabel).toBe(`+${pills.length - MAX_VISIBLE_PILLS}`);
    expect(split.overflowTitle.split('\n').length).toBe(split.overflow.length);
    expect(split.overflowTitle).toContain('Tags:');
  });

  it('has no chip when three or fewer pills apply', () => {
    const split = splitCardPills(pickCardPills(base({ automationFailed: true, jobShift: 'Day' }), 'detailed', NOW));
    expect(split.visible.length).toBe(2);
    expect(split.overflow).toEqual([]);
    expect(split.overflowLabel).toBe('');
  });
});

describe('the Do Not Return pill (Chunk 67b)', () => {
  const dnr = ["Do Not Return at St. Mary's (facility), set 2026-09-12.", 'Do Not Return at any Mercy Health facility (client), set 2026-09-14.'];

  it('is danger-toned, labelled "DNR at {facility}" from the first message, with every message in the title', () => {
    const [pill] = pickCardPills(base({ doNotReturn: dnr }), 'detailed', NOW);
    expect(pill.id).toBe('do-not-return');
    expect(pill.tone).toBe('danger');
    expect(pill.label).toBe("DNR at St. Mary's");
    expect(pill.title).toBe(dnr.join('\n'));
  });

  it('reads a client-scope message as "DNR at {client}"', () => {
    expect(pickCardPills(base({ doNotReturn: [dnr[1]] }), 'detailed', NOW)[0].label).toBe('DNR at Mercy Health');
  });

  it('is first, ahead of Blocked, and still uses one of the visible slots', () => {
    const pills = pickCardPills(everything({ doNotReturn: dnr }), 'detailed', NOW);
    expect(pills.slice(0, 2).map((p) => p.id)).toEqual(['do-not-return', 'blocked']);
    expect(splitCardPills(pills).visible).toHaveLength(MAX_VISIBLE_PILLS);
    expect(splitCardPills(pills).visible.map((p) => p.id)).toEqual(['do-not-return', 'blocked', 'feedback-overdue']);
  });

  it('is shown first whatever pills the company chose, even none of them', () => {
    const s = base({ doNotReturn: dnr, jobShift: 'Nights', isBlocked: true, blockedReason: 'Waiting' });
    expect(pickCardPills(s, 'detailed', NOW, ['shift']).map((p) => p.id)).toEqual(['do-not-return', 'blocked', 'shift']);
    expect(pickCardPills(s, 'detailed', NOW, ['shift', 'do-not-return']).map((p) => p.id)).toEqual(['do-not-return', 'blocked', 'shift']);
  });

  it('is absent when nothing matches and on a compact card', () => {
    expect(ids(base())).not.toContain('do-not-return');
    expect(pickCardPills(base({ doNotReturn: dnr }), 'compact', NOW)).toEqual([]);
  });
});

describe('pickCardPills with a company layout (Chunk 52d)', () => {
  const layoutIds = (s: BoardCardSignals, layout: CardPillId[]): CardPillId[] =>
    pickCardPills(s, 'detailed', NOW, layout).map((p) => p.id);

  it('shows only the chosen pills, in the chosen order', () => {
    expect(layoutIds(everything(), ['tags', 'shift', 'offer'])).toEqual(['blocked', 'tags', 'shift', 'offer']);
  });

  it('skips a chosen pill that does not apply to the card', () => {
    expect(layoutIds(base({ tags: ['ICU'] }), ['interview', 'tags'])).toEqual(['tags']);
  });

  it('always puts Blocked first, whether or not the company listed it', () => {
    const s = base({ isBlocked: true, blockedReason: 'Waiting', jobShift: 'Nights' });
    expect(layoutIds(s, ['shift'])).toEqual(['blocked', 'shift']);
    expect(layoutIds(s, ['shift', 'blocked'])).toEqual(['blocked', 'shift']);
  });

  it('a null or empty layout means the standard priority', () => {
    const standard = ids(everything());
    expect(pickCardPills(everything(), 'detailed', NOW, null).map((p) => p.id)).toEqual(standard);
    expect(pickCardPills(everything(), 'detailed', NOW, []).map((p) => p.id)).toEqual(standard);
  });

  it('a compact card still shows no pills', () => {
    expect(pickCardPills(everything(), 'compact', NOW, ['tags'])).toEqual([]);
  });
});
