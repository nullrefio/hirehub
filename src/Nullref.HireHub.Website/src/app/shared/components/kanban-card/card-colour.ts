import { BoardCardColorModeConstants } from '../../../api/models/board-card-color-mode-constants';
import { BoardCardPillConstants } from '../../../api/models/board-card-pill-constants';
import { BoardColourRule } from '../../models/board-colour';
import { BoardCardSignals } from '../../models/board-signals';
import {
  BOARD_PALETTE,
  isPaletteKey,
  NEUTRAL_COLOUR,
  PaletteKey,
  paletteLabel,
  paletteVar,
  specialtyPaletteKey,
} from '../../utils/board-palette';
import { CardPillId } from './card-pills';

/**
 * What the card's coloured bar means and how it is coloured (Chunk 52d). Pure functions: the board resolves one CardColour per card and the
 * legend is built from the same values, so the bar, its tooltip and the legend can never disagree.
 *
 * Stage time is the default and keeps the Chunk 52b bar (its own three state colours), so it has no CardColour: the card gets `null`.
 */
export interface CardColour {
  /** Groups cards of the same colour for the legend. */
  key: string;
  /** A CSS colour, or null for None mode (no bar). */
  css: string | null;
  /** In words: the tooltip and accessible label of the bar, and the legend text. */
  label: string;
}

export interface LegendItem {
  key: string;
  label: string;
  css: string;
}

/** What the colour modes need beyond the card itself. */
export interface ColourContext {
  mode: BoardCardColorModeConstants;
  rules: BoardColourRule[];
  /** Every integration client id on the board (any order): each gets its own colour in Source mode. */
  clientIds: string[];
}

/** The card fields the colour modes read. */
export interface ColourSubject {
  integrationClientId?: string | null;
  integrationClientName?: string | null;
  assignedToUserId?: string | null;
  assigneeName?: string;
  /** The same colour the card's avatar shows. */
  assigneeColor?: string;
  signals?: BoardCardSignals;
}

/** Referral and Direct have fixed colours; integration clients share out the rest, so a client never looks like either. */
const SOURCE_REFERRAL: PaletteKey = 'amber';
const SOURCE_DIRECT: PaletteKey = 'slate';
const CLIENT_PALETTE: PaletteKey[] = BOARD_PALETTE.map((p) => p.key).filter(
  (k) => k !== SOURCE_REFERRAL && k !== SOURCE_DIRECT,
);

const NEUTRAL_KEY = 'neutral';

export const STAGE_TIME_LEGEND: LegendItem[] = [
  { key: 'within', label: 'Within target', css: 'var(--color-success)' },
  { key: 'at-target', label: 'At target', css: 'var(--color-warning)' },
  { key: 'over', label: 'Over target', css: 'var(--color-danger)' },
  { key: 'none', label: 'No target', css: 'var(--color-border-strong)' },
];

export const COLOUR_MODE_LABELS: Record<BoardCardColorModeConstants, string> = {
  [BoardCardColorModeConstants.StageTime]: 'Time in stage',
  [BoardCardColorModeConstants.Source]: 'Source',
  [BoardCardColorModeConstants.Specialty]: 'Specialty',
  [BoardCardColorModeConstants.Recruiter]: 'Recruiter',
  [BoardCardColorModeConstants.Rules]: 'Rules',
  [BoardCardColorModeConstants.None]: 'None',
};

export const COLOUR_MODES = Object.values(BoardCardColorModeConstants);

export function isColourMode(value: unknown): value is BoardCardColorModeConstants {
  return typeof value === 'string' && (COLOUR_MODES as string[]).includes(value);
}

function palette(key: PaletteKey, label: string): CardColour {
  return { key: `palette:${key}`, css: paletteVar(key), label };
}

function neutral(label: string): CardColour {
  return { key: NEUTRAL_KEY, css: NEUTRAL_COLOUR, label };
}

/** The colour of an integration client: dealt from the palette in the order of the sorted client ids, so it does not depend on the order
 * the cards arrive in. More clients than colours wrap round. */
export function clientPaletteKey(clientId: string, clientIds: string[]): PaletteKey {
  const sorted = [...new Set(clientIds)].sort();
  const index = Math.max(0, sorted.indexOf(clientId));
  return CLIENT_PALETTE[index % CLIENT_PALETTE.length];
}

/** The card's colour for the mode in effect, or null when the card keeps the stage-time bar (StageTime mode). */
export function cardColour(subject: ColourSubject, ctx: ColourContext): CardColour | null {
  const signals = subject.signals;
  switch (ctx.mode) {
    case BoardCardColorModeConstants.StageTime:
      return null;
    case BoardCardColorModeConstants.None:
      return { key: 'none', css: null, label: '' };
    case BoardCardColorModeConstants.Source: {
      if (subject.integrationClientId) {
        const key = clientPaletteKey(subject.integrationClientId, ctx.clientIds);
        return {
          key: `client:${subject.integrationClientId}`,
          css: paletteVar(key),
          label: subject.integrationClientName?.trim() || 'Integration client',
        };
      }
      if (signals?.isReferral) return palette(SOURCE_REFERRAL, 'Referral');
      return palette(SOURCE_DIRECT, 'Direct');
    }
    case BoardCardColorModeConstants.Specialty: {
      const specialty = signals?.jobSpecialty?.trim() || null;
      const own = signals?.jobColor;
      if (isPaletteKey(own)) return palette(own, specialty ?? `${paletteLabel(own)} (job colour)`);
      const derived = specialtyPaletteKey(specialty);
      if (derived && specialty) return palette(derived, specialty);
      return neutral('No specialty');
    }
    case BoardCardColorModeConstants.Recruiter: {
      if (subject.assignedToUserId && subject.assigneeColor) {
        return {
          key: `user:${subject.assignedToUserId}`,
          css: subject.assigneeColor,
          label: subject.assigneeName || 'Assigned',
        };
      }
      return neutral('Unassigned');
    }
    case BoardCardColorModeConstants.Rules: {
      const rule = signals?.colorRuleId ? ctx.rules.find((r) => r.id === signals.colorRuleId) : undefined;
      if (rule && isPaletteKey(rule.colorKey)) return palette(rule.colorKey, rule.savedViewName);
      return neutral('No rule matches');
    }
  }
}

