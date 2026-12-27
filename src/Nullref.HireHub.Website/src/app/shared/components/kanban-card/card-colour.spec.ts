import { BoardCardColorModeConstants as Mode } from '../../../api/models/board-card-color-mode-constants';
import { BoardCardPillConstants } from '../../../api/models/board-card-pill-constants';
import { BoardStageTimeStateConstants } from '../../../api/models/board-stage-time-state-constants';
import { BoardColourRule } from '../../models/board-colour';
import { BoardCardSignals } from '../../models/board-signals';
import { isPaletteKey, NEUTRAL_COLOUR, specialtyPaletteKey } from '../../utils/board-palette';
import {
  cardColour,
  clientPaletteKey,
  ColourContext,
  ColourSubject,
  isColourMode,
  legendItems,
  PILL_ID_BY_CONSTANT,
  STAGE_TIME_LEGEND,
} from './card-colour';

const signals = (over: Partial<BoardCardSignals> = {}): BoardCardSignals => ({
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

const rules: BoardColourRule[] = [
  { id: 'r2', savedViewId: 'v2', savedViewName: 'Night shift', colorKey: 'rose', ordinal: 1 },
  { id: 'r1', savedViewId: 'v1', savedViewName: 'Urgent', colorKey: 'teal', ordinal: 0 },
];

const ctx = (mode: Mode, over: Partial<ColourContext> = {}): ColourContext => ({ mode, rules, clientIds: [], ...over });

describe('cardColour', () => {
  it('StageTime: no colour, the card keeps the stage-time bar', () => {
    expect(cardColour({ signals: signals() }, ctx(Mode.StageTime))).toBeNull();
  });

  it('None: no colour, no bar', () => {
    expect(cardColour({ signals: signals() }, ctx(Mode.None))).toEqual({ key: 'none', css: null, label: '' });
  });

  describe('Source', () => {
    it('Direct is slate, Referral is amber', () => {
      expect(cardColour({ signals: signals() }, ctx(Mode.Source))).toMatchObject({ css: 'var(--board-color-slate)', label: 'Direct' });
      expect(cardColour({ signals: signals({ isReferral: true }) }, ctx(Mode.Source))).toMatchObject({
        css: 'var(--board-color-amber)',
        label: 'Referral',
      });
    });

    it('a card without signals is Direct', () => {
      expect(cardColour({}, ctx(Mode.Source))?.label).toBe('Direct');
    });

    it('an integration client wins over a referral and is named', () => {
      const subject: ColourSubject = { integrationClientId: 'c1', integrationClientName: 'Northwind Therapy', signals: signals({ isReferral: true }) };
      const colour = cardColour(subject, ctx(Mode.Source, { clientIds: ['c1'] }));
      expect(colour?.label).toBe('Northwind Therapy');
      expect(colour?.key).toBe('client:c1');
    });

    it('clients never take the Direct or Referral colour, and each gets its own', () => {
      const ids = ['c3', 'c1', 'c2', 'c4'];
      const keys = ids.map((id) => clientPaletteKey(id, ids));
      expect(keys).not.toContain('slate');
      expect(keys).not.toContain('amber');
      expect(new Set(keys).size).toBe(4);
    });

    it('a client keeps its colour whatever order the cards arrive in', () => {
      expect(clientPaletteKey('c2', ['c1', 'c2', 'c3'])).toBe(clientPaletteKey('c2', ['c3', 'c2', 'c1', 'c2']));
    });

    it('more clients than colours wraps round rather than failing', () => {
      const ids = Array.from({ length: 10 }, (_, i) => `c${i}`);
      for (const id of ids) expect(isPaletteKey(clientPaletteKey(id, ids))).toBe(true);
    });

    it('names an unnamed client generically', () => {
      expect(cardColour({ integrationClientId: 'c1' }, ctx(Mode.Source, { clientIds: ['c1'] }))?.label).toBe('Integration client');
    });
  });

  describe('Specialty', () => {
    it("uses the job's own colour first, labelled with the specialty", () => {
      const colour = cardColour({ signals: signals({ jobColor: 'violet', jobSpecialty: 'ICU' }) }, ctx(Mode.Specialty));
      expect(colour).toMatchObject({ css: 'var(--board-color-violet)', label: 'ICU' });
    });

    it('labels an own colour with no specialty by its name', () => {
      expect(cardColour({ signals: signals({ jobColor: 'violet' }) }, ctx(Mode.Specialty))?.label).toBe('Violet (job colour)');
    });

    it('ignores a job colour that is not a palette key', () => {
      const colour = cardColour({ signals: signals({ jobColor: '#ff0000', jobSpecialty: 'ICU' }) }, ctx(Mode.Specialty));
      expect(colour?.css).toBe(`var(--board-color-${specialtyPaletteKey('ICU')})`);
    });

    it('otherwise derives the colour from the specialty, the same for the same text in any case', () => {
      const a = cardColour({ signals: signals({ jobSpecialty: 'ICU' }) }, ctx(Mode.Specialty));
      const b = cardColour({ signals: signals({ jobSpecialty: 'icu ' }) }, ctx(Mode.Specialty));
      expect(a?.css).toBe(b?.css);
    });

    it('is neutral with no colour and no specialty', () => {
      expect(cardColour({ signals: signals() }, ctx(Mode.Specialty))).toMatchObject({ css: NEUTRAL_COLOUR, label: 'No specialty' });
      expect(cardColour({}, ctx(Mode.Specialty))?.css).toBe(NEUTRAL_COLOUR);
    });
  });

  describe('Recruiter', () => {
    it("uses the assignee's avatar colour and name", () => {
      const colour = cardColour({ assignedToUserId: 'u1', assigneeColor: '#123456', assigneeName: 'Uma User' }, ctx(Mode.Recruiter));
      expect(colour).toEqual({ key: 'user:u1', css: '#123456', label: 'Uma User' });
    });

    it('an unassigned card is neutral and says so', () => {
      expect(cardColour({}, ctx(Mode.Recruiter))).toMatchObject({ css: NEUTRAL_COLOUR, label: 'Unassigned' });
    });
  });

  describe('Rules', () => {
    it('uses the rule the server matched, named after its view', () => {
      const colour = cardColour({ signals: signals({ colorRuleId: 'r2' }) }, ctx(Mode.Rules));
      expect(colour).toMatchObject({ css: 'var(--board-color-rose)', label: 'Night shift' });
    });

    it('no matched rule, an unknown rule id, or no signals: neutral "No rule matches"', () => {
      for (const subject of [{ signals: signals() }, { signals: signals({ colorRuleId: 'gone' }) }, {}]) {
        expect(cardColour(subject, ctx(Mode.Rules))).toMatchObject({ css: NEUTRAL_COLOUR, label: 'No rule matches' });
      }
    });

    it('a rule with a colour outside the palette is treated as no match rather than painting garbage', () => {
      const odd: BoardColourRule[] = [{ id: 'r9', savedViewId: 'v', savedViewName: 'Odd', colorKey: 'chartreuse', ordinal: 0 }];
      expect(cardColour({ signals: signals({ colorRuleId: 'r9' }) }, ctx(Mode.Rules, { rules: odd }))?.label).toBe('No rule matches');
    });
  });
});

describe('legendItems', () => {
  it('StageTime: the four stage-time colours', () => {
    expect(legendItems(ctx(Mode.StageTime), [])).toBe(STAGE_TIME_LEGEND);
    expect(STAGE_TIME_LEGEND.map((i) => i.label)).toEqual(['Within target', 'At target', 'Over target', 'No target']);
  });

  it('None: nothing to explain', () => {
    expect(legendItems(ctx(Mode.None), [])).toEqual([]);
  });

  it('Rules: every rule in priority order, then "No rule matches", whatever is on the board', () => {
    expect(legendItems(ctx(Mode.Rules), []).map((i) => i.label)).toEqual(['Urgent', 'Night shift', 'No rule matches']);
  });

  it('Source: only the sources on the board, once each', () => {
    const direct = cardColour({ signals: signals() }, ctx(Mode.Source));
    const referral = cardColour({ signals: signals({ isReferral: true }) }, ctx(Mode.Source));
    const items = legendItems(ctx(Mode.Source), [direct, direct, referral, null]);
    expect(items.map((i) => i.label)).toEqual(['Direct', 'Referral']);
  });

  it('Recruiter: assignees by name, Unassigned last', () => {
    const a = cardColour({ assignedToUserId: 'u1', assigneeColor: '#111111', assigneeName: 'Uma' }, ctx(Mode.Recruiter));
    const b = cardColour({ assignedToUserId: 'u2', assigneeColor: '#222222', assigneeName: 'Ben' }, ctx(Mode.Recruiter));
    const none = cardColour({}, ctx(Mode.Recruiter));
    expect(legendItems(ctx(Mode.Recruiter), [none, a, b]).map((i) => i.label)).toEqual(['Ben', 'Uma', 'Unassigned']);
  });

  it('Specialty: specialties that share a colour share one legend entry, and every entry is spelled out', () => {
    const a = cardColour({ signals: signals({ jobColor: 'violet', jobSpecialty: 'ICU' }) }, ctx(Mode.Specialty));
    const b = cardColour({ signals: signals({ jobColor: 'violet', jobSpecialty: 'ER' }) }, ctx(Mode.Specialty));
    const items = legendItems(ctx(Mode.Specialty), [a, b]);
    expect(items).toHaveLength(1);
    expect(items[0].label).toBe('ER, ICU');
  });

  it('caps a long legend', () => {
    const colours = Array.from({ length: 30 }, (_, i) =>
      cardColour({ assignedToUserId: `u${i}`, assigneeColor: `#0000${i.toString(16).padStart(2, '0')}`, assigneeName: `User ${i}` }, ctx(Mode.Recruiter)),
    );
    expect(legendItems(ctx(Mode.Recruiter), colours).length).toBe(10);
  });
});

describe('colour mode and pill helpers', () => {
  it('isColourMode accepts the six modes only', () => {
    for (const m of Object.values(Mode)) expect(isColourMode(m)).toBe(true);
    expect(isColourMode('Sparkles')).toBe(false);
    expect(isColourMode(null)).toBe(false);
  });

  it('every API pill maps to a distinct card pill id', () => {
    const constants = Object.values(BoardCardPillConstants);
    const mapped = constants.map((c) => PILL_ID_BY_CONSTANT[c]);
    expect(mapped.every((m) => !!m)).toBe(true);
    expect(new Set(mapped).size).toBe(constants.length);
  });
});