/** The legend under the board's filters for the mode in effect (empty in None mode: nothing to explain). `colours` are the visible
 * cards' colours. Rules mode always lists every rule, in priority order; the other modes list what is on the board. */
export function legendItems(ctx: ColourContext, colours: (CardColour | null)[], maxItems = 10): LegendItem[] {
  if (ctx.mode === BoardCardColorModeConstants.StageTime) return STAGE_TIME_LEGEND;
  if (ctx.mode === BoardCardColorModeConstants.None) return [];
  if (ctx.mode === BoardCardColorModeConstants.Rules) {
    const items: LegendItem[] = [...ctx.rules]
      .sort((a, b) => a.ordinal - b.ordinal)
      .filter((r) => isPaletteKey(r.colorKey))
      .map((r) => ({ key: r.id, label: r.savedViewName, css: paletteVar(r.colorKey as PaletteKey) }));
    items.push({ key: NEUTRAL_KEY, label: 'No rule matches', css: NEUTRAL_COLOUR });
    return items;
  }
  const byKey = new Map<string, { css: string; labels: string[] }>();
  for (const colour of colours) {
    if (!colour || !colour.css) continue;
    const entry = byKey.get(colour.key) ?? { css: colour.css, labels: [] };
    if (colour.label && !entry.labels.includes(colour.label)) entry.labels.push(colour.label);
    byKey.set(colour.key, entry);
  }
  const items = [...byKey.entries()]
    .map(([key, v]) => ({ key, label: v.labels.sort().join(', '), css: v.css }))
    // Neutral ("No specialty", "Unassigned") last, the rest by text.
    .sort((a, b) => Number(a.key === NEUTRAL_KEY) - Number(b.key === NEUTRAL_KEY) || a.label.localeCompare(b.label));
  return items.slice(0, maxItems);
}

/** The API's pill ids to the card's pill ids (the card's ids are the ones its tests and styles already use). */
export const PILL_ID_BY_CONSTANT: Record<BoardCardPillConstants, CardPillId> = {
  [BoardCardPillConstants.Blocked]: 'blocked',
  [BoardCardPillConstants.FeedbackOverdue]: 'feedback-overdue',
  [BoardCardPillConstants.SlotExpiring]: 'slot-expiring',
  [BoardCardPillConstants.AutomationFailed]: 'automation-failed',
  [BoardCardPillConstants.Interview]: 'interview',
  [BoardCardPillConstants.Offer]: 'offer',
  [BoardCardPillConstants.Readiness]: 'readiness',
  [BoardCardPillConstants.Due]: 'due',
  [BoardCardPillConstants.CandidateMove]: 'candidate-move',
  [BoardCardPillConstants.Feedback]: 'feedback',
  [BoardCardPillConstants.Scorecards]: 'scorecards',
  [BoardCardPillConstants.OtherJobs]: 'other-jobs',
  [BoardCardPillConstants.StartDate]: 'start-date',
  [BoardCardPillConstants.Shift]: 'shift',
  [BoardCardPillConstants.FieldsMissing]: 'fields-missing',
  [BoardCardPillConstants.Tags]: 'tags',
};

export const PILL_LABELS: Record<BoardCardPillConstants, string> = {
  [BoardCardPillConstants.Blocked]: 'Blocked reason',
  [BoardCardPillConstants.FeedbackOverdue]: 'Feedback overdue',
  [BoardCardPillConstants.SlotExpiring]: 'Slot pick expiring',
  [BoardCardPillConstants.AutomationFailed]: 'Automation failed',
  [BoardCardPillConstants.Interview]: 'Next interview',
  [BoardCardPillConstants.Offer]: 'Offer status',
  [BoardCardPillConstants.Readiness]: 'Credentials ready (n/m)',
  [BoardCardPillConstants.Due]: 'Due time (Due in 6h, Late 2d)',
  [BoardCardPillConstants.CandidateMove]: "Candidate's move",
  [BoardCardPillConstants.Feedback]: 'Feedback submitted (x/y)',
  [BoardCardPillConstants.Scorecards]: 'Scorecard tally',
  [BoardCardPillConstants.OtherJobs]: 'In other jobs',
  [BoardCardPillConstants.StartDate]: 'Start date',
  [BoardCardPillConstants.Shift]: 'Shift',
  [BoardCardPillConstants.FieldsMissing]: 'Required fields missing',
  [BoardCardPillConstants.Tags]: 'Tags',
};
